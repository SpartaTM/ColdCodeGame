using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

public class MiniGame1Manager : MonoBehaviour
{
    [Header("Игроки и трасса")]
    [SerializeField] private GnomeRunner gnomePrefab;
    [SerializeField] private Transform runnersContainer;
    [SerializeField] private Transform startPoint;
    [SerializeField] private Transform finishPoint;
    [SerializeField, Min(0.1f)] private float laneSpacing = 0.85f;
    [SerializeField, Min(0.01f)] private float runnerVisualScale = 0.16f;
    [SerializeField, Min(0.1f)] private float stepDistance = 2f;
    [SerializeField, Min(2)] private int minPlayers = 2;
    [SerializeField] private bool startAutomaticallyWhenReady = true;
    [SerializeField] private Button startButton;
    [SerializeField] private TMP_Text statusText;

    [Header("Камера и прокрутка")]
    [SerializeField] private Camera trackCamera;
    [SerializeField] private SpriteRenderer[] backgroundTiles;
    [SerializeField] private SpriteRenderer[] snowTiles;
    [SerializeField, Min(0f)] private float sleighEntranceDistance = 5f;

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
    [SerializeField, Min(0.5f)] private float quizIntervalSeconds = 2f;
    [SerializeField, Min(1f)] private float answerTimeSeconds = 18f;
    [SerializeField] private GameObject questionPanel;
    [SerializeField] private Image answerTimeFill;
    [SerializeField] private TMP_Text questionText;
    [SerializeField] private TMP_Text[] answerOptionTexts = new TMP_Text[4];
    [SerializeField] private TMP_Text questionProgressText;

    [Header("Результат")]
    [SerializeField] private RoundLeaderboardUI roundLeaderboard;
    [SerializeField, Min(0)] private int distancePoints = 500;
    [SerializeField, Min(0)] private int pointsPerSavedBox = 5;

    private readonly List<GnomeRunner> runners = new List<GnomeRunner>();
    private readonly Dictionary<string, GnomeRunner> runnersByPlayerId = new Dictionary<string, GnomeRunner>();
    private readonly HashSet<string> waitingForAnswers = new HashSet<string>();
    private readonly List<QuizQuestion> questions = new List<QuizQuestion>();
    private readonly List<int> answerOrder = new List<int>(4);
    private static readonly HashSet<string> UsedQuestionIds = new HashSet<string>();
    private const string UsedQuestionsPreferenceKey = "MiniGame1.UsedQuizQuestionIds";

    private NetworkManager networkManager;
    private QuizQuestion currentQuestion;
    private Coroutine quizRoutine;
    private int questionCursor;
    private int totalDeliveredBoxes;
    private float trackDirection;
    private float questionDeadline;
    private float cameraStartX;
    private float cameraVelocity;
    private float sleighFinishX;
    private float trackProgress;
    private bool roundStarted;
    private bool roundFinished;
    private bool questionOpen;
    private int displayedCorrectAnswerIndex;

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
        if (trackCamera != null)
            cameraStartX = trackCamera.transform.position.x;
        if (sleighRenderer != null)
            sleighFinishX = sleighRenderer.transform.position.x;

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
            blizzard.position += Vector3.right * (trackDirection * blizzardSpeed * Time.deltaTime);

        for (int i = 0; i < runners.Count; i++)
        {
            GnomeRunner runner = runners[i];
            if (runner == null || runner.IsTerminal)
                continue;

            if (runner.HasReachedFinish)
            {
                runner.MarkFinished();
                ResolveRunner(runner, false);
                continue;
            }

            if (blizzard != null && (runner.transform.position.x - blizzard.position.x) * trackDirection <= catchDistance)
            {
                runner.Freeze();
                ResolveRunner(runner, true);
            }
        }

