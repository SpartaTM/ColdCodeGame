using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Мини-игра 2 «Замри, ёлочная игрушка!» (MiniGame2Scene).
/// Гномы карабкаются по ёлке (кнопка «Лезть» на телефоне), но должны замереть,
/// когда в комнату заходит мама или Тимми и смотрит на ёлку.
/// Не замер = превратился в ёлочную игрушку: выбывает, но очки за высоту остаются.
/// Игрушки-призраки могут «пакостить» живым гномам (кнопка становится фиолетовой).
/// Рейтинг: очки за высоту + бонус за порядок прибытия к окну + за пакости.
/// </summary>
public class MiniGame2Manager : MonoBehaviour
{
    [Header("Игроки")]
    public int minPlayers = 2;
    public float maxRoundSeconds = 120f;
    public float climbStep = 0.02f;        // доля высоты ёлки за одно нажатие
    public float tapCooldown = 0.12f;      // минимальный интервал между нажатиями
    public Sprite[] gnomeSprites;          // спрайты гномов по кругу
    public TMP_FontAsset font;

    [Header("Трасса")]
    public RectTransform trackArea;       // область ёлки, по которой лезут гномы
    public float tokenSpacing = 90f;       // расстояние между колонками гномов
    public TMP_Text windowLabel;           // подпись у окна наверху

    [Header("Стража (мама / Тимми)")]
    public GameObject watcherPanel;
    public Image watcherImage;
    public Sprite momSprite;
    public Sprite timmiSprite;
    public TMP_Text watcherText;
    public Image warningBar;              // заполняемая полоска «Тс-с-с!»

    [Header("HUD")]
    public TMP_Text timerText;
    public TMP_Text statusText;
    public TMP_Text hintText;
    public GameObject rulesPanel;
    public Button startButton;
    public RectTransform scoreboardContainer;
    public RoundLeaderboardUI roundLeaderboard;

    [Header("Настройки стражи")]
    public float pauseBeforeWatchMin = 3.5f;
    public float pauseBeforeWatchMax = 6f;
    public float warningSeconds = 2f;
    public float gazeSeconds = 2.6f;

    private class ClimbPlayer
    {
        public PlayerData data;
        public RectTransform token;
        public Image body;
        public Image badge;
        public TMP_Text label;
        public float height;          // 0..1
        public int heightScore;       // очки за высоту (сохраняются всегда)
        public int bonusScore;        // бонус за порядок прибытия
        public int sabotageScore;     // бонусы за «пакости» призрака
        public int arrivalPlace;      // 0 = ещё не пришёл
        public bool isToy;
        public float lastTapTime;
        public float blockedUntil;    // отвлечён «пакостью»
        public float nextSabotageTime;

        public int Score { get { return heightScore + bonusScore + sabotageScore; } }
    }

    private readonly List<ClimbPlayer> climbers = new List<ClimbPlayer>();
    private readonly Dictionary<string, ClimbPlayer> climbersById = new Dictionary<string, ClimbPlayer>();
    private readonly List<GameObject> scoreRows = new List<GameObject>();

    private NetworkManager networkManager;
    private Coroutine watchRoutine;
    private bool roundStarted;
    private bool roundFinished;
    private bool gazeActive;
    private float roundEndTime;
    private int nextArrivalPlace = 1;
    private bool sabotageAppliedThisGaze;

    private static readonly Color NormalColor = Color.white;
    private static readonly Color ToyColor = new Color(0.62f, 0.84f, 1f, 1f);
    private static readonly Color SabotageColor = new Color(0.85f, 0.45f, 1f, 1f);

    /// <summary>Тестовый хук: немедленно начать взгляд, не дожидаясь паузы.</summary>
    [HideInInspector] public bool debugForceGaze;

    public bool GazeActive { get { return gazeActive; } }

    private void OnEnable()
    {
        GameManager.EnsureExists().OnPlayersChanged += HandlePlayersChanged;
        networkManager = NetworkManager.EnsureExists();
        networkManager.OnClimb += OnPhoneClimb;
        networkManager.OnSabotage += OnPhoneSabotage;
        networkManager.OnPlayerJoined += HandlePlayerJoined;

        if (startButton != null)
            startButton.onClick.AddListener(StartRound);
    }

