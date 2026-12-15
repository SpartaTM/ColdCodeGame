using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Подключение к локальному серверу как host: ws://localhost:3000?role=host.
/// Все события вызываются в главном потоке Unity.
/// Сцены подписываются в OnEnable и отписываются в OnDisable.
/// </summary>
public class NetworkManager : MonoBehaviour
{
    private static NetworkManager _instance;
    private static bool _quitting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _instance = null;
        _quitting = false;
    }

    public static bool HasInstance { get { return _instance != null; } }

    public static NetworkManager Instance
    {
        get
        {
            if (_instance == null && !_quitting)
            {
#if UNITY_2023_1_OR_NEWER
                _instance = FindFirstObjectByType<NetworkManager>();
#else
                _instance = FindObjectOfType<NetworkManager>();
#endif
                if (_instance == null)
                {
                    var go = new GameObject("NetworkManager");
                    _instance = go.AddComponent<NetworkManager>();
                }
            }
            return _instance;
        }
    }

    public static NetworkManager EnsureExists() { return Instance; }

    [Serializable]
    private class IncomingMessage
    {
        public string type;
        public string sessionId;
        public string playerId;
        public string name;
        public string color;
        public int answerIndex;
        public float value;
    }

    [Serializable]
    private class RosterMessage
    {
        public string type = "setRoster";
        public string[] playerIds;
    }

    [Header("Настройки")]
    public string serverUrl = "ws://localhost:3000?role=host";
    public float reconnectDelaySeconds = 2f;
    public bool autoConnect = true;

    // ---- События для активной сцены ----
    public event Action<string, string, string> OnPlayerJoined;   // playerId, name, colorHex
    public event Action<string, int> OnAnswer;                    // playerId, answerIndex
    public event Action<string, float> OnTilt;                    // playerId, value (-1..1)
    public event Action<string> OnClimb;                          // playerId
    public event Action<string> OnSabotage;                       // playerId
    public event Action<string, float> OnFly;                     // playerId, value
    public event Action<bool> OnConnectionChanged;                // true = соединение установлено

    public bool IsConnected { get; private set; }

    private readonly ConcurrentQueue<Action> mainQueue = new ConcurrentQueue<Action>();
    private readonly ConcurrentQueue<string> sendQueue = new ConcurrentQueue<string>();
    private readonly SemaphoreSlim sendSignal = new SemaphoreSlim(0);

    private CancellationTokenSource cts;
    private volatile ClientWebSocket currentSocket;
    private readonly string unitySession = Guid.NewGuid().ToString("N");
    private string serverSession;
    private string lastMode;
    private GameManager gameManager;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        if (_instance != this) return;
        gameManager = GameManager.EnsureExists();
        gameManager.OnPlayersChanged += PublishRoster;
        if (autoConnect) Connect();
    }

    private void Update()
    {
        Action action;
        int guard = 0;
        while (guard++ < 200 && mainQueue.TryDequeue(out action))
        {
            try { action(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    private void OnApplicationQuit()
    {
        _quitting = true;
        Disconnect();
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            if (gameManager != null) gameManager.OnPlayersChanged -= PublishRoster;
            Disconnect();
            _instance = null;
        }
    }

    // ------------------------------------------------------------------
    // Подключение
    // ------------------------------------------------------------------

    public void Connect()
    {
        if (cts != null) return;
        cts = new CancellationTokenSource();
        string url = serverUrl;
        float delay = Mathf.Max(0.5f, reconnectDelaySeconds);
        CancellationToken token = cts.Token;
        Task.Run(() => ConnectionLoop(url, delay, token));
    }

    public void Disconnect()
    {
        if (cts == null) return;
        try { cts.Cancel(); } catch { }
        try { if (currentSocket != null) currentSocket.Abort(); } catch { }
        cts = null;
        IsConnected = false;
    }

    private async Task ConnectionLoop(string url, float reconnectDelay, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            ClientWebSocket socket = new ClientWebSocket();
            CancellationTokenSource connCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            try
            {
                await socket.ConnectAsync(new Uri(url), connCts.Token);
                currentSocket = socket;
                while (sendQueue.TryDequeue(out _)) { }
                byte[] hello = Encoding.UTF8.GetBytes("{\"type\":\"startSession\",\"unitySession\":\"" + unitySession + "\"}");
                await socket.SendAsync(new ArraySegment<byte>(hello), WebSocketMessageType.Text, true, connCts.Token);

                Task sender = SendLoop(socket, connCts.Token);
                await ReceiveLoop(socket, connCts.Token);
                connCts.Cancel();
                try { await sender; } catch { }
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Debug.LogWarning("[NetworkManager] " + e.Message);
            }
            finally
            {
                currentSocket = null;
                try { socket.Dispose(); } catch { }
                connCts.Dispose();
                RunOnMain(() => SetConnected(false));
            }

            if (token.IsCancellationRequested) break;
            try { await Task.Delay(TimeSpan.FromSeconds(reconnectDelay), token); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task ReceiveLoop(ClientWebSocket socket, CancellationToken token)
    {
        byte[] buffer = new byte[8192];
        using (MemoryStream ms = new MemoryStream())
        {
            while (socket.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                ms.SetLength(0);
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch { }
                        return;
                    }
                    ms.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                if (result.MessageType == WebSocketMessageType.Text)
                {
                    string json = Encoding.UTF8.GetString(ms.ToArray());
                    RunOnMain(() => HandleMessage(json));
                }
            }
        }
    }

    private async Task SendLoop(ClientWebSocket socket, CancellationToken token)
    {
        while (socket.State == WebSocketState.Open && !token.IsCancellationRequested)
        {
            await sendSignal.WaitAsync(token);
            string message;
            while (sendQueue.TryDequeue(out message))
            {
                if (socket.State != WebSocketState.Open) return;
                byte[] bytes = Encoding.UTF8.GetBytes(message);
                await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
            }
        }
    }

    private void RunOnMain(Action action)
    {
        mainQueue.Enqueue(action);
    }

    private void SetConnected(bool value)
    {
        IsConnected = value;
        if (value)
        {
            PublishRoster();
            if (!string.IsNullOrEmpty(lastMode)) SendModeToPhones(lastMode);
        }
        if (OnConnectionChanged != null) OnConnectionChanged(value);
    }

    // ------------------------------------------------------------------
    // Приём сообщений от телефонов
    // ------------------------------------------------------------------

    /// <summary>Позволяет подать JSON вручную (тест без телефонов).</summary>
    public void InjectMessage(string json)
    {
        HandleMessage(json);
    }

    private void HandleMessage(string json)
    {
        IncomingMessage msg;
        try { msg = JsonUtility.FromJson<IncomingMessage>(json); }
        catch (Exception e)
        {
            Debug.LogWarning("[NetworkManager] Не удалось разобрать JSON: " + e.Message);
            return;
        }
        if (msg == null || string.IsNullOrEmpty(msg.type)) return;

        switch (msg.type)
        {
            case "sessionReady":
                if (string.IsNullOrEmpty(msg.sessionId)) return;
                bool serverRestarted = !string.IsNullOrEmpty(serverSession) && serverSession != msg.sessionId;
                serverSession = msg.sessionId;
                if (serverRestarted)
                    GameManager.EnsureExists().ClearPlayers();
                SetConnected(true);
                break;
            case "join":
                bool accepted = GameManager.Instance?.RegisterPlayer(msg.playerId, msg.name, msg.color) != null;
                Send("{\"type\":\"playerJoinResult\",\"playerId\":\"" + Esc(msg.playerId) +
                     "\",\"accepted\":" + (accepted ? "true" : "false") + "}");
                if (accepted && OnPlayerJoined != null) OnPlayerJoined(msg.playerId, msg.name, msg.color);
                break;
            case "answer":
                if (OnAnswer != null) OnAnswer(msg.playerId, msg.answerIndex);
                break;
            case "tilt":
                if (OnTilt != null) OnTilt(msg.playerId, msg.value);
                break;
            case "climb":
                if (OnClimb != null) OnClimb(msg.playerId);
                break;
            case "sabotage":
                if (OnSabotage != null) OnSabotage(msg.playerId);
                break;
            case "fly":
                if (OnFly != null) OnFly(msg.playerId, msg.value);
                break;
        }
    }

    // ------------------------------------------------------------------
    // Отправка на телефоны
    // ------------------------------------------------------------------

    /// <summary>Переключает режим экрана на всех телефонах: {"type":"setMode","mode":mode}.</summary>
    public void SendModeToPhones(string mode)
    {
        lastMode = mode;
        Send("{\"type\":\"setMode\",\"mode\":\"" + Esc(mode) + "\"}");
    }

    /// <summary>Переключает режим экрана одного телефона: {"type":"setPlayerMode",...}.</summary>
    public void SendPlayerMode(string playerId, string mode)
    {
        Send("{\"type\":\"setPlayerMode\",\"playerId\":\"" + Esc(playerId) + "\",\"mode\":\"" + Esc(mode) + "\"}");
    }

    private void PublishRoster()
    {
        if (!IsConnected || gameManager == null) return;
        var players = gameManager.Players;
        var ids = new string[players.Count];
        for (int i = 0; i < ids.Length; i++) ids[i] = players[i].playerId;
        Send(JsonUtility.ToJson(new RosterMessage { playerIds = ids }));
    }

    private void Send(string json)
    {
        if (!IsConnected) return;
        sendQueue.Enqueue(json);
        sendSignal.Release();
    }

    private static string Esc(string s)
    {
        if (s == null) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
    }
}
