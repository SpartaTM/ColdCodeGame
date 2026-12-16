using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Универсальная панель результатов после мини-игры.
/// Вызов из мини-игры: roundLeaderboard.Show(1);  // 1, 2 или 3
/// Строки таблицы создаются кодом — отдельный префаб строки не нужен.
/// </summary>
public class RoundLeaderboardUI : MonoBehaviour
{
    [Header("Корневая панель (включается/выключается)")]
    public GameObject panelRoot;
    public GameObject statusPanel;

    [Header("Заголовок")]
    public TMP_Text titleText;

    [Header("Плашка лидера")]
    public Image leaderBannerBackground;
    public TMP_Text leaderText;
    public Image leaderCapIcon;           // иконка колпака — красится в цвет лидера
    public float pulseSpeed = 2.2f;
    public float pulseAmount = 0.04f;

    [Header("Таблица")]
    public RectTransform rowsContainer;   // сюда добавляются строки
    public TMP_FontAsset font;            // шрифт с кириллицей (необязательно)
    public Sprite snowPanelSprite;
    public Sprite hatSprite;
    public int maxRows = 8;
    public float rowHeight = 86f;
    public float fontSize = 44f;

    [Header("Кнопки")]
    public Button replayButton;           // «Играть снова»
    public Button nextButton;             // «Продолжить игру»
    public Button lobbyButton;            // «В меню»

    [Header("Поведение")]
    public bool showOnStart = false;
    public int miniGameIndex = 0;         // 0 = взять GameManager.CurrentMiniGame

    private readonly List<GameObject> spawnedRows = new List<GameObject>();
    private int shownGame;
    private bool isShown;
    private bool restoreStatusPanel;
    private bool transitioning;
    private float continueDeadline;
    private int displayedSeconds;
    private TMP_Text continueLabel;

    private const float AutoContinueSeconds = 25f;
    private const float HatSize = 55f;
    private const float RowVerticalPadding = 1f;
    private static readonly Color GoldColor = new Color(1f, 0.77f, 0.31f, 0.92f);
    private static readonly Color HeaderColor = new Color(0.10f, 0.20f, 0.37f, 0.94f);
    private static readonly Color RowColor = new Color(0.16f, 0.29f, 0.48f, 0.88f);
    private static readonly Color AlternateRowColor = new Color(0.21f, 0.36f, 0.56f, 0.88f);
    private static readonly Color SnowText = new Color(0.96f, 0.98f, 1f);

    private void Awake()
    {
        GameManager.EnsureExists();
        if (snowPanelSprite != null && panelRoot != null && panelRoot.TryGetComponent(out Image panel))
        {
            ApplySnowSprite(panel);
            panel.color = new Color(0.12f, 0.24f, 0.43f, 0.96f);
        }
        if (replayButton != null) replayButton.onClick.AddListener(OnReplayClicked);
        if (nextButton != null)
        {
            nextButton.onClick.AddListener(OnNextClicked);
            continueLabel = nextButton.GetComponentInChildren<TMP_Text>(true);
        }
        if (lobbyButton != null) lobbyButton.onClick.AddListener(OnLobbyClicked);
    }

    private void OnEnable()
    {
        GameManager.Instance.OnScoresChanged += OnScoresChanged;
    }

    private void OnDisable()
    {
        if (GameManager.HasInstance) GameManager.Instance.OnScoresChanged -= OnScoresChanged;
    }

    private void Start()
    {
        if (showOnStart) Show(miniGameIndex);
        else if (panelRoot != null && panelRoot != gameObject) panelRoot.SetActive(false);
    }

    private void Update()
    {
        if (!isShown || transitioning) return;
        if (leaderBannerBackground != null)
        {
            float s = 1f + Mathf.Sin(Time.unscaledTime * pulseSpeed) * pulseAmount;
            leaderBannerBackground.rectTransform.localScale = new Vector3(s, s, 1f);
        }

        UpdateContinueLabel();
        if (Time.unscaledTime >= continueDeadline) OnNextClicked();
    }

    private void OnScoresChanged()
    {
        if (isShown) Refresh();
    }

    /// <summary>Показать итоги мини-игры game (1..3). 0 — текущая мини-игра.</summary>
    public void Show(int game)
    {
        GameManager gm = GameManager.Instance;
        shownGame = game >= 1 && game <= 3 ? game : (gm.CurrentMiniGame >= 1 ? gm.CurrentMiniGame : 1);
        if (transitioning) return;
        if (!isShown)
        {
            RoundAudio.PlayFanfare();
            continueDeadline = Time.unscaledTime + AutoContinueSeconds;
            displayedSeconds = -1;
            if (statusPanel != null)
            {
                restoreStatusPanel = statusPanel.activeSelf;
                statusPanel.SetActive(false);
            }
        }
        isShown = true;
        if (panelRoot != null) panelRoot.SetActive(true);
        UpdateContinueLabel();
        Refresh();
    }

    public void Hide()
    {
        isShown = false;
        if (panelRoot != null) panelRoot.SetActive(false);
        if (restoreStatusPanel && statusPanel != null) statusPanel.SetActive(true);
        restoreStatusPanel = false;
        if (continueLabel != null) continueLabel.text = "Продолжить игру";
    }

    private void UpdateContinueLabel()
    {
        int seconds = Mathf.Max(0, Mathf.CeilToInt(continueDeadline - Time.unscaledTime));
        if (continueLabel == null || displayedSeconds == seconds) return;
        displayedSeconds = seconds;
        continueLabel.text = $"Продолжить игру ({seconds})";
    }