    private void OnDisable()
    {
        if (GameManager.HasInstance)
            GameManager.Instance.OnPlayersChanged -= HandlePlayersChanged;

        if (networkManager != null)
        {
            networkManager.OnClimb -= OnPhoneClimb;
            networkManager.OnSabotage -= OnPhoneSabotage;
            networkManager.OnPlayerJoined -= HandlePlayerJoined;
        }

        if (startButton != null)
            startButton.onClick.RemoveListener(StartRound);
    }

    private void Start()
    {
        if (watcherPanel != null) watcherPanel.SetActive(false);
        if (roundLeaderboard != null) roundLeaderboard.Hide();
        if (rulesPanel != null) rulesPanel.SetActive(true);
        if (windowLabel != null) windowLabel.text = "Окно наверх!";

        NetworkManager.Instance.SendModeToPhones("game2");
        UpdateWaitingStatus();
        TryStartRound();
    }

    private void Update()
    {
        if (!roundStarted || roundFinished)
            return;

        if (Time.time >= roundEndTime)
        {
            FinishRound();
            return;
        }

        if (timerText != null)
        {
            float left = Mathf.Max(0f, roundEndTime - Time.time);
            timerText.text = Mathf.FloorToInt(left / 60f) + ":" + Mathf.FloorToInt(left % 60f).ToString("00");
        }

        // Локальная клавиатура: цифры 1-8 = «лезть» для гнома по порядку
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            for (int i = 0; i < climbers.Count && i < 8; i++)
            {
                Key key = Key.Digit1 + i;
                if (keyboard[key].wasPressedThisFrame)
                    TryClimb(climbers[i], false);
            }
        }

