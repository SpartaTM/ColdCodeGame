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
    public int maxRows = 8;
    public float rowHeight = 86f;
    public float fontSize = 44f;

    [Header("Кнопки")]
    public Button replayButton;           // «Играть снова»
    public Button nextButton;             // «Далее по сюжету»
    public Button lobbyButton;            // «В лобби»

    [Header("Поведение")]
    public bool showOnStart = false;
    public int miniGameIndex = 0;         // 0 = взять GameManager.CurrentMiniGame

    private readonly List<GameObject> spawnedRows = new List<GameObject>();
    private int shownGame;
    private bool isShown;

    private static readonly Color GoldColor = new Color(1f, 0.82f, 0.2f, 0.9f);
    private static readonly Color SilverColor = new Color(0.8f, 0.85f, 0.92f, 0.85f);
    private static readonly Color BronzeColor = new Color(0.85f, 0.55f, 0.3f, 0.85f);
    private static readonly Color RowColor = new Color(1f, 1f, 1f, 0.16f);

    private void Awake()
    {
        GameManager.EnsureExists();
        if (replayButton != null) replayButton.onClick.AddListener(OnReplayClicked);
        if (nextButton != null) nextButton.onClick.AddListener(OnNextClicked);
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
        if (!isShown || leaderBannerBackground == null) return;
        float s = 1f + Mathf.Sin(Time.unscaledTime * pulseSpeed) * pulseAmount;
        leaderBannerBackground.rectTransform.localScale = new Vector3(s, s, 1f);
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
        isShown = true;
        if (panelRoot != null) panelRoot.SetActive(true);
        Refresh();
    }

    public void Hide()
    {
        isShown = false;
        if (panelRoot != null) panelRoot.SetActive(false);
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
            leaderCapIcon.color = leader != null ? leader.GetColor() : Color.white;
        if (leaderBannerBackground != null)
            leaderBannerBackground.color = new Color(1f, 0.78f, 0.15f, 1f);

        // --- Таблица ---
        foreach (GameObject row in spawnedRows) if (row != null) Destroy(row);
        spawnedRows.Clear();
        if (rowsContainer == null) return;

        VerticalLayoutGroup vlg = rowsContainer.GetComponent<VerticalLayoutGroup>();
        if (vlg == null)
        {
            vlg = rowsContainer.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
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
        if (header) bg.color = new Color(0f, 0f, 0f, 0.35f);
        else if (place == 1) bg.color = GoldColor;
        else if (place == 2) bg.color = SilverColor;
        else if (place == 3) bg.color = BronzeColor;
        else bg.color = RowColor;

        HorizontalLayoutGroup h = row.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(24, 24, 6, 6);
        h.spacing = 16f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = true;

        LayoutElement le = row.AddComponent<LayoutElement>();
        le.preferredHeight = header ? rowHeight * 0.7f : rowHeight;

        Color textColor = header ? Color.white : new Color(0.1f, 0.1f, 0.2f, 1f);
        float size = header ? fontSize * 0.7f : fontSize;

        AddCell(row.transform, header ? "Место" : place.ToString(), 140f, 0f, TextAlignmentOptions.Center, size, textColor, true);

        // квадратик цвета колпака
        GameObject sw = new GameObject("Swatch", typeof(RectTransform));
        sw.transform.SetParent(row.transform, false);
        Image swImg = sw.AddComponent<Image>();
        swImg.color = header ? Color.clear : p.GetColor();
        LayoutElement swLe = sw.AddComponent<LayoutElement>();
        swLe.preferredWidth = rowHeight * 0.55f;
        swLe.preferredHeight = rowHeight * 0.55f;

        AddCell(row.transform, header ? "Гном" : p.name, 0f, 1f, TextAlignmentOptions.MidlineLeft, size, textColor, !header);
        AddCell(row.transform, header ? "За раунд" : "+" + p.GetGameScore(shownGame), 240f, 0f, TextAlignmentOptions.Center, size, textColor, !header);
        AddCell(row.transform, header ? "Всего" : p.totalScore.ToString(), 220f, 0f, TextAlignmentOptions.Center, size, textColor, true);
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
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Ellipsis;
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
    private void OnReplayClicked() { GameManager.Instance.ReplayCurrentMiniGame(); }
    private void OnNextClicked() { GameManager.Instance.LoadNextAfterMiniGame(); }
    private void OnLobbyClicked() { GameManager.Instance.LoadLobby(); }
}
