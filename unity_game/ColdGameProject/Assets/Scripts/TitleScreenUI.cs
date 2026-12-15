using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Экран заставки (TitleScene).</summary>
public class TitleScreenUI : MonoBehaviour
{
    [Header("Тексты")]
    public TMP_Text titleText;
    public TMP_Text subtitleText;

    [Header("Кнопки")]
    public Button startAdventureButton;   // «Начать приключение»
    public Button skipToLobbyButton;      // «Сразу в лобби (пропустить пролог)»

    [Header("Анимация")]
    public bool pulseStartButton = true;
    public float pulseSpeed = 2f;
    public float pulseAmount = 0.05f;

    private Vector3 startButtonBaseScale = Vector3.one;



    private void Awake()
    {
        GameManager.EnsureExists();
        NetworkManager.EnsureExists();

        if (titleText != null) titleText.text = "Праздник к нам… не едет!";
        if (subtitleText != null && string.IsNullOrEmpty(subtitleText.text))
            subtitleText.text = "Новогодняя игра для всей компании";

        if (startAdventureButton != null)
        {
            SetButtonLabel(startAdventureButton, "Начать приключение");
            startAdventureButton.onClick.AddListener(OnStartAdventure);
            startButtonBaseScale = startAdventureButton.transform.localScale;
        }
        if (skipToLobbyButton != null)
        {
            SetButtonLabel(skipToLobbyButton, "Сразу в лобби (пропустить пролог)");
            skipToLobbyButton.onClick.AddListener(OnSkipToLobby);
        }
    }

    private void Start()
    {
        Time.timeScale = 1f;
        NetworkManager.Instance.SendModeToPhones("waiting");
    }

    private void Update()
    {
        if (!pulseStartButton || startAdventureButton == null) return;
        float s = 1f + Mathf.Sin(Time.unscaledTime * pulseSpeed) * pulseAmount;
        startAdventureButton.transform.localScale = startButtonBaseScale * s;
    }

    private void OnStartAdventure()
    {
        GameManager.Instance.ResetAllScores();
        GameManager.Instance.LoadIntroCutscene();
    }

    private void OnSkipToLobby()
    {
        GameManager.Instance.ResetAllScores();
        GameManager.Instance.LoadLobby();
    }

    private static void SetButtonLabel(Button button, string label)
    {
        TMP_Text t = button.GetComponentInChildren<TMP_Text>(true);
        if (t != null) t.text = label;
    }
}