        if (AllRunnersResolved())
            FinishRound();
    }

    private void LateUpdate()
    {
        if (roundStarted)
        {
            foreach (GnomeRunner runner in runners)
            {
                if (runner == null) continue;
                trackProgress = Mathf.Max(trackProgress, GetTrackProgress(runner));
            }
        }

        if (sleighRenderer != null)
        {
            Transform sleigh = sleighRenderer.transform;
            Vector3 position = sleigh.position;
            float direction = roundStarted ? trackDirection : -1f;
            position.x = sleighFinishX + direction * sleighEntranceDistance * (1f - trackProgress);
            sleigh.position = position;
        }

        if (trackCamera == null) return;
        Transform cameraTransform = trackCamera.transform;
        Vector3 cameraPosition = cameraTransform.position;
        float targetX = cameraStartX;
        if (roundStarted)
            targetX += (finishPoint.position.x - startPoint.position.x) * trackProgress;
        cameraPosition.x = Mathf.SmoothDamp(cameraPosition.x, targetX, ref cameraVelocity, 0.3f);
        cameraTransform.position = cameraPosition;

        ScrollTiles(backgroundTiles, cameraPosition.x, 0.25f);
        ScrollTiles(snowTiles, cameraPosition.x, 1f);
    }

    private void ScrollTiles(SpriteRenderer[] tiles, float cameraX, float parallax)
    {
        if (tiles == null || tiles.Length != 2 || tiles[0] == null || tiles[1] == null ||
            tiles[0].sprite == null)
            return;

        float viewWidth = 2f * trackCamera.orthographicSize * trackCamera.aspect;
        float tileWidth = Mathf.Max(tiles[0].sprite.bounds.size.x, viewWidth);
        float offset = Mathf.Repeat((cameraX - cameraStartX) * parallax + tileWidth * 0.5f, tileWidth);
        float leftEdge = cameraX - offset;
        if (offset < viewWidth * 0.5f)
            leftEdge -= tileWidth;

        for (int i = 0; i < tiles.Length; i++)
        {
            SpriteRenderer tile = tiles[i];
            if (tile.sprite == null) continue;
            Vector3 scale = tile.transform.localScale;
            scale.x = tileWidth / tile.sprite.bounds.size.x;
            tile.transform.localScale = scale;
            Vector3 position = tile.transform.position;
            position.x = leftEdge + tileWidth * (i + 0.5f);
            tile.transform.position = position;
        }
    }

    public void StartRound()
    {
        if (roundStarted || roundFinished || questions.Count == 0)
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
        trackDirection = Mathf.Sign(finishPoint.position.x - startPoint.position.x);

        if (runnersContainer == null)
            runnersContainer = transform;

        roundStarted = true;
        runners.Clear();
        runnersByPlayerId.Clear();
        waitingForAnswers.Clear();

        List<PlayerData> participants = new List<PlayerData>(gameManager.Players);
        float center = (participants.Count - 1) * 0.5f;

        for (int i = 0; i < participants.Count; i++)
        {
            PlayerData player = participants[i];
            Vector3 spawnPosition = new Vector3(
                startPoint.position.x,
                startPoint.position.y + (i - center) * laneSpacing,
                startPoint.position.z);
            GnomeRunner runner = Instantiate(gnomePrefab, spawnPosition, Quaternion.identity, runnersContainer);
            runner.transform.localScale = Vector3.one * runnerVisualScale;
            if (!runner.TryGetComponent(out SortingGroup group))
                group = runner.gameObject.AddComponent<SortingGroup>();
            // Сохраняем внутренний порядок спрайтов, но сортируем гнома целиком по дорожке.
            group.sortingOrder = 1 + (participants.Count - 1 - i) * 20;
            runner.Initialize(player, boxSprite, boxesCount, finishPoint.position.x, i * 1.731f);
            runners.Add(runner);
            runnersByPlayerId[player.playerId] = runner;
            gameManager.SetRoundScore(player.playerId, 1, 0);
        }

        if (startButton != null)
            startButton.gameObject.SetActive(false);
        if (statusText != null)
            statusText.text = "Верный ответ — шаг к саням!";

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
        if (!questionOpen || Time.unscaledTime >= questionDeadline ||
            currentQuestion == null || answerIndex < 0 || answerIndex > 3)
            return;

        GnomeRunner runner;
        if (!runnersByPlayerId.TryGetValue(playerId, out runner) || !runner.IsWaitingForAnswer ||
            !waitingForAnswers.Remove(playerId))
            return;

        bool isCorrect = answerIndex == displayedCorrectAnswerIndex;
        runner.ResumeAfterAnswer(isCorrect, stepDistance);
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

        LoadUsedQuestionHistory();
        bool hasUnusedQuestion = false;
        foreach (QuizQuestion question in questions)
        {
            if (!UsedQuestionIds.Contains(GetQuestionId(question)))
            {
                hasUnusedQuestion = true;
                break;
            }
        }

        if (!hasUnusedQuestion)
            UsedQuestionIds.Clear();

        ShuffleQuestions();
        questionCursor = 0;
        SaveUsedQuestionHistory();
    }

    private void LoadUsedQuestionHistory()
    {
        UsedQuestionIds.Clear();
        string savedHistory = PlayerPrefs.GetString(UsedQuestionsPreferenceKey, string.Empty);
        if (string.IsNullOrEmpty(savedHistory))
            return;

        string[] questionIds = savedHistory.Split('|');
        foreach (string questionId in questionIds)
            if (!string.IsNullOrEmpty(questionId))
                UsedQuestionIds.Add(questionId);
    }

    private void SaveUsedQuestionHistory()
    {
        PlayerPrefs.SetString(UsedQuestionsPreferenceKey, string.Join("|", UsedQuestionIds));
        PlayerPrefs.Save();
    }

    private static string GetQuestionId(QuizQuestion question)
    {
        return string.IsNullOrEmpty(question.id) ? question.question : question.id;
    }

    private QuizQuestion DrawQuestion()
    {
        while (questionCursor < questions.Count)
        {
            QuizQuestion question = questions[questionCursor++];
            string questionId = GetQuestionId(question);
            if (!UsedQuestionIds.Add(questionId))
                continue;

            SaveUsedQuestionHistory();
            return question;
        }

        UsedQuestionIds.Clear();
        questionCursor = 0;
        ShuffleQuestions();
        SaveUsedQuestionHistory();
        return DrawQuestion();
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
        while (!roundFinished && !AllRunnersResolved())
        {
            waitingForAnswers.Clear();
            foreach (GnomeRunner runner in runners)
                if (runner != null && runner.IsWaitingForAnswer && !runner.HasReachedFinish)
                    waitingForAnswers.Add(runner.PlayerId);

            if (waitingForAnswers.Count > 0)
            {
                currentQuestion = DrawQuestion();
                questionDeadline = Time.unscaledTime + answerTimeSeconds;
                questionOpen = true;
                if (answerTimeFill != null)
                    answerTimeFill.fillAmount = 1f;
                ShowQuestion(currentQuestion);

                while (!roundFinished && waitingForAnswers.Count > 0 && Time.unscaledTime < questionDeadline)
                {
                    if (answerTimeFill != null)
                        answerTimeFill.fillAmount = Mathf.Clamp01((questionDeadline - Time.unscaledTime) / answerTimeSeconds);
                    yield return null;
                }

                if (!roundFinished && Time.unscaledTime >= questionDeadline)
                {
                    if (answerTimeFill != null) answerTimeFill.fillAmount = 0f;
                    foreach (string playerId in waitingForAnswers)
                        runnersByPlayerId[playerId].ResumeAfterAnswer(false, stepDistance);
                }

                questionOpen = false;
                currentQuestion = null;
                waitingForAnswers.Clear();
                if (questionPanel != null)
                    questionPanel.SetActive(false);
            }

            yield return new WaitForSeconds(quizIntervalSeconds);
        }
    }

    private void ShowQuestion(QuizQuestion question)
    {
        if (questionPanel != null)
            questionPanel.SetActive(true);
        if (questionText != null)
            questionText.text = question.question;

        answerOrder.Clear();
        answerOrder.Add(0);
        answerOrder.Add(1);
        answerOrder.Add(2);
        answerOrder.Add(3);
        for (int i = answerOrder.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            int temp = answerOrder[i];
            answerOrder[i] = answerOrder[j];
            answerOrder[j] = temp;
        }

        displayedCorrectAnswerIndex = answerOrder.IndexOf(question.correctAnswerIndex);
        string[] labels = { "А", "Б", "В", "Г" };
        for (int i = 0; i < 4; i++)
        {
            if (answerOptionTexts != null && i < answerOptionTexts.Length && answerOptionTexts[i] != null)
                answerOptionTexts[i].text = labels[i] + ". " + question.answers[answerOrder[i]];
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
        waitingForAnswers.Remove(runner.PlayerId);
        RefreshQuestionProgress();

        if (!frozen)
        {
            totalDeliveredBoxes += runner.BoxesCount;
            ApplySleighSprite(Mathf.Clamp(totalDeliveredBoxes, 0, 5));
        }

        if (statusText != null)
        {
            statusText.text = frozen
                ? runner.PlayerName + " замёрз в буре!"
                : runner.PlayerName + " доставил " + runner.BoxesCount + " подарков!";
        }
    }

    private float GetTrackProgress(GnomeRunner runner)
    {
        return Mathf.InverseLerp(startPoint.position.x, finishPoint.position.x, runner.transform.position.x);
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
        if (sleighSprites[safeIndex] != null)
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
        GameManager gameManager = GameManager.Instance;
        foreach (GnomeRunner runner in runners)
        {
            if (runner == null) continue;
            int score = Mathf.RoundToInt(GetTrackProgress(runner) * distancePoints)
                + runner.BoxesCount * pointsPerSavedBox;
            gameManager.SetRoundScore(runner.PlayerId, 1, score);
        }

        if (questionPanel != null)
            questionPanel.SetActive(false);
        if (roundLeaderboard != null)
            roundLeaderboard.Show(1);
        else
        {
            if (statusText != null) statusText.text = "Раунд завершён!";
            Debug.LogError("MiniGame1Manager: не назначен RoundLeaderboardUI.", this);
        }
    }
}