    private void Refresh()
    {
        GameManager gm = GameManager.Instance;

        if (titleText != null) titleText.text = "Итоги игры " + shownGame;

        // --- Плашка лидера ---
        PlayerData leader = gm.GetCurrentLeader();
        if (leaderText != null)
        {
            leaderText.text = leader != null
                ? "👑 Лидер на данный момент: " + leader.name + " (" + leader.totalScore + " " + Points(leader.totalScore) + ")"
                : "👑 Лидер на данный момент: пока не определён";
        }
        if (leaderCapIcon != null)
        {
            leaderCapIcon.sprite = hatSprite;
            leaderCapIcon.preserveAspect = true;
            leaderCapIcon.enabled = leader != null && hatSprite != null;
            if (leader != null) leaderCapIcon.color = leader.GetColor();
        }
        if (leaderBannerBackground != null)
            leaderBannerBackground.color = new Color(1f, 0.78f, 0.15f, 1f);

        // --- Таблица ---
        foreach (GameObject row in spawnedRows)
        {
            if (row == null) continue;
            row.SetActive(false);
            Destroy(row);
        }
        spawnedRows.Clear();
        if (rowsContainer == null) return;

        VerticalLayoutGroup vlg = rowsContainer.GetComponent<VerticalLayoutGroup>();
        if (vlg == null)
        {
            vlg = rowsContainer.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.UpperCenter;
        }
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        BuildRow(null, 0, true);

        List<PlayerData> ranking = gm.GetRoundRanking(shownGame);
        int count = Mathf.Min(maxRows, ranking.Count);
        for (int i = 0; i < count; i++) BuildRow(ranking[i], i + 1, false);
    }

    private void BuildRow(PlayerData p, int place, bool header)
    {
        GameObject row = new GameObject(header ? "HeaderRow" : "Row" + place, typeof(RectTransform));
        row.transform.SetParent(rowsContainer, false);
        spawnedRows.Add(row);

        Image bg = row.AddComponent<Image>();
        ApplySnowSprite(bg);
        bg.raycastTarget = false;
        if (header) bg.color = HeaderColor;
        else if (place == 1) bg.color = GoldColor;
        else bg.color = place % 2 == 0 ? AlternateRowColor : RowColor;

        HorizontalLayoutGroup h = row.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(24, 24, (int)RowVerticalPadding, (int)RowVerticalPadding);
        h.spacing = 16f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = true;

        LayoutElement le = row.AddComponent<LayoutElement>();
        le.preferredHeight = header ? rowHeight * 0.7f : Mathf.Max(rowHeight, HatSize + 2f * RowVerticalPadding);

        Color textColor = place == 1 ? new Color(0.10f, 0.12f, 0.21f) : SnowText;
        float size = header ? fontSize * 0.8f : fontSize;

        AddCell(row.transform, header ? "Место" : place.ToString(), 112f, 0f, TextAlignmentOptions.Center, size, textColor, true);

        GameObject cap = new GameObject("GnomeHat", typeof(RectTransform));
        cap.transform.SetParent(row.transform, false);
        LayoutElement capLayout = cap.AddComponent<LayoutElement>();
        capLayout.preferredWidth = HatSize;
        capLayout.preferredHeight = header ? 0f : HatSize;
        if (!header && hatSprite != null)
        {
            Image icon = cap.AddComponent<Image>();
            icon.sprite = hatSprite;
            icon.color = p.GetColor();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }

        AddCell(row.transform, header ? "Гном" : p.name, 0f, 1f, TextAlignmentOptions.MidlineLeft, size, textColor, !header);
        AddCell(row.transform, header ? "За раунд" : "+" + p.GetGameScore(shownGame), 175f, 0f, TextAlignmentOptions.Center, size, textColor, !header);
        AddCell(row.transform, header ? "Всего" : p.totalScore.ToString(), 145f, 0f, TextAlignmentOptions.Center, size, textColor, true);
    }

    private void ApplySnowSprite(Image image)
    {
        if (snowPanelSprite == null) return;
        image.sprite = snowPanelSprite;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 2f;
    }

    private void AddCell(Transform parent, string text, float width, float flexible, TextAlignmentOptions align, float size, Color color, bool bold)
    {
        GameObject go = new GameObject("Cell", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.raycastTarget = false;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Truncate;
        if (bold) t.fontStyle = FontStyles.Bold;
        LayoutElement le = go.AddComponent<LayoutElement>();
        if (width > 0f) le.preferredWidth = width;
        le.flexibleWidth = flexible;
    }

    private static string Points(int n)
    {
        int a = Mathf.Abs(n) % 100;
        int b = a % 10;
        if (a > 10 && a < 20) return "очков";
        if (b == 1) return "очко";
        if (b >= 2 && b <= 4) return "очка";
        return "очков";
    }

    // --- Кнопки ---
    private void OnReplayClicked() => Navigate(GameManager.Instance.ReplayCurrentMiniGame);
    private void OnNextClicked() => Navigate(GameManager.Instance.LoadNextAfterMiniGame);
    private void OnLobbyClicked() => Navigate(GameManager.Instance.LoadLobby);

    private void Navigate(System.Action action)
    {
        if (!isShown || transitioning) return;
        transitioning = true;
        action();
    }
}