        RefreshSabotageVisuals();
    }

    // ------------------------------------------------------------------
    // Раунд
    // ------------------------------------------------------------------

    private void HandlePlayersChanged()
    {
        if (!roundStarted) TryStartRound();
        else UpdateWaitingStatus();
    }

    private void HandlePlayerJoined(string playerId, string playerName, string colorHex)
    {
        if (!roundStarted) TryStartRound();
    }

    private void TryStartRound()
    {
        if (roundStarted || roundFinished) return;
        if (GameManager.Instance.Players.Count >= minPlayers) StartRound();
        else UpdateWaitingStatus();
    }

    private void UpdateWaitingStatus()
    {
        if (statusText == null || roundStarted) return;
        int count = GameManager.Instance.Players.Count;
        statusText.text = "Ожидаем гномов: " + count + "/" + minPlayers;
        if (hintText != null && !roundStarted)
            hintText.text = "Подключитесь с телефона по QR-коду в лобби";
        if (startButton != null)
            startButton.interactable = count >= minPlayers && !roundStarted && !roundFinished;
    }

    public void StartRound()
    {
        if (roundStarted || roundFinished) return;

        GameManager gameManager = GameManager.Instance;
        if (gameManager.Players.Count < minPlayers)
        {
            UpdateWaitingStatus();
            return;
        }
        if (trackArea == null)
        {
            Debug.LogError("MiniGame2Manager: не назначена Track Area.", this);
            return;
        }

        roundStarted = true;
        roundEndTime = Time.time + maxRoundSeconds;
        nextArrivalPlace = 1;
        climbers.Clear();
        climbersById.Clear();

        if (rulesPanel != null) rulesPanel.SetActive(false);
        if (startButton != null) startButton.interactable = false;
        if (statusText != null) statusText.text = "Лезьте к окну и замирайте, когда на вас смотрят!";
        if (hintText != null) hintText.text = "Цифры 1-8 на клавиатуре или нажатие на гнома — «лезть» (для доски без телефонов)";

        List<PlayerData> participants = new List<PlayerData>(gameManager.Players);
        float center = (participants.Count - 1) * 0.5f;

        for (int i = 0; i < participants.Count; i++)
        {
            PlayerData player = participants[i];
            gameManager.SetRoundScore(player.playerId, 2, 0);
            gameManager.SetTurnedIntoToy(player.playerId, false);
            climbers.Add(BuildClimbPlayer(player, i - center));
            climbersById[player.playerId] = climbers[climbers.Count - 1];
        }

        RebuildScoreboard();

        if (watchRoutine != null) StopCoroutine(watchRoutine);
        watchRoutine = StartCoroutine(WatchLoop());
    }

    private ClimbPlayer BuildClimbPlayer(PlayerData player, float columnOffset)
    {
        ClimbPlayer cp = new ClimbPlayer();
        cp.data = player;

        GameObject tokenObject = new GameObject("Gnome_" + player.name, typeof(RectTransform));
        tokenObject.transform.SetParent(trackArea, false);
        cp.token = tokenObject.GetComponent<RectTransform>();
        cp.token.anchorMin = new Vector2(0.5f, 0f);
        cp.token.anchorMax = new Vector2(0.5f, 0f);
        cp.token.pivot = new Vector2(0.5f, 0f);
        cp.token.sizeDelta = new Vector2(110f, 110f);
        cp.token.anchoredPosition = new Vector2(columnOffset * tokenSpacing, 0f);

        GameObject badgeObject = new GameObject("Badge", typeof(RectTransform));
        badgeObject.transform.SetParent(tokenObject.transform, false);
        cp.badge = badgeObject.AddComponent<Image>();
        cp.badge.color = player.GetColor();
        RectTransform badgeRect = badgeObject.GetComponent<RectTransform>();
        badgeRect.anchorMin = Vector2.zero;
        badgeRect.anchorMax = Vector2.one;
        badgeRect.offsetMin = Vector2.zero;
        badgeRect.offsetMax = Vector2.zero;

        GameObject bodyObject = new GameObject("Body", typeof(RectTransform));
        bodyObject.transform.SetParent(tokenObject.transform, false);
        cp.body = bodyObject.AddComponent<Image>();
        if (gnomeSprites != null && gnomeSprites.Length > 0)
            cp.body.sprite = gnomeSprites[climbers.Count % gnomeSprites.Length];
        cp.body.preserveAspect = true;
        RectTransform bodyRect = bodyObject.GetComponent<RectTransform>();
        bodyRect.anchorMin = new Vector2(0.12f, 0.12f);
        bodyRect.anchorMax = new Vector2(0.88f, 0.88f);
        bodyRect.offsetMin = Vector2.zero;
        bodyRect.offsetMax = Vector2.zero;

        GameObject labelObject = new GameObject("Name", typeof(RectTransform));
        labelObject.transform.SetParent(tokenObject.transform, false);
        cp.label = labelObject.AddComponent<TextMeshProUGUI>();
        if (font != null) cp.label.font = font;
        cp.label.text = player.name;
        cp.label.fontSize = 30f;
        cp.label.fontStyle = FontStyles.Bold;
        cp.label.color = Color.white;
        cp.label.alignment = TextAlignmentOptions.Center;
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(-0.6f, 1f);
        labelRect.anchorMax = new Vector2(1.6f, 1.6f);
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;

        // Нажатие на гнома на доске = «лезть»
        Image hitArea = tokenObject.AddComponent<Image>();
        hitArea.color = new Color(1f, 1f, 1f, 0f);
        Button button = tokenObject.AddComponent<Button>();
        button.targetGraphic = hitArea;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(delegate { TryClimb(cp, false); });

        return cp;
    }

    // ------------------------------------------------------------------
    // Ввод
    // ------------------------------------------------------------------

    private void OnPhoneClimb(string playerId) { HandleClimbById(playerId, false); }
    private void OnPhoneSabotage(string playerId) { HandleSabotageById(playerId); }

    private void HandleClimbById(string playerId, bool local)
    {
        ClimbPlayer cp;
        if (climbersById.TryGetValue(playerId, out cp)) TryClimb(cp, local);
    }

    private void HandleSabotageById(string playerId)
    {
        ClimbPlayer ghost;
        if (!roundStarted || roundFinished) return;
        if (!climbersById.TryGetValue(playerId, out ghost) || !ghost.isToy) return;
        if (Time.time < ghost.nextSabotageTime) return;

        ClimbPlayer target = PickSabotageTarget();
        if (target == null) return;

        ghost.nextSabotageTime = Time.time + 3f;
        target.blockedUntil = Time.time + 4f;
        ghost.sabotageScore += 15;
        PublishScore(ghost);

        if (statusText != null)
            statusText.text = "Призрак " + ghost.data.name + " подсветил " + target.data.name + "!";
    }

    private ClimbPlayer PickSabotageTarget()
    {
        List<ClimbPlayer> alive = new List<ClimbPlayer>();
        foreach (ClimbPlayer cp in climbers)
            if (!cp.isToy) alive.Add(cp);
        if (alive.Count == 0) return null;
        return alive[Random.Range(0, alive.Count)];
    }

    private void TryClimb(ClimbPlayer cp, bool local)
    {
        if (!roundStarted || roundFinished || cp == null) return;
        if (cp.isToy || cp.arrivalPlace > 0) return;
        if (Time.time < cp.blockedUntil) return;
        if (Time.time - cp.lastTapTime < tapCooldown) return;
        cp.lastTapTime = Time.time;

        if (gazeActive)
        {
            TurnIntoToy(cp);
            return;
        }

        cp.height = Mathf.Clamp01(cp.height + climbStep);
        ApplyTokenPosition(cp);
        UpdateHeightScore(cp);

        if (cp.height >= 1f)
        {
            cp.arrivalPlace = nextArrivalPlace;
            int bonus = ArrivalBonus(nextArrivalPlace);
            nextArrivalPlace++;
            cp.bonusScore += bonus;
            PublishScore(cp);
            if (statusText != null)
                statusText.text = cp.data.name + " добрался до окна! Место: " + cp.arrivalPlace + " (+" + bonus + ")";
        }
    }

    private static int ArrivalBonus(int place)
    {
        switch (place)
        {
            case 1: return 150;
            case 2: return 100;
            case 3: return 60;
            default: return 30;
        }
    }

    private void TurnIntoToy(ClimbPlayer cp)
    {
        if (cp.isToy) return;
        cp.isToy = true;
        cp.blockedUntil = 0f;
        GameManager.Instance.SetTurnedIntoToy(cp.data.playerId, true);
        NetworkManager.Instance.SendPlayerMode(cp.data.playerId, "toy");

        if (cp.body != null) cp.body.color = ToyColor;
        if (cp.badge != null) cp.badge.color = new Color(ToyColor.r, ToyColor.g, ToyColor.b, 0.85f);
        if (cp.label != null)
        {
            cp.label.text = cp.data.name + " (игрушка)";
            cp.label.color = ToyColor;
        }

        RefreshScoreboard();
        if (statusText != null)
            statusText.text = cp.data.name + " замер поздно и стал ёлочной игрушкой! Очки за высоту сохранены.";
    }

    private void UpdateHeightScore(ClimbPlayer cp)
    {
        cp.heightScore = Mathf.RoundToInt(cp.height * 100f) * 5;
        PublishScore(cp);
    }

    private void PublishScore(ClimbPlayer cp)
    {
        GameManager.Instance.SetRoundScore(cp.data.playerId, 2, cp.Score);
        RefreshScoreboard();
    }

    private void ApplyTokenPosition(ClimbPlayer cp)
    {
        if (cp.token == null || trackArea == null) return;
        float usableHeight = trackArea.rect.height - cp.token.sizeDelta.y * 0.6f;
        cp.token.anchoredPosition = new Vector2(cp.token.anchoredPosition.x, cp.height * usableHeight);
    }

    private void RefreshSabotageVisuals()
    {
        foreach (ClimbPlayer cp in climbers)
        {
            if (cp.body == null) continue;
            if (cp.isToy) cp.body.color = ToyColor;
            else if (Time.time < cp.blockedUntil) cp.body.color = SabotageColor;
            else cp.body.color = NormalColor;
        }
    }

    // ------------------------------------------------------------------
    // Стража: мама и Тимми
    // ------------------------------------------------------------------

    private IEnumerator WatchLoop()
    {
        yield return new WaitForSeconds(1.5f);

        while (!roundFinished)
        {
            float pause = Random.Range(pauseBeforeWatchMin, pauseBeforeWatchMax);
            float waited = 0f;
            while (waited < pause && !debugForceGaze && !roundFinished)
            {
                waited += Time.deltaTime;
                yield return null;
            }
            debugForceGaze = false;
            if (roundFinished) yield break;

            bool anyClimber = false;
            foreach (ClimbPlayer cp in climbers)
                if (!cp.isToy && cp.arrivalPlace == 0) anyClimber = true;
            if (!anyClimber) break;

            bool mom = Random.value < 0.5f;
            string watcherName = mom ? "Мама" : "Тимми";
            if (watcherImage != null) watcherImage.sprite = mom ? momSprite : timmiSprite;

            sabotageAppliedThisGaze = false;

            // --- Предупреждение «Тс-с-с!» ---
            if (watcherPanel != null) watcherPanel.SetActive(true);
            if (warningBar != null)
            {
                warningBar.gameObject.SetActive(true);
                warningBar.fillAmount = 1f;
            }
            float elapsed = 0f;
            while (elapsed < warningSeconds)
            {
                elapsed += Time.deltaTime;
                if (warningBar != null) warningBar.fillAmount = 1f - Mathf.Clamp01(elapsed / warningSeconds);
                if (watcherText != null)
                    watcherText.text = "Тс-с-с! " + watcherName + " идёт… Приготовься замереть!";
                yield return null;
                if (roundFinished) yield break;
            }

            // --- Взгляд ---
            gazeActive = true;
            if (warningBar != null) warningBar.gameObject.SetActive(false);
            if (watcherText != null)
                watcherText.text = watcherName + " смотрит! НЕ ДВИГАЙСЯ!";
            if (watcherImage != null) watcherImage.color = new Color(1f, 0.82f, 0.82f, 1f);
            if (hintText != null) hintText.text = "ЗАМРИ! Нажатия во время взгляда превращают гнома в игрушку!";

            yield return new WaitForSeconds(gazeSeconds);

            gazeActive = false;
            if (watcherImage != null) watcherImage.color = Color.white;
            if (watcherPanel != null) watcherPanel.SetActive(false);
            if (hintText != null) hintText.text = "Можно снова лезть вверх!";
            if (AllResolved()) break;
        }

        if (!roundFinished && AllResolved()) FinishRound();
    }

    private bool AllResolved()
    {
        if (climbers.Count == 0) return false;
        foreach (ClimbPlayer cp in climbers)
            if (!cp.isToy && cp.arrivalPlace == 0) return false;
        return true;
    }

    // ------------------------------------------------------------------
    // Итоги
    // ------------------------------------------------------------------

    private void FinishRound()
    {
        if (roundFinished) return;
        roundFinished = true;
        gazeActive = false;

        if (watchRoutine != null) StopCoroutine(watchRoutine);
        if (watcherPanel != null) watcherPanel.SetActive(false);
        if (startButton != null) startButton.interactable = false;

        // Каждому участнику фиксируем итоговый счёт раунда
        foreach (ClimbPlayer cp in climbers)
            GameManager.Instance.SetRoundScore(cp.data.playerId, 2, cp.Score);

        if (statusText != null)
            statusText.text = "Раунд завершён! Смотрите таблицу лидеров.";

        if (roundLeaderboard != null) roundLeaderboard.Show(2);
        else Debug.LogError("MiniGame2Manager: не назначен RoundLeaderboardUI.", this);
    }

    // ------------------------------------------------------------------
    // Табло очков на доске
    // ------------------------------------------------------------------

    private void RebuildScoreboard()
    {
        foreach (GameObject row in scoreRows) if (row != null) Destroy(row);
        scoreRows.Clear();
        if (scoreboardContainer == null) return;

        VerticalLayoutGroup layout = scoreboardContainer.GetComponent<VerticalLayoutGroup>();
        if (layout == null)
        {
            layout = scoreboardContainer.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
        }

        List<ClimbPlayer> sorted = new List<ClimbPlayer>(climbers);
        sorted.Sort(delegate (ClimbPlayer a, ClimbPlayer b) { return b.Score.CompareTo(a.Score); });

        foreach (ClimbPlayer cp in sorted)
        {
            GameObject row = new GameObject("ScoreRow_" + cp.data.name, typeof(RectTransform));
            row.transform.SetParent(scoreboardContainer, false);
            scoreRows.Add(row);

            Image bg = row.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.35f);
            HorizontalLayoutGroup h = row.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(12, 12, 4, 4);
            h.spacing = 10f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 46f;

            GameObject dot = new GameObject("Dot", typeof(RectTransform));
            dot.transform.SetParent(row.transform, false);
            Image dotImage = dot.AddComponent<Image>();
            dotImage.color = cp.isToy ? ToyColor : cp.data.GetColor();
            LayoutElement dotLe = dot.AddComponent<LayoutElement>();
            dotLe.preferredWidth = 26f;
            dotLe.preferredHeight = 26f;

            AddScoreCell(row.transform, cp.data.name + (cp.isToy ? " 🧸" : ""), 1f, TextAlignmentOptions.MidlineLeft, cp.isToy ? ToyColor : Color.white);
            AddScoreCell(row.transform, cp.Score.ToString(), 0f, TextAlignmentOptions.Center, Color.white);
        }
    }

    private void RefreshScoreboard()
    {
        RebuildScoreboard();
    }

    private void AddScoreCell(Transform parent, string text, float flexible, TextAlignmentOptions align, Color color)
    {
        GameObject go = new GameObject("Cell", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = 30f;
        t.color = color;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Ellipsis;
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.flexibleWidth = flexible;
        if (flexible <= 0f) le.preferredWidth = 90f;
    }
}
