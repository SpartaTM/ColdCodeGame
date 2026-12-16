using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class CutscenePlayer : MonoBehaviour
{
    [System.Serializable]
    public class CutsceneSlide
    {
        [TextArea(3, 8)]
        public string text;

        public Sprite illustration;
        public Sprite leftActor;
        public Sprite rightActor;
    }

    [Header("Slides")]
    [SerializeField] private CutsceneSlide[] slides;

    [Header("UI")]
    [SerializeField] private TMP_Text slideText;
    [SerializeField] private CanvasGroup textGroup;
    [SerializeField] private Image illustration;
    [SerializeField] private CanvasGroup illustrationGroup;
    [SerializeField] private AspectRatioFitter illustrationAspect;
    [SerializeField] private Image leftActor;
    [SerializeField] private Image rightActor;
    [SerializeField] private Button skipButton;
    [Header("Final ornaments")]
    [SerializeField] private RectTransform finalOrnamentsRoot;
    [SerializeField] private Sprite ornamentBaseSprite;
    [SerializeField] private Sprite ornamentHatSprite;

    [Header("Transitions")]
    [SerializeField] private string nextSceneName;
    [SerializeField] private GameObject storyRoot;
    [SerializeField] private GameObject completionPanel;
    [SerializeField, Min(1f)] private float charactersPerSecond = 48f;
    [SerializeField, Min(0f)] private float autoAdvanceDelay = 2.4f;
    [SerializeField, Min(0f)] private float fadeDuration = 0.35f;

    private bool isLoadingScene;

    private void OnEnable()
    {
        if (skipButton != null)
            skipButton.onClick.AddListener(SkipCutscene);
    }

    private void OnDisable()
    {
        if (skipButton != null)
            skipButton.onClick.RemoveListener(SkipCutscene);

        StopAllCoroutines();
    }

    private void Start()
    {
        if (NetworkManager.HasInstance)
            NetworkManager.Instance.SendModeToPhones("waiting");

        if (slides == null || slides.Length == 0)
        {
            Debug.LogError("CutscenePlayer: the slide list is empty.", this);
            return;
        }

        if (slideText == null)
        {
            Debug.LogError("CutscenePlayer: TMP text reference is missing.", this);
            return;
        }

        StartCoroutine(PlayCutscene());
    }

    private IEnumerator PlayCutscene()
    {
        for (int i = 0; i < slides.Length; i++)
        {
            if (isLoadingScene)
                yield break;

            if (textGroup != null)
                textGroup.alpha = 0f;
            yield return ShowIllustration(slides[i], i > 0);

            bool isFinalSlide = i == slides.Length - 1;
            slideText.text = isFinalSlide ? BuildFinalSlideText(slides[i].text) : (slides[i].text ?? string.Empty);
            slideText.maxVisibleCharacters = 0;
            slideText.ForceMeshUpdate();

            if (textGroup != null)
            {
                yield return FadeGroup(textGroup, 0f, 1f);
            }

            yield return TypeText();

            if (autoAdvanceDelay > 0f)
                yield return new WaitForSecondsRealtime(autoAdvanceDelay);
        }

        LoadNextScene();
    }

    private string BuildFinalSlideText(string defaultText)
    {
        if (finalOrnamentsRoot == null || !GameManager.HasInstance)
            return defaultText ?? string.Empty;

        var players = GameManager.Instance.FrozenOrnaments;
        finalOrnamentsRoot.gameObject.SetActive(players.Count > 0);
        if (players.Count == 0)
            return "Все гномы успешно выбрались через окно! Санта никого не заберёт.";

        BuildOrnamentIcons(players);
        var names = new System.Text.StringBuilder();
        for (int i = 0; i < players.Count; i++)
        {
            if (i > 0) names.Append(", ");
            names.Append(string.IsNullOrWhiteSpace(players[i].name) ? "Гном" : players[i].name);
        }
        string noun = players.Count == 1 ? "гном" : "гнома";
        return $"Игрушками стали: {players.Count} {noun}\n{names}\nСанта заберёт их после Рождества.";
    }

    private void BuildOrnamentIcons(System.Collections.Generic.IReadOnlyList<PlayerData> players)
    {
        for (int i = finalOrnamentsRoot.childCount - 1; i >= 0; i--)
            Destroy(finalOrnamentsRoot.GetChild(i).gameObject);

        var iconSize = new Vector2(256f, 288f);
        const float gap = 24f;
        float rowWidth = players.Count * iconSize.x + (players.Count - 1) * gap;
        Rect available = finalOrnamentsRoot.rect;
        float scale = Mathf.Min(1f, available.width / rowWidth, available.height / iconSize.y);
        float spacing = (iconSize.x + gap) * scale;
        float start = -(players.Count - 1) * spacing * 0.5f;
        for (int i = 0; i < players.Count; i++)
        {
            var icon = new GameObject("FrozenOrnament_" + (i + 1), typeof(RectTransform));
            icon.transform.SetParent(finalOrnamentsRoot, false);
            var baseImage = icon.AddComponent<Image>();
            baseImage.sprite = ornamentBaseSprite;
            baseImage.preserveAspect = true;
            var rect = (RectTransform)icon.transform;
            rect.anchoredPosition = new Vector2(start + i * spacing, 0f);
            rect.sizeDelta = iconSize * scale;

            var hatObject = new GameObject("OrnamentHat", typeof(RectTransform));
            hatObject.transform.SetParent(icon.transform, false);
            var hat = hatObject.AddComponent<Image>();
            hat.sprite = ornamentHatSprite;
            hat.preserveAspect = true;
            hat.color = players[i].GetColor();
            var hatRect = (RectTransform)hatObject.transform;
            hatRect.anchorMin = Vector2.zero;
            hatRect.anchorMax = Vector2.one;
            hatRect.offsetMin = Vector2.zero;
            hatRect.offsetMax = Vector2.zero;
        }
    }

    private IEnumerator ShowIllustration(CutsceneSlide slide, bool fadeOutPrevious)
    {
        if (illustration == null)
            yield break;

        if (fadeOutPrevious && illustrationGroup != null && illustration.enabled)
            yield return FadeGroup(illustrationGroup, illustrationGroup.alpha, 0f);

        illustration.sprite = slide.illustration;
        illustration.enabled = slide.illustration != null;
        if (illustration.enabled && illustrationAspect != null)
        {
            Rect rect = slide.illustration.rect;
            illustrationAspect.aspectRatio = rect.width / rect.height;
        }

        SetActor(leftActor, slide.leftActor, slide.rightActor != null ? 0.30f : 0.5f);
        SetActor(rightActor, slide.rightActor, slide.leftActor != null ? 0.70f : 0.5f);

        if (illustrationGroup != null)
        {
            illustrationGroup.alpha = 0f;

            yield return FadeGroup(illustrationGroup, 0f, 1f);
        }
    }

    private static void SetActor(Image image, Sprite sprite, float anchorX)
    {
        if (image == null) return;
        image.sprite = sprite;
        image.enabled = sprite != null;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = new Vector2(anchorX, rect.anchorMin.y);
        rect.anchorMax = new Vector2(anchorX, rect.anchorMax.y);
        rect.anchoredPosition = Vector2.zero;
    }

    private IEnumerator TypeText()
    {
        int characterCount = slideText.textInfo.characterCount;
        float visible = 0f;
        while (visible < characterCount)
        {
            if (isLoadingScene)
                yield break;

            visible += Mathf.Max(1f, charactersPerSecond) * Time.unscaledDeltaTime;
            slideText.maxVisibleCharacters = Mathf.Min(characterCount, Mathf.FloorToInt(visible));
            yield return null;
        }

        slideText.maxVisibleCharacters = characterCount;
    }

    private IEnumerator FadeGroup(CanvasGroup group, float from, float to)
    {
        if (group == null)
            yield break;

        if (fadeDuration <= 0f)
        {
            group.alpha = to;
            yield break;
        }

        float elapsed = 0f;
        group.alpha = from;

        while (elapsed < fadeDuration)
        {
            if (isLoadingScene)
                yield break;

            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(from, to, elapsed / fadeDuration);
            yield return null;
        }

        group.alpha = to;
    }

    public void SkipCutscene()
    {
        LoadNextScene();
    }

    private void LoadNextScene()
    {
        if (isLoadingScene)
            return;

        if (completionPanel != null)
        {
            isLoadingScene = true;
            StopAllCoroutines();
            if (storyRoot != null) storyRoot.SetActive(false);
            completionPanel.SetActive(true);
            return;
        }

        if (string.IsNullOrWhiteSpace(nextSceneName))
        {
            Debug.LogError("CutscenePlayer: next scene name is not set.", this);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(nextSceneName))
        {
            Debug.LogError(
                "CutscenePlayer: scene '" + nextSceneName + "' cannot be loaded. " +
                "Check its name and add it to Build Settings.", this);
            return;
        }

        isLoadingScene = true;

        if (skipButton != null)
            skipButton.interactable = false;

        StopAllCoroutines();
        SceneManager.LoadScene(nextSceneName);
    }
}
