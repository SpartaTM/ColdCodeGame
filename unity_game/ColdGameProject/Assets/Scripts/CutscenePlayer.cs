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
    }

    [Header("Slides")]
    [SerializeField] private CutsceneSlide[] slides;

    [Header("UI")]
    [SerializeField] private TMP_Text slideText;
    [SerializeField] private CanvasGroup textGroup;
    [SerializeField] private Image illustration;
    [SerializeField] private CanvasGroup illustrationGroup;
    [SerializeField] private Button skipButton;

    [Header("Transitions")]
    [SerializeField] private string nextSceneName;
    [SerializeField, Min(1f)] private float charactersPerSecond = 35f;
    [SerializeField, Min(0f)] private float autoAdvanceDelay = 1.5f;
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

            yield return ShowIllustration(slides[i].illustration, i > 0);

            slideText.text = slides[i].text ?? string.Empty;
            slideText.maxVisibleCharacters = 0;
            slideText.ForceMeshUpdate();

            if (textGroup != null)
            {
                textGroup.alpha = 0f;
                yield return FadeGroup(textGroup, 0f, 1f);
            }

            yield return TypeText();

            if (autoAdvanceDelay > 0f)
                yield return new WaitForSecondsRealtime(autoAdvanceDelay);
        }

        LoadNextScene();
    }

    private IEnumerator ShowIllustration(Sprite sprite, bool fadeOutPrevious)
    {
        if (illustration == null)
            yield break;

        if (fadeOutPrevious && illustrationGroup != null && illustration.enabled)
            yield return FadeGroup(illustrationGroup, illustrationGroup.alpha, 0f);

        illustration.sprite = sprite;
        illustration.enabled = sprite != null;

        if (illustrationGroup != null)
        {
            illustrationGroup.alpha = 0f;

            if (sprite != null)
                yield return FadeGroup(illustrationGroup, 0f, 1f);
        }
    }

    private IEnumerator TypeText()
    {
        int characterCount = slideText.textInfo.characterCount;
        float delay = 1f / Mathf.Max(1f, charactersPerSecond);

        for (int i = 1; i <= characterCount; i++)
        {
            if (isLoadingScene)
                yield break;

            slideText.maxVisibleCharacters = i;
            yield return new WaitForSecondsRealtime(delay);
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