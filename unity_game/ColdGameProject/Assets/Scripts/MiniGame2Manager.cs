using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class MiniGame2Manager : MonoBehaviour
{
    private enum EyePhase { Green, Warning, Red }

    [System.Serializable]
    private struct ClimberArt
    {
        public Sprite body;
        public Sprite boot;
    }

    [Header("Трасса")]
    [SerializeField] private Camera trackCamera;
    [SerializeField] private Transform climbersRoot;
    [SerializeField] private Transform startPoint;
    [SerializeField] private Transform windowPoint;
    [SerializeField] private float cameraTopY = 42.2f;
    [SerializeField] private float laneWidth = 6.6f;
    [SerializeField] private float windowWidth = 2.85f;

    [Header("Гномы и игрушка")]
    [SerializeField] private ClimberArt blue;
    [SerializeField] private ClimberArt green;
    [SerializeField] private ClimberArt pink;
    [SerializeField] private ClimberArt red;
    [SerializeField] private ClimberArt yellow;
    [SerializeField] private GameObject ornamentPrefab;
    [SerializeField] private Material spriteMaterial;

    [Header("Фазы глаза")]
    [SerializeField] private Image eyeImage;
    [SerializeField] private Sprite closedEye;
    [SerializeField] private Sprite warningEye;
    [SerializeField] private Sprite openEye;
    [SerializeField] private TMP_Text phaseText;
    [SerializeField] private Vector2 greenDuration = new Vector2(3.8f, 5.6f);
    [SerializeField] private float warningDuration = 1.6f;
    [SerializeField] private float redDuration = 2.4f;

    [Header("Раунд")]
    [SerializeField] private int minPlayers = 2;
    [SerializeField] private float roundDuration = 90f;
    [SerializeField] private float climbStep = 0.023f;
    [SerializeField] private float tapInterval = 0.16f;
    [SerializeField] private TMP_Text timerText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text standingsText;
    [SerializeField] private GameObject hudRoot;
    [SerializeField] private RoundLeaderboardUI roundLeaderboard;

    private sealed class Climber
    {
        public PlayerData player;
        public Transform root;
        public Transform pose;
        public SpriteRenderer body;
        public SpriteRenderer boot;
        public Transform ornamentRoot;
        public SpriteRenderer ornamentBase;
        public SpriteRenderer ornamentHat;
        public float lane;
        public float width;
        public float height;
        public float visualHeight;
        public float nextTap;
        public float cycle;
        public int place;
        public bool isToy;

        public bool Resolved => isToy || place > 0;
    }

    private readonly List<Climber> climbers = new List<Climber>();
    private readonly Dictionary<string, Climber> byId = new Dictionary<string, Climber>();
    private NetworkManager network;
    private EyePhase phase;
    private bool ready;
    private bool playing;
    private bool finished;
    private float phaseEnd;
    private float roundEnd;
    private float cameraStartY;
    private float cameraVelocity;
    private int arrivals;
    private int resolvedCount;
    private int lastSecond = -1;

    private void OnEnable()
    {
        GameManager.EnsureExists().OnPlayersChanged += TryStart;
        network = NetworkManager.EnsureExists();
        network.OnClimb += OnClimb;
    }

    private void OnDisable()
    {
        if (GameManager.HasInstance) GameManager.Instance.OnPlayersChanged -= TryStart;
        if (network != null) network.OnClimb -= OnClimb;
    }

    private void Start()
    {
        cameraStartY = trackCamera.transform.position.y;
        roundLeaderboard.Hide();
        ShowPhase(EyePhase.Green, 0f);
        network.SendModeToPhones("game2");
        ready = true;
        TryStart();
    }

    private void TryStart()
    {
        if (!ready || playing || finished) return;
        var players = GameManager.Instance.Players;
        if (players.Count < minPlayers)
        {
            statusText.text = $"Ожидаем гномов: {players.Count}/{minPlayers}";
            return;
        }

        for (int i = 0; i < players.Count; i++)
            AddClimber(players[i], i, players.Count);

        playing = true;
        roundEnd = Time.unscaledTime + roundDuration;
        statusText.text = "Доберитесь по ветвям до окна!";
        ShowPhase(EyePhase.Green, Time.unscaledTime);
        RefreshStandings();
    }

    private void AddClimber(PlayerData player, int index, int count)
    {
        var root = new GameObject("Climber_" + player.playerId).transform;
        root.SetParent(climbersRoot, false);
        var pose = new GameObject("ClimbPose").transform;
        pose.SetParent(root, false);
        ClimberArt art = GetArt(player.GetColor());
        var climber = new Climber
        {
            player = player,
            root = root,
            pose = pose,
            body = MakeRenderer(pose, "Body", art.body, 12),
            boot = MakeRenderer(pose, "Boot", art.boot, 13),
            lane = ((index + 0.5f) / count) - 0.5f,
            width = Mathf.Min(1.02f, laneWidth / count * 0.8f)
        };
        GameObject ornament = ornamentPrefab != null
            ? Instantiate(ornamentPrefab, root)
            : CreateFallbackOrnament(root);
        ornament.name = "GnomeOrnament";
        climber.ornamentRoot = ornament.transform;
        climber.ornamentBase = ornament.transform.Find("OrnamentBase")?.GetComponent<SpriteRenderer>();
        climber.ornamentHat = ornament.transform.Find("OrnamentHat")?.GetComponent<SpriteRenderer>();
        if (climber.ornamentHat != null)
        {
            climber.ornamentHat.color = player.GetColor();
        }
        ornament.SetActive(false);
        climbers.Add(climber);
        byId.Add(player.playerId, climber);
        GameManager.Instance.SetTurnedIntoToy(player.playerId, false);
        PlaceClimber(climber);
    }

    private SpriteRenderer MakeRenderer(Transform parent, string name, Sprite sprite, int order)
    {
        var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(parent, false);
        renderer.sprite = sprite;
        renderer.sharedMaterial = spriteMaterial;
        renderer.sortingOrder = order;
        return renderer;
    }

    private GameObject CreateFallbackOrnament(Transform parent)
    {
        var fallback = new GameObject("GnomeOrnament");
        fallback.transform.SetParent(parent, false);
        return fallback;
    }

    private ClimberArt GetArt(Color color)
    {
        Color.RGBToHSV(color, out float hue, out float saturation, out _);
        if (saturation < 0.1f) return blue;
        float degrees = hue * 360f;
        if (degrees < 25f || degrees >= 350f) return red;
        if (degrees < 75f) return yellow;
        if (degrees < 165f) return green;
        return degrees >= 260f ? pink : blue;
    }

    private void Update()
    {
        if (!playing) return;
        float now = Time.unscaledTime;
        if (now >= roundEnd)
        {
            FinishRound();
            return;
        }

        AdvancePhase(now);
        int seconds = Mathf.CeilToInt(roundEnd - now);
        if (seconds != lastSecond)
        {
            lastSecond = seconds;
            timerText.text = $"{seconds / 60}:{seconds % 60:00}";
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            for (int i = 0; i < climbers.Count && i < 8 && playing; i++)
                if (keyboard[Key.Digit1 + i].isPressed)
                    TryClimb(climbers[i], now);
        }
    }

    private void LateUpdate()
    {
        if (climbers.Count == 0) return;

        float leaderY = startPoint.position.y;
        foreach (Climber climber in climbers)
        {
            if (climber.place > 0) continue;
            climber.visualHeight = Mathf.MoveTowards(climber.visualHeight, climber.height, 0.24f * Time.unscaledDeltaTime);
            PlaceClimber(climber);
            leaderY = Mathf.Max(leaderY, climber.root.position.y);
        }

        Vector3 position = trackCamera.transform.position;
        position.y = Mathf.SmoothDamp(position.y, Mathf.Clamp(leaderY + 1.8f, cameraStartY, cameraTopY),
            ref cameraVelocity, 0.4f, Mathf.Infinity, Time.unscaledDeltaTime);
        trackCamera.transform.position = position;
    }

    private void PlaceClimber(Climber climber)
    {
        float height = climber.visualHeight;
        float approach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, height));
        Vector3 position = Vector3.Lerp(startPoint.position, windowPoint.position, height);
        position.x = Mathf.Lerp(startPoint.position.x, windowPoint.position.x, approach)
            + climber.lane * Mathf.Lerp(laneWidth, windowWidth, approach);
        climber.root.position = position;

        if (climber.isToy)
        {
            if (climber.ornamentBase != null && climber.ornamentBase.sprite != null)
            {
                float ornamentWidth = Mathf.Min(0.7f, Mathf.Lerp(laneWidth, windowWidth, approach) / climbers.Count * 0.8f);
                climber.ornamentRoot.localScale = Vector3.one * (ornamentWidth / climber.ornamentBase.sprite.bounds.size.x);
            }
            return;
        }

        float width = Mathf.Lerp(climber.width, climber.width * windowWidth / laneWidth, approach);
        climber.pose.localScale = Vector3.one * (width / climber.body.sprite.bounds.size.x);
        bool moving = height < climber.height;
        climber.cycle += moving ? Time.unscaledDeltaTime * 28f : 0f;
        float wave = moving ? Mathf.Sin(climber.cycle) : 0f;
        climber.pose.localRotation = Quaternion.Euler(0f, 0f, wave * 7f);
        climber.pose.localPosition = Vector3.up * (Mathf.Abs(wave) * 0.06f);
        climber.boot.transform.localPosition = new Vector3(wave * 0.18f, -wave * 0.24f, 0f);
    }

    private void AdvancePhase(float now)
    {
        if (now < phaseEnd) return;
        ShowPhase(phase == EyePhase.Green ? EyePhase.Warning : phase == EyePhase.Warning ? EyePhase.Red : EyePhase.Green, now);
    }

    private void ShowPhase(EyePhase next, float now)
    {
        phase = next;
        switch (next)
        {
            case EyePhase.Warning:
                phaseEnd = now + warningDuration;
                eyeImage.sprite = warningEye;
                phaseText.text = "Тс-с-с!\nОтпустите кнопку";
                phaseText.color = new Color(1f, 0.8f, 0.34f);
                break;
            case EyePhase.Red:
                phaseEnd = now + redDuration;
                eyeImage.sprite = openEye;
                phaseText.text = "Замри!";
                phaseText.color = new Color(1f, 0.45f, 0.46f);
                break;
            default:
                phaseEnd = now + Random.Range(greenDuration.x, greenDuration.y);
                eyeImage.sprite = closedEye;
                phaseText.text = "Можно лезть!";
                phaseText.color = new Color(0.64f, 1f, 0.73f);
                break;
        }
    }

    private void OnClimb(string id)
    {
        if (byId.TryGetValue(id, out Climber climber))
            TryClimb(climber, Time.unscaledTime);
    }

    private void TryClimb(Climber climber, float now)
    {
        if (!playing || climber.Resolved || now >= roundEnd) return;
        AdvancePhase(now);
        if (phase == EyePhase.Red)
        {
            climber.isToy = true;
            climber.visualHeight = climber.height;
            climber.pose.gameObject.SetActive(false);
            climber.ornamentRoot.gameObject.SetActive(true);
            GameManager.Instance.SetTurnedIntoToy(climber.player.playerId, true);
            network.SendPlayerMode(climber.player.playerId, "toy");
            statusText.text = $"{climber.player.name} теперь ёлочная игрушка!";
            ResolveClimber();
            return;
        }

        if (now < climber.nextTap) return;
        climber.nextTap = now + tapInterval;
        climber.height = Mathf.Clamp01(climber.height + climbStep);
        if (climber.height >= 1f)
        {
            climber.place = ++arrivals;
            climber.visualHeight = 1f;
            climber.pose.gameObject.SetActive(false);
            network.SendPlayerMode(climber.player.playerId, "finished");
            statusText.text = $"{climber.player.name} добрался до окна! Место: {climber.place}";
            ResolveClimber();
        }
        else RefreshStandings();
    }

    private void ResolveClimber()
    {
        resolvedCount++;
        RefreshStandings();
        if (resolvedCount == climbers.Count) FinishRound();
    }

    private void RefreshStandings()
    {
        var lines = new System.Text.StringBuilder();
        foreach (Climber climber in climbers)
        {
            string name = climber.player.name.Replace("<", "‹").Replace(">", "›");
            string color = ColorUtility.ToHtmlStringRGB(climber.player.GetColor());
            lines.AppendLine($"<color=#{color}>{name}</color> · {Mathf.RoundToInt(climber.height * 100f)}%" +
                (climber.isToy ? " · игрушка" : climber.place > 0 ? $" · №{climber.place}" : ""));
        }
        standingsText.text = lines.ToString();
    }

    private void FinishRound()
    {
        playing = false;
        finished = true;
        foreach (Climber climber in climbers)
        {
            int bonus = climber.place switch { 1 => 180, 2 => 120, 3 => 60, _ => 0 };
            GameManager.Instance.SetRoundScore(climber.player.playerId, 2, Mathf.RoundToInt(climber.height * 500f) + bonus);
            if (!climber.Resolved) network.SendPlayerMode(climber.player.playerId, "finished");
        }
        hudRoot.SetActive(false);
        roundLeaderboard.Show(2);
    }
}
