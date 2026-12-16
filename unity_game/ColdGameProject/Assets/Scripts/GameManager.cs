using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public class PlayerData
{
    public string playerId;
    public string name;
    public string colorHex;
    public int scoreGame1;
    public int scoreGame2;
    public int scoreGame3;
    public int totalScore;
    public bool wasTurnedIntoToy;

    public int GetGameScore(int game)
    {
        switch (game)
        {
            case 1: return scoreGame1;
            case 2: return scoreGame2;
            case 3: return scoreGame3;
            default: return 0;
        }
    }

    public void SetGameScore(int game, int value)
    {
        switch (game)
        {
            case 1: scoreGame1 = value; break;
            case 2: scoreGame2 = value; break;
            case 3: scoreGame3 = value; break;
        }
        RecalculateTotal();
    }

    public void RecalculateTotal()
    {
        totalScore = scoreGame1 + scoreGame2 + scoreGame3;
    }

    public Color GetColor()
    {
        Color c;
        if (!string.IsNullOrEmpty(colorHex) && ColorUtility.TryParseHtmlString(colorHex, out c)) return c;
        return Color.white;
    }
}


public static class SceneNames
{
    public const string Title = "TitleScene";
    public const string Lobby = "LobbyScene";
    public const string IntroCutscene = "IntroCutsceneScene";
    public const string MiniGame1 = "MiniGame1Scene";
    public const string ChimneyCutscene = "ChimneyCutsceneScene";
    public const string MiniGame2 = "MiniGame2Scene";
    public const string BalloonsCutscene = "BalloonsCutsceneScene";
    public const string MiniGame3 = "MiniGame3Scene";
    public const string Final = "FinalScene";
}

public class GameManager : MonoBehaviour
{
    private static GameManager _instance;
    private static bool _quitting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _instance = null;
        _quitting = false;
    }

    public static bool HasInstance { get { return _instance != null; } }

    public static GameManager Instance
    {
        get
        {
            if (_instance == null && !_quitting)
            {
#if UNITY_2023_1_OR_NEWER
                _instance = FindFirstObjectByType<GameManager>();
#else
                _instance = FindObjectOfType<GameManager>();
#endif
                if (_instance == null)
                {
                    var go = new GameObject("GameManager");
                    _instance = go.AddComponent<GameManager>();
                }
            }
            return _instance;
        }
    }

   
    public static GameManager EnsureExists() { return Instance; }

    private static readonly string[] DefaultColors =
    {
        "#E52E2E", "#2E63C8", "#1E9A55", "#F2B90F", "#FF2E9A",
        "#8E44AD", "#FF8A00", "#00B8D4"
    };

    [SerializeField] private List<PlayerData> players = new List<PlayerData>();
    private readonly List<PlayerData> frozenOrnaments = new List<PlayerData>();

    public IReadOnlyList<PlayerData> Players { get { return players; } }
    public IReadOnlyList<PlayerData> FrozenOrnaments { get { return frozenOrnaments; } }
    public const int MaxPlayers = 4;
    public bool IsLobbyFull => players.Count >= MaxPlayers;

   
    public int CurrentMiniGame { get; private set; }

   
    public event Action OnPlayersChanged;


    public event Action OnScoresChanged;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        ClearPlayers();
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _instance = null;
        }
    }

    private void OnApplicationQuit()
    {
        _quitting = true;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        switch (scene.name)
        {
            case SceneNames.MiniGame1: CurrentMiniGame = 1; break;
            case SceneNames.MiniGame2: CurrentMiniGame = 2; break;
            case SceneNames.MiniGame3: CurrentMiniGame = 3; break;
        }
    }


    // Игроки


  
    public PlayerData RegisterPlayer(string playerId, string playerName, string colorHex)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return null;

        PlayerData p = GetPlayer(playerId);
        bool isNew = p == null;
        if (isNew)
        {
            if (IsLobbyFull) return null;
            p = new PlayerData { playerId = playerId };
            players.Add(p);
        }

        if (!string.IsNullOrWhiteSpace(playerName)) p.name = playerName.Trim();
        else if (string.IsNullOrEmpty(p.name)) p.name = "Гном " + players.Count;

        string normalized = NormalizeColor(colorHex);
        if (normalized != null) p.colorHex = normalized;
        else if (string.IsNullOrEmpty(p.colorHex)) p.colorHex = DefaultColors[(players.Count - 1) % DefaultColors.Length];

        if (OnPlayersChanged != null) OnPlayersChanged();
        return p;
    }

    public PlayerData GetPlayer(string playerId)
    {
        if (string.IsNullOrEmpty(playerId)) return null;
        return players.FirstOrDefault(x => x.playerId == playerId);
    }

    public bool RemovePlayer(string playerId)
    {
        PlayerData p = GetPlayer(playerId);
        if (p == null) return false;
        players.Remove(p);
        if (OnPlayersChanged != null) OnPlayersChanged();
        return true;
    }

    public void ClearPlayers()
    {
        players.Clear();
        frozenOrnaments.Clear();
        if (OnPlayersChanged != null) OnPlayersChanged();
        if (OnScoresChanged != null) OnScoresChanged();
    }

    public void SetTurnedIntoToy(string playerId, bool value)
    {
        PlayerData p = GetPlayer(playerId);
        if (p == null) return;
        p.wasTurnedIntoToy = value;
        if (value)
        {
            if (!frozenOrnaments.Contains(p)) frozenOrnaments.Add(p);
        }
        else frozenOrnaments.Remove(p);
        if (OnScoresChanged != null) OnScoresChanged();
    }

    public void ClearFrozenOrnaments()
    {
        foreach (PlayerData player in frozenOrnaments)
            if (player != null) player.wasTurnedIntoToy = false;
        frozenOrnaments.Clear();
        if (OnScoresChanged != null) OnScoresChanged();
    }

    private static string NormalizeColor(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        hex = hex.Trim();
        if (!hex.StartsWith("#")) hex = "#" + hex;
        Color c;
        return ColorUtility.TryParseHtmlString(hex, out c) ? hex.ToUpperInvariant() : null;
    }

    // Очки
    public void AddRoundScore(string playerId, int game, int points)
    {
        PlayerData p = GetPlayer(playerId);
        if (p == null || game < 1 || game > 3) return;
        p.SetGameScore(game, p.GetGameScore(game) + points);
        if (OnScoresChanged != null) OnScoresChanged();
    }

    public void SetRoundScore(string playerId, int game, int score)
    {
        PlayerData p = GetPlayer(playerId);
        if (p == null || game < 1 || game > 3) return;
        p.SetGameScore(game, score);
        if (OnScoresChanged != null) OnScoresChanged();
    }

    public List<PlayerData> GetRoundRanking(int game)
    {
        return players
            .OrderByDescending(p => p.GetGameScore(game))
            .ThenBy(p => p.name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public List<PlayerData> GetOverallRanking()
    {
        return players
            .OrderByDescending(p => p.totalScore)
            .ThenBy(p => p.name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public PlayerData GetCurrentLeader()
    {
        // Если игроки уже подключились, лидер определяется даже при нулевом счёте
        // При равенстве очков порядок стабилизируется по имени в GetOverallRanking()
        return GetOverallRanking().FirstOrDefault();
    }
    public void ResetAllScores()
    {
        foreach (PlayerData p in players)
        {
            p.scoreGame1 = 0;
            p.scoreGame2 = 0;
            p.scoreGame3 = 0;
            p.totalScore = 0;
            p.wasTurnedIntoToy = false;
        }
        if (OnScoresChanged != null) OnScoresChanged();
    }

    public void ResetGameScores(int game)
    {
        if (game < 1 || game > 3) return;
        foreach (PlayerData p in players) p.SetGameScore(game, 0);
        if (OnScoresChanged != null) OnScoresChanged();
    }

    // Переключение сцен
 
    public void LoadScene(string sceneName)
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(sceneName);
    }

    public void LoadTitle() { LoadScene(SceneNames.Title); }
    public void LoadLobby() { LoadScene(SceneNames.Lobby); }
    public void LoadIntroCutscene() { LoadScene(SceneNames.IntroCutscene); }
    public void LoadChimneyCutscene() { LoadScene(SceneNames.ChimneyCutscene); }
    public void LoadBalloonsCutscene() { LoadScene(SceneNames.BalloonsCutscene); }
    public void LoadFinal() { LoadScene(SceneNames.Final); }

    public void LoadMiniGame(int game)
    {
        string sceneName;
        switch (game)
        {
            case 1: sceneName = SceneNames.MiniGame1; break;
            case 2: sceneName = SceneNames.MiniGame2; break;
            case 3: sceneName = SceneNames.MiniGame3; break;
            default:
                Debug.LogWarning("GameManager.LoadMiniGame: неизвестный номер игры " + game);
                return;
        }
        CurrentMiniGame = game;
        if (game == 2) ClearFrozenOrnaments();
        ResetGameScores(game);
        LoadScene(sceneName);
    }

    public void StartNewGame()
    {
        ClearFrozenOrnaments();
        ResetAllScores();
        LoadMiniGame(1);
    }

    public void ReplayCurrentMiniGame()
    {
        LoadMiniGame(CurrentMiniGame >= 1 ? CurrentMiniGame : 1);
    }

    public void LoadNextAfterMiniGame()
    {
        switch (CurrentMiniGame)
        {
            case 1: LoadChimneyCutscene(); break;
            case 2: LoadBalloonsCutscene(); break;
            case 3: LoadFinal(); break;
            default: LoadLobby(); break;
        }
    }

    public void LoadAfterCutscene(string cutsceneSceneName)
    {
        switch (cutsceneSceneName)
        {
            case SceneNames.IntroCutscene: LoadLobby(); break;
            case SceneNames.ChimneyCutscene: LoadMiniGame(2); break;
            case SceneNames.BalloonsCutscene: LoadMiniGame(3); break;
            default: LoadLobby(); break;
        }
    }
}
