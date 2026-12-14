using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MiniGame1Manager : MonoBehaviour
{
    [Header("Игроки и трасса")]
    [SerializeField] private GnomeRunner gnomePrefab;
    [SerializeField] private Transform runnersContainer;
    [SerializeField] private Transform startPoint;
    [SerializeField] private Transform finishPoint;
    [SerializeField, Min(0.1f)] private float laneSpacing = 0.8f;
    [SerializeField, Min(2)] private int minPlayers = 2;
    [SerializeField] private bool startAutomaticallyWhenReady = true;
    [SerializeField] private Button startButton;
    [SerializeField] private TMP_Text statusText;

    [Header("Подарки и сани")]
    [SerializeField, Min(0)] private int boxesCount = 5;
    [SerializeField] private Sprite boxSprite;
    [SerializeField] private SpriteRenderer sleighRenderer;
    [SerializeField] private Sprite[] sleighSprites = new Sprite[6];

    [Header("Снежная буря")]
    [SerializeField] private Transform blizzard;
    [SerializeField] private Transform blizzardStartPoint;
    [SerializeField, Min(0f)] private float blizzardSpeed = 2.3f;
    [SerializeField, Min(0f)] private float catchDistance = 0.65f;

    [Header("Викторина")]
    [SerializeField] private QuizData quizData;
    [SerializeField, Min(0.5f)] private float quizIntervalSeconds = 5f;
    [SerializeField] private GameObject questionPanel;
    [SerializeField] private TMP_Text questionText;
    [SerializeField] private TMP_Text[] answerOptionTexts = new TMP_Text[4];
    [SerializeField] private TMP_Text questionProgressText;

    [Header("Результат")]
    [SerializeField] private RoundLeaderboardUI roundLeaderboard;
    [SerializeField, Min(0f)] private float speedBonusWindowSeconds = 60f;
    [SerializeField, Min(0)] private int maxSpeedBonus = 100;

    private readonly List<GnomeRunner> runners = new List<GnomeRunner>();
    private readonly Dictionary<string, GnomeRunner> runnersByPlayerId = new Dictionary<string, GnomeRunner>();
    private readonly HashSet<string> waitingForAnswers = new HashSet<string>();
    private readonly HashSet<string> scoredPlayers = new HashSet<string>();
    private readonly List<QuizQuestion> questions = new List<QuizQuestion>();

    private NetworkManager networkManager;
    private QuizQuestion currentQuestion;
    private Coroutine quizRoutine;
    private int questionCursor;
    private int totalDeliveredBoxes;
    private float roundStartTime;
    private bool roundStarted;
    private bool roundFinished;
    private bool questionOpen;

    public int TotalDeliveredBoxes { get { return totalDeliveredBoxes; } }

    private void OnEnable()
    {
        GameManager.EnsureExists().OnPlayersChanged += HandlePlayersChanged;
        networkManager = NetworkManager.EnsureExists();
        networkManager.OnTilt += OnPlayerTilt;
        networkManager.OnAnswer += OnPlayerAnswer;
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
            networkManager.OnTilt -= OnPlayerTilt;
            networkManager.OnAnswer -= OnPlayerAnswer;
            networkManager.OnPlayerJoined -= HandlePlayerJoined;
        }

        if (startButton != null)
            startButton.onClick.RemoveListener(StartRound);
    }

    private void Start()
    {
        if (questionPanel != null)
            questionPanel.SetActive(false);
        if (roundLeaderboard != null)
            roundLeaderboard.Hide();

        totalDeliveredBoxes = 0;
        ApplySleighSprite(0);
        LoadQuestions();
        UpdateWaitingStatus();

        if (startAutomaticallyWhenReady)
            TryStartRound();
    }

    private void Update()
    {
        if (!roundStarted || roundFinished)
            return;

        if (blizzard != null)
            blizzard.position += Vector3.right * blizzardSpeed * Time.deltaTime;

        for (int i = 0; i < runners.Count; i++)
        {
            GnomeRunner runner = runners[i];
            if (runner == null || runner.IsTerminal)
                continue;

            if (blizzard != null && blizzard.position.x >= runner.transform.position.x - catchDistance)
            {
                runner.Freeze();
                ResolveRunner(runner, true);
                continue;
            }

            if (runner.IsRunning && runner.transform.position.x >= finishPoint.position.x)
            {
                runner.MarkFinished();
                ResolveRunner(runner, false);
            }
        }

        if (AllRunnersResolved())
            FinishRound();
    }

    public void StartRound()
    {
        if (roundStarted || roundFinished)
            return;

        GameManager gameManager = GameManager.Instance;
        if (gameManager.Players.Count < minPlayers)
        {
            UpdateWaitingStatus();
            return;
        }

        if (gnomePrefab == null || startPoint == null || finishPoint == null)
        {
            Debug.LogError("MiniGame1Manager: назначьте Gnome Prefab, Start Point и Finish Point.", this);
            return;
        }

        if (blizzard != null && blizzardStartPoint != null)
            blizzard.position = blizzardStartPoint.position;

        if (runnersContainer == null)
            runnersContainer = transform;

        roundStarted = true;
        roundStartTime = Time.time;
        scoredPlayers.Clear();
        runners.Clear();
        runnersByPlayerId.Clear();
        waitingForAnswers.Clear();

        List<PlayerData> participants = new List<PlayerData>(gameManager.Players);
        float center = (participants.Count - 1) * 0.5f;

        for (int i = 0; i < participants.Count; i++)
        {
            PlayerData player = participants[i];
            Vector3 spawnPosition = startPoint.position + Vector3.up * ((i - center) * laneSpacing);
            GnomeRunner runner = Instantiate(gnomePrefab, spawnPosition, Quaternion.identity, runnersContainer);
            runner.Initialize(player, boxSprite, boxesCount, finishPoint.position.x, i * 1.731f);
            runners.Add(runner);
            runnersByPlayerId[player.playerId] = runner;
            gameManager.SetRoundScore(player.playerId, 1, 0);
        }

        if (startButton != null)
            startButton.interactable = false;
        if (statusText != null)
            statusText.text = "Раунд начался! Несите подарки к саням!";

        if (quizRoutine != null)
            StopCoroutine(quizRoutine);
        quizRoutine = StartCoroutine(QuizLoop());
    }

    public void OnPlayerTilt(string playerId, float value)
    {
        GnomeRunner runner;
        if (roundStarted && !roundFinished && runnersByPlayerId.TryGetValue(playerId, out runner))
            runner.SetBalanceInput(value);
    }

    public void OnPlayerAnswer(string playerId, int answerIndex)
    {
        if (!questionOpen || currentQuestion == null || answerIndex < 0 || answerIndex > 3)
            return;

        GnomeRunner runner;
        if (!runnersByPlayerId.TryGetValue(playerId, out runner) || !runner.IsWaitingForAnswer)
            return;

        bool isCorrect = answerIndex == currentQuestion.correctAnswerIndex;
        runner.ResumeAfterAnswer(isCorrect);
        waitingForAnswers.Remove(playerId);
        RefreshQuestionProgress();
    }

    private void HandlePlayerJoined(string playerId, string playerName, string colorHex)
    {
        if (!roundStarted && startAutomaticallyWhenReady)
            TryStartRound();
    }

    private void HandlePlayersChanged()
    {
        if (!roundStarted && startAutomaticallyWhenReady)
            TryStartRound();
    }

    private void TryStartRound()
    {
        if (GameManager.Instance.Players.Count >= minPlayers)
            StartRound();
        else
            UpdateWaitingStatus();
    }

    private void UpdateWaitingStatus()
    {
        int count = GameManager.Instance.Players.Count;
        if (statusText != null && !roundStarted)
            statusText.text = "Ожидаем игроков: " + count + "/" + minPlayers;
        if (startButton != null)
            startButton.interactable = count >= minPlayers && !roundStarted && !roundFinished;
    }

    private void LoadQuestions()
    {
        questions.Clear();
        if (quizData != null && quizData.Questions != null)
        {
            for (int i = 0; i < quizData.Questions.Count; i++)
            {
                QuizQuestion question = quizData.Questions[i];
                if (question != null && question.IsValid)
                    questions.Add(question);
            }
        }

        if (questions.Count == 0)
            questions.AddRange(QuizData.CreateDefaultQuestions());

        ShuffleQuestions();
    }

    private void ShuffleQuestions()
    {
        for (int i = questions.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            QuizQuestion temp = questions[i];
            questions[i] = questions[j];
            questions[j] = temp;
        }
    }

    private IEnumerator QuizLoop()
    {
        while (!roundFinished)
        {
            yield return new WaitForSeconds(quizIntervalSeconds);
            if (roundFinished || AllRunnersResolved())
                yield break;

            List<GnomeRunner> questionRunners = new List<GnomeRunner>();
            for (int i = 0; i < runners.Count; i++)
            {
                if (runners[i] != null && runners[i].IsRunning)
                    questionRunners.Add(runners[i]);
            }

            if (questionRunners.Count == 0)
                continue;

            currentQuestion = questions[questionCursor % questions.Count];
            questionCursor++;
            questionOpen = true;
            waitingForAnswers.Clear();

            for (int i = 0; i < questionRunners.Count; i++)
            {
                questionRunners[i].PauseForQuestion();
                waitingForAnswers.Add(questionRunners[i].PlayerId);
            }

            ShowQuestion(currentQuestion);

            while (!roundFinished && waitingForAnswers.Count > 0)
                yield return null;

            questionOpen = false;
            currentQuestion = null;
            if (questionPanel != null)
                questionPanel.SetActive(false);
        }
    }

    private void ShowQuestion(QuizQuestion question)
    {
        if (questionPanel != null)
            questionPanel.SetActive(true);
        if (questionText != null)
            questionText.text = question.question;

        string[] labels = { "А", "Б", "В", "Г" };
        for (int i = 0; i < 4; i++)
        {
            if (answerOptionTexts != null && i < answerOptionTexts.Length && answerOptionTexts[i] != null)
                answerOptionTexts[i].text = labels[i] + ". " + question.answers[i];
        }

        RefreshQuestionProgress();
    }

    private void RefreshQuestionProgress()
    {
        if (questionProgressText != null)
            questionProgressText.text = "Осталось ответить: " + waitingForAnswers.Count;
    }

    private void ResolveRunner(GnomeRunner runner, bool frozen)
    {
        if (runner == null || string.IsNullOrEmpty(runner.PlayerId) || !scoredPlayers.Add(runner.PlayerId))
            return;

        waitingForAnswers.Remove(runner.PlayerId);
        RefreshQuestionProgress();

        int score = 0;
        if (!frozen)
        {
            int delivered = runner.BoxesCount;
            totalDeliveredBoxes += delivered;
            ApplySleighSprite(Mathf.Clamp(totalDeliveredBoxes, 0, 5));

            int speedBonus = 0;
            if (delivered > 0 && speedBonusWindowSeconds > 0f)
            {
                float remainingFraction = 1f - Mathf.Clamp01((Time.time - roundStartTime) / speedBonusWindowSeconds);
                speedBonus = Mathf.RoundToInt(maxSpeedBonus * remainingFraction);
            }
            score = delivered * 100 + speedBonus;
        }

        GameManager.Instance.SetRoundScore(runner.PlayerId, 1, score);
        if (statusText != null)
        {
            statusText.text = frozen
                ? runner.PlayerName + " замёрз в буре!"
                : runner.PlayerName + " доставил " + runner.BoxesCount + " подарков!";
        }
    }

    private void ApplySleighSprite(int index)
    {
        if (sleighRenderer == null)
            return;
        if (sleighSprites == null || sleighSprites.Length == 0)
        {
            Debug.LogWarning("MiniGame1Manager: массив Sleigh Sprites пуст.", this);
            return;
        }

        int safeIndex = Mathf.Clamp(index, 0, Mathf.Min(5, sleighSprites.Length - 1));
        sleighRenderer.sprite = sleighSprites[safeIndex];
    }

    private bool AllRunnersResolved()
    {
        if (runners.Count == 0)
            return false;

        for (int i = 0; i < runners.Count; i++)
        {
            if (runners[i] != null && !runners[i].IsTerminal)
                return false;
        }
        return true;
    }

    private void FinishRound()
    {
        if (roundFinished)
            return;

        roundFinished = true;
        questionOpen = false;
        waitingForAnswers.Clear();
        if (questionPanel != null)
            questionPanel.SetActive(false);
        if (statusText != null)
            statusText.text = "Раунд завершён! Итоги на экране.";

        if (roundLeaderboard != null)
            roundLeaderboard.Show(1);
        else
            Debug.LogError("MiniGame1Manager: не назначен RoundLeaderboardUI.", this);
    }
}