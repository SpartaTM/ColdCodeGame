using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class MiniGame3Manager : MonoBehaviour
{
    [System.Serializable]
    private struct PilotArt
    {
        public Sprite body;
        public Sprite boot;
    }

    [Header("Спрайты")]
    [SerializeField] private Sprite balloonSprite;
    [SerializeField] private Sprite cloudSprite;
    [SerializeField] private Sprite[] giftSprites;
    [SerializeField] private PilotArt blue;
    [SerializeField] private PilotArt green;
    [SerializeField] private PilotArt pink;
    [SerializeField] private PilotArt red;
    [SerializeField] private PilotArt yellow;

    [Header("Раунд")]
    [SerializeField, Min(1)] private int minPlayers = 2;
    [SerializeField, Min(1f)] private float roundSeconds = 60f;
    [SerializeField, Min(0)] private int giftPoints = 10;
    [SerializeField, Min(0)] private int cloudPenalty = 5;
    [SerializeField, Min(0f)] private float stunSeconds = 0.9f;
    [SerializeField] private RectTransform fieldArea;
    [SerializeField] private GameObject hudRoot;
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private TMP_Text timerText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private RoundLeaderboardUI roundLeaderboard;

    private const float PilotX = 0.14f;
    private const float MinAltitude = 0.22f;
    private const float MaxAltitude = 0.78f;
    private const float ClimbSpeed = 1.05f;

    private static readonly float[] SpawnAltitudes = { 0.24f, 0.37f, 0.50f, 0.63f, 0.76f };

    private sealed class Pilot
    {
        public PlayerData player;
        public RectTransform course;
        public RectTransform rig;
        public CanvasGroup rigGroup;
        public TMP_Text scoreText;
        public readonly List<FlightItem> items = new List<FlightItem>();
        public float altitude = 0.5f;
        public float phoneInput;
        public float stunnedUntil;
        public bool hitVisible;
        public int gifts;
        public int score;
    }

    private sealed class FlightItem
    {
        public RectTransform view;
        public float x;
        public float altitude;
        public bool gift;
    }

    private readonly List<Pilot> pilots = new List<Pilot>();
    private readonly Dictionary<string, Pilot> byId = new Dictionary<string, Pilot>();
    private NetworkManager network;
    private bool ready;
    private bool playing;
    private bool finished;
    private bool lastSpawnWasCloud;
    private float roundEnd;
    private float nextSpawn;
    private int displayedSecond = -1;

    private void OnEnable()
    {
        GameManager.EnsureExists().OnPlayersChanged += TryStart;
        network = NetworkManager.EnsureExists();
        network.OnFly += OnPhoneFly;
    }

    private void OnDisable()
    {
        if (GameManager.HasInstance) GameManager.Instance.OnPlayersChanged -= TryStart;
        if (network != null) network.OnFly -= OnPhoneFly;
    }

    private void Start()
    {
        roundLeaderboard.Hide();
        ShowTime(Mathf.CeilToInt(roundSeconds));
        network.SendModeToPhones("game3");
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
            AddPilot(players[i], i, players.Count);

        float now = Time.unscaledTime;
        roundEnd = now + roundSeconds;
        nextSpawn = now + 0.7f;
        playing = true;
        statusText.text = $"Телефон: вверх и вниз · Подарок +{giftPoints} · Туча −{cloudPenalty}";
    }

    private void AddPilot(PlayerData player, int index, int count)
    {
        RectTransform lane = CreateRect(fieldArea, $"Lane_{index + 1}",
            new Vector2(0f, 1f - (float)(index + 1) / count),
            new Vector2(1f, 1f - (float)index / count));
        lane.offsetMin = new Vector2(0f, 3f);
        lane.offsetMax = new Vector2(0f, -3f);
        Image laneShade = lane.gameObject.AddComponent<Image>();
        laneShade.color = index % 2 == 0 ? new Color(0.055f, 0.12f, 0.25f, 0.78f)
            : new Color(0.11f, 0.19f, 0.36f, 0.78f);
        laneShade.raycastTarget = false;

        RectTransform card = CreateRect(lane, "PilotInfo", Vector2.zero, new Vector2(0.17f, 1f));
        Image cardShade = card.gameObject.AddComponent<Image>();
        cardShade.color = new Color(0.045f, 0.09f, 0.19f, 0.9f);
        cardShade.raycastTarget = false;

        TMP_Text name = CreateText(card, "Name", 23f, new Vector2(0.08f, 0.49f), new Vector2(0.92f, 0.91f));
        name.text = player.name;
        name.richText = false;
        TMP_Text score = CreateText(card, "Score", 19f, new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.48f));

        RectTransform course = CreateRect(lane, "FlightPath", new Vector2(0.17f, 0f), Vector2.one);
        course.gameObject.AddComponent<RectMask2D>();
        RectTransform rig = CreateRect(course, "BalloonAndGnome", Vector2.zero, Vector2.zero);
        SetPoint(rig, PilotX, 0.5f);
        CanvasGroup rigGroup = rig.gameObject.AddComponent<CanvasGroup>();
        rigGroup.blocksRaycasts = false;

        AddArt(rig, "Balloons", balloonSprite, new Vector2(0.06f, 0.25f), new Vector2(0.94f, 1f));
        PilotArt art = GetArt(player.GetColor());
        AddArt(rig, "Gnome", art.body, new Vector2(0.24f, 0f), new Vector2(0.76f, 0.51f));
        AddArt(rig, "Boot", art.boot, new Vector2(0.24f, 0f), new Vector2(0.76f, 0.51f));

        var pilot = new Pilot { player = player, course = course, rig = rig, rigGroup = rigGroup, scoreText = score };
        pilots.Add(pilot);
        byId.Add(player.playerId, pilot);
        GameManager.Instance.SetRoundScore(player.playerId, 3, 0);
        RefreshScore(pilot, false);
    }

    private PilotArt GetArt(Color color)
    {
        Color.RGBToHSV(color, out float hue, out float saturation, out _);
        if (saturation < 0.1f) return blue;
        float degrees = hue * 360f;
        if (degrees < 25f || degrees >= 350f) return red;
        if (degrees < 75f) return yellow;
        if (degrees < 165f) return green;
        return degrees >= 260f ? pink : blue;
    }

    private void OnPhoneFly(string playerId, float value)
    {
        if (playing && byId.TryGetValue(playerId, out Pilot pilot))
            pilot.phoneInput = Mathf.Clamp(value, -1f, 1f);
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

        float dt = Time.unscaledDeltaTime;
        ShowTime(Mathf.CeilToInt(roundEnd - now));
        float progress = Mathf.Clamp01(1f - (roundEnd - now) / roundSeconds);
        if (now >= nextSpawn)
        {
            SpawnWave();
            nextSpawn = now + Mathf.Lerp(1.0f, 0.63f, progress);
        }

        float speed = Mathf.Lerp(0.34f, 0.55f, progress);
        for (int i = 0; i < pilots.Count; i++)
        {
            Pilot pilot = pilots[i];
            bool stunned = now < pilot.stunnedUntil;
            if (!stunned)
            {
                if (pilot.hitVisible) RefreshScore(pilot, false);
                float keys = KeyboardInput(i);
                float input = keys != 0f ? keys : pilot.phoneInput;
                pilot.altitude = Mathf.Clamp(pilot.altitude + input * ClimbSpeed * dt, MinAltitude, MaxAltitude);
            }

            SetPoint(pilot.rig, PilotX, pilot.altitude);
            float rigSize = Mathf.Min(94f, pilot.course.rect.height * 0.47f);
            pilot.rig.sizeDelta = new Vector2(rigSize * 0.92f, rigSize);
            pilot.rig.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(now * 3f + i) * 5f);
            pilot.rigGroup.alpha = stunned ? 0.50f + Mathf.PingPong(now * 7f, 0.5f) : 1f;
            MoveItems(pilot, speed * dt, now);
        }
    }

    private static float KeyboardInput(int index)
    {
        Keyboard keys = Keyboard.current;
        if (keys == null || index > 1) return 0f;
        Key up = index == 0 ? Key.W : Key.UpArrow;
        Key down = index == 0 ? Key.S : Key.DownArrow;
        return (keys[up].isPressed ? 1f : 0f) - (keys[down].isPressed ? 1f : 0f);
    }

    private void SpawnWave()
    {
        // Один и тот же маршрут для всех дорожек.
        bool gift = lastSpawnWasCloud || Random.value < 0.62f;
        lastSpawnWasCloud = !gift;
        float altitude = SpawnAltitudes[Random.Range(0, SpawnAltitudes.Length)];
        Sprite sprite = gift ? giftSprites[Random.Range(0, giftSprites.Length)] : cloudSprite;
        foreach (Pilot pilot in pilots)
            SpawnItem(pilot, gift, altitude, sprite, 1.045f);
    }

    private void SpawnItem(Pilot pilot, bool gift, float altitude, Sprite sprite, float x)
    {
        RectTransform view = AddArt(pilot.course, gift ? "Gift" : "SnowCloud", sprite, Vector2.zero, Vector2.zero);
        SetPoint(view, x, altitude);
        pilot.items.Add(new FlightItem { view = view, x = x, altitude = altitude, gift = gift });
        pilot.rig.SetAsLastSibling();
    }

    private void MoveItems(Pilot pilot, float distance, float now)
    {
        float width = pilot.course.rect.width;
        float height = pilot.course.rect.height;
        if (width <= 0f || height <= 0f) return;

        for (int i = pilot.items.Count - 1; i >= 0; i--)
        {
            FlightItem item = pilot.items[i];
            float previousX = item.x;
            item.x -= distance;
            SetPoint(item.view, item.x, item.altitude);
            float size = Mathf.Min(item.gift ? 66f : 112f, height * (item.gift ? 0.29f : 0.39f));
            item.view.sizeDelta = new Vector2(item.gift ? size : size * 1.14f, size);

            float contactX = (item.view.sizeDelta.x * 0.37f + pilot.rig.sizeDelta.x * 0.29f) / width;
            float contactY = item.gift ? 0.15f : 0.18f;
            bool touches = previousX >= PilotX - contactX && item.x <= PilotX + contactX
                && Mathf.Abs(item.altitude - pilot.altitude) <= contactY;
            if (touches) ApplyContact(pilot, item.gift, now);
            if (!touches && item.x > -0.07f) continue;
            Destroy(item.view.gameObject);
            pilot.items.RemoveAt(i);
        }
    }

    private void ApplyContact(Pilot pilot, bool gift, float now)
    {
        if (gift)
        {
            pilot.gifts++;
            pilot.score += giftPoints;
        }
        else
        {
            pilot.score = Mathf.Max(0, pilot.score - cloudPenalty);
            pilot.stunnedUntil = now + stunSeconds;
        }
        RefreshScore(pilot, now < pilot.stunnedUntil);
    }

    private void RefreshScore(Pilot pilot, bool hitCloud)
    {
        pilot.hitVisible = hitCloud;
        pilot.scoreText.text = hitCloud ? $"{pilot.score} очк. · туча" : $"{pilot.score} очк. · {pilot.gifts} шт.";
        pilot.scoreText.color = hitCloud ? new Color(1f, 0.60f, 0.57f) : new Color(1f, 0.85f, 0.49f);
    }

    private void ShowTime(int seconds)
    {
        if (displayedSecond == seconds) return;
        displayedSecond = seconds;
        timerText.text = $"{seconds / 60}:{seconds % 60:00}";
    }

    private void FinishRound()
    {
        playing = false;
        finished = true;
        foreach (Pilot pilot in pilots)
            GameManager.Instance.SetRoundScore(pilot.player.playerId, 3, pilot.score);

        network.SendModeToPhones("waiting");
        hudRoot.SetActive(false);
        roundLeaderboard.Show(3);
    }

    private static RectTransform CreateRect(Transform parent, string name, Vector2 min, Vector2 max)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static void SetPoint(RectTransform rect, float x, float y)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(x, y);
        rect.anchoredPosition = Vector2.zero;
    }

    private static RectTransform AddArt(Transform parent, string name, Sprite sprite, Vector2 min, Vector2 max)
    {
        RectTransform rect = CreateRect(parent, name, min, max);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        return rect;
    }

    private TMP_Text CreateText(Transform parent, string name, float size, Vector2 min, Vector2 max)
    {
        RectTransform rect = CreateRect(parent, name, min, max);
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.fontSize = size;
        text.fontSizeMin = 10f;
        text.fontSizeMax = size;
        text.enableAutoSizing = true;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Truncate;
        text.raycastTarget = false;
        return text;
    }
}
