using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class FinalAwardsUI : MonoBehaviour
{
    [Header("Награждение")]
    [SerializeField] private TMP_Text winnerName;
    [SerializeField] private TMP_Text winnerTitle;
    [SerializeField] private TMP_Text winnerPoints;
    [SerializeField] private TMP_Text winnerColor;
    [SerializeField] private Image colorHat;
    [SerializeField] private Image goldenHat;

    [Header("Общий рейтинг")]
    [SerializeField] private RectTransform header;
    [SerializeField] private ScrollRect rankingScroll;
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Sprite rowSprite;
    [SerializeField] private Sprite hatSprite;
    [SerializeField] private Button lobbyButton;

    private static readonly Color Snow = new Color(0.94f, 0.97f, 1f);
    private static readonly Color Navy = new Color(0.09f, 0.14f, 0.25f);
    private static readonly Color Gold = new Color(1f, 0.78f, 0.36f, 0.96f);

    private readonly List<GameObject> rows = new List<GameObject>();
    private GameManager gameManager;
    private bool returningToLobby;

    private void Awake()
    {
        gameManager = GameManager.EnsureExists();
        var stack = rankingScroll.content.gameObject.AddComponent<VerticalLayoutGroup>();
        stack.spacing = 5f;
        stack.childControlWidth = true;
        stack.childControlHeight = true;
        stack.childForceExpandWidth = true;
        stack.childForceExpandHeight = false;

        var fitter = rankingScroll.content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        BuildRow(header, null, 0);
    }

    private void OnEnable()
    {
        gameManager.OnPlayersChanged += Refresh;
        gameManager.OnScoresChanged += Refresh;
        lobbyButton.onClick.AddListener(GoToLobby);
        Refresh();
        RoundAudio.PlayFanfare();
        rankingScroll.verticalNormalizedPosition = 1f;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(lobbyButton.gameObject);
        if (goldenHat.enabled) StartCoroutine(RevealHat());
    }

    private void OnDisable()
    {
        gameManager.OnPlayersChanged -= Refresh;
        gameManager.OnScoresChanged -= Refresh;
        lobbyButton.onClick.RemoveListener(GoToLobby);
        StopAllCoroutines();
    }

    private void Refresh()
    {
        List<PlayerData> ranking = gameManager.GetOverallRanking();
        PlayerData winner = ranking.Count > 0 ? ranking[0] : null;

        winnerName.text = winner != null ? winner.name : "Нет участников";
        winnerTitle.text = winner != null ? "Главный помощник Санты" : "Рейтинг появится после игры";
        winnerPoints.text = winner != null ? $"Сумма очков: {winner.totalScore}" : "";
        winnerColor.text = winner != null ? $"Цвет игрока: #{ColorUtility.ToHtmlStringRGB(winner.GetColor())}" : "";
        colorHat.enabled = winner != null;
        goldenHat.enabled = winner != null;
        if (winner != null) colorHat.color = winner.GetColor();

        foreach (GameObject row in rows)
        {
            row.SetActive(false);
            Destroy(row);
        }
        rows.Clear();

        for (int i = 0; i < ranking.Count; i++)
            rows.Add(BuildRow(rankingScroll.content, ranking[i], i + 1));
    }

    private IEnumerator RevealHat()
    {
        RectTransform rect = goldenHat.rectTransform;
        float start = Time.unscaledTime;
        const float duration = 0.55f;
        while (Time.unscaledTime - start < duration)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - start) / duration);
            rect.localScale = Vector3.one * Mathf.SmoothStep(0.72f, 1f, t);
            yield return null;
        }
        rect.localScale = Vector3.one;
    }

    private GameObject BuildRow(Transform parent, PlayerData player, int place)
    {
        bool isHeader = player == null;
        var row = new GameObject(isHeader ? "HeaderRow" : $"Rank_{place}", typeof(RectTransform));
        var rect = (RectTransform)row.transform;
        rect.SetParent(parent, false);

        var background = row.AddComponent<Image>();
        background.sprite = rowSprite;
        background.type = Image.Type.Sliced;
        background.pixelsPerUnitMultiplier = 2.5f;
        background.color = isHeader ? Navy : place == 1 ? Gold :
            place % 2 == 0 ? new Color(0.19f, 0.32f, 0.51f, 0.92f) : new Color(0.13f, 0.24f, 0.42f, 0.94f);
        background.raycastTarget = false;

        var layout = row.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(14, 14, 3, 3);
        layout.spacing = 8f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;

        if (isHeader)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        else row.AddComponent<LayoutElement>().preferredHeight = 43f;

        Color textColor = place == 1 ? Navy : Snow;
        AddCell(rect, isHeader ? "№" : place.ToString(), 36f, textColor);
        var cap = new GameObject("PlayerHat", typeof(RectTransform));
        cap.transform.SetParent(rect, false);
        cap.AddComponent<LayoutElement>().preferredWidth = 34f;
        if (!isHeader)
        {
            var icon = cap.AddComponent<Image>();
            icon.sprite = hatSprite;
            icon.color = player.GetColor();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }

        AddCell(rect, isHeader ? "Гном" : player.name, 0f, textColor);
        AddCell(rect, isHeader ? "Игра 1" : player.scoreGame1.ToString(), 62f, textColor);
        AddCell(rect, isHeader ? "Игра 2" : player.scoreGame2.ToString(), 62f, textColor);
        AddCell(rect, isHeader ? "Игра 3" : player.scoreGame3.ToString(), 62f, textColor);
        AddCell(rect, isHeader ? "Всего" : player.totalScore.ToString(), 82f, textColor, true);
        return row;
    }

    private void AddCell(Transform parent, string value, float width, Color color, bool bold = false)
    {
        var cell = new GameObject("Cell", typeof(RectTransform));
        cell.transform.SetParent(parent, false);
        var text = cell.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = value;
        text.richText = false;
        text.fontSize = 21f;
        text.fontSizeMin = 14f;
        text.fontSizeMax = 21f;
        text.enableAutoSizing = true;
        text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        text.color = color;
        text.alignment = width == 0 ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Truncate;
        text.raycastTarget = false;
        var layout = cell.AddComponent<LayoutElement>();
        if (width > 0f) layout.preferredWidth = width;
        else layout.flexibleWidth = 1;
    }

    private void GoToLobby()
    {
        if (returningToLobby) return;
        returningToLobby = true;
        gameManager.LoadLobby();
    }
}
