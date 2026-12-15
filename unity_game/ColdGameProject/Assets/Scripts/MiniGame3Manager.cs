using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Мини-игра 3 «Полёт домой» (MiniGame3Scene).
/// Гномы летят на воздушных шарах вдогонку за санями Санты сквозь метель.
/// У каждого игрока своя полоса: шар двигается вверх/вниз (кнопки «fly» на телефоне
/// или перетаскивание мышью/пальцем на доске), нужно собирать подарки и облетать тучи.
/// Рейтинг: очки за собранные подарки (туча отнимает очки и оглушает).
/// </summary>
public class MiniGame3Manager : MonoBehaviour
{
    [Header("Игроки")]
    public int minPlayers = 2;
    public float roundSeconds = 60f;
    public TMP_FontAsset font;

    [Header("Спрайты")]
    public Sprite balloonSprite;
    public Sprite cloudSprite;
    public Sprite[] giftSprites;

    [Header("Поле")]
    public RectTransform fieldArea;      // область полёта (все полосы)
    public float balloonXFraction = 0.18f;
    public float balloonMoveSpeed = 420f; // px/сек при значении «fly» = 1
    public float itemSpeed = 360f;        // скорость предметов
    public float maxItemSpeed = 560f;
    public float spawnIntervalStart = 1.0f;
    public float spawnIntervalEnd = 0.55f;
    public float giftChance = 0.65f;
    public int giftPoints = 10;
    public int cloudPenalty = 5;
    public float stunSeconds = 1.1f;

    [Header("HUD")]
    public TMP_Text timerText;
    public TMP_Text statusText;
    public TMP_Text hintText;
    public GameObject rulesPanel;
    public Button startButton;
    public RoundLeaderboardUI roundLeaderboard;

    private class FlyPlayer
    {
        public PlayerData data;
        public RectTransform lane;
        public RectTransform balloon;
        public Image balloonImage;
        public TMP_Text scoreLabel;
        public float value;            // -1..1 с телефона
        public float y;                // позиция внутри полосы
        public float pointerTargetY;   // цель при перетаскивании
        public bool hasPointerTarget;
        public float stunUntil;
        public int score;
        public int gifts;
    }

    private class FlyingItem
    {
        public RectTransform rect;
        public bool isGift;
        public float y;
    }

    private readonly List<FlyPlayer> flyers = new List<FlyPlayer>();
    private readonly Dictionary<string, FlyPlayer> flyersById = new Dictionary<string, FlyPlayer>();
    private readonly Dictionary<string, List<FlyingItem>> itemsByLane = new Dictionary<string, List<FlyingItem>>();

    private NetworkManager networkManager;
    private Coroutine spawnRoutine;
    private bool roundStarted;
    private bool roundFinished;
    private float roundEndTime;
    private float currentItemSpeed;

    private void OnEnable()
    {
        GameManager.EnsureExists().OnPlayersChanged += HandlePlayersChanged;
        networkManager = NetworkManager.EnsureExists();
        networkManager.OnFly += OnPhoneFly;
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
            networkManager.OnFly -= OnPhoneFly;
            networkManager.OnPlayerJoined -= HandlePlayerJoined;
        }

        if (startButton != null)
            startButton.onClick.RemoveListener(StartRound);
    }

    private void Start()
    {
        if (roundLeaderboard != null) roundLeaderboard.Hide();
        if (rulesPanel != null) rulesPanel.SetActive(true);

        NetworkManager.Instance.SendModeToPhones("game3");
        UpdateWaitingStatus();
        TryStartRound();
    }

    private void Update()
    {
        if (!roundStarted || roundFinished)
            return;

        float dt = Time.deltaTime;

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

        // Скорость предметов плавно растёт к концу раунда
        float progress = 1f - Mathf.Clamp01((roundEndTime - Time.time) / roundSeconds);
        currentItemSpeed = Mathf.Lerp(itemSpeed, maxItemSpeed, progress);

        UpdateKeyboardInput();
        UpdatePointerInput();

        foreach (FlyPlayer fp in flyers)
        {
            bool stunned = Time.time < fp.stunUntil;
            if (!stunned)
            {
                if (fp.hasPointerTarget)
                    fp.y = Mathf.MoveTowards(fp.y, fp.pointerTargetY, balloonMoveSpeed * 1.6f * dt);
                else if (Mathf.Abs(fp.value) > 0.05f)
                    fp.y += fp.value * balloonMoveSpeed * dt;
            }

            float laneHeight = fp.lane.rect.height;
            float halfRange = Mathf.Max(30f, laneHeight * 0.5f - 60f);
            fp.y = Mathf.Clamp(fp.y, -halfRange, halfRange);
            if (fp.balloon != null)
            {
                fp.balloon.anchoredPosition = new Vector2(fp.balloon.anchoredPosition.x, fp.y);
                if (fp.balloonImage != null)
                    fp.balloonImage.color = stunned
                        ? new Color(1f, 0.5f, 0.5f, Mathf.PingPong(Time.time * 8f, 1f) * 0.6f + 0.4f)
                        : Color.white;
            }

            MoveLaneItems(fp, dt);
        }
    }

    // ------------------------------------------------------------------
    // Раунд
    // ------------------------------------------------------------------

    private void HandlePlayersChanged()
    {
        if (!roundStarted) TryStartRound();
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
        if (fieldArea == null)
        {
            Debug.LogError("MiniGame3Manager: не назначена Field Area.", this);
            return;
        }

        roundStarted = true;
        roundEndTime = Time.time + roundSeconds;
        flyers.Clear();
        flyersById.Clear();
        itemsByLane.Clear();

        if (rulesPanel != null) rulesPanel.SetActive(false);
        if (startButton != null) startButton.interactable = false;
        if (statusText != null) statusText.text = "Собирайте подарки и облетайте тучи!";
        if (hintText != null) hintText.text = "Телефон: кнопки/наклон вверх-вниз. Доска: тяните шар или W/S, ↑/↓";

        List<PlayerData> participants = new List<PlayerData>(gameManager.Players);
        for (int i = 0; i < participants.Count; i++)
        {
            PlayerData player = participants[i];
            gameManager.SetRoundScore(player.playerId, 3, 0);
            FlyPlayer fp = BuildFlyPlayer(player, i, participants.Count);
            flyers.Add(fp);
            flyersById[player.playerId] = fp;
            itemsByLane[player.playerId] = new List<FlyingItem>();
        }

        if (spawnRoutine != null) StopCoroutine(spawnRoutine);
        spawnRoutine = StartCoroutine(SpawnLoop());
    }

    private FlyPlayer BuildFlyPlayer(PlayerData player, int index, int total)
    {
        FlyPlayer fp = new FlyPlayer();
        fp.data = player;

        float laneHeight = fieldArea.rect.height / total;

        GameObject laneObject = new GameObject("Lane_" + player.name, typeof(RectTransform));
        laneObject.transform.SetParent(fieldArea, false);
        fp.lane = laneObject.GetComponent<RectTransform>();
        fp.lane.anchorMin = new Vector2(0f, 1f);
        fp.lane.anchorMax = new Vector2(1f, 1f);
        fp.lane.pivot = new Vector2(0.5f, 1f);
        fp.lane.sizeDelta = new Vector2(0f, laneHeight);
        fp.lane.anchoredPosition = new Vector2(0f, -index * laneHeight);

        Image laneBg = laneObject.AddComponent<Image>();
        laneBg.color = index % 2 == 0 ? new Color(1f, 1f, 1f, 0.06f) : new Color(1f, 1f, 1f, 0.02f);
        laneBg.raycastTarget = false;

        GameObject balloonObject = new GameObject("Balloon", typeof(RectTransform));
        balloonObject.transform.SetParent(laneObject.transform, false);
        fp.balloon = balloonObject.GetComponent<RectTransform>();
        fp.balloon.anchorMin = new Vector2(balloonXFraction, 0.5f);
        fp.balloon.anchorMax = new Vector2(balloonXFraction, 0.5f);
        fp.balloon.sizeDelta = new Vector2(120f, 120f);
        fp.balloonImage = balloonObject.AddComponent<Image>();
        fp.balloonImage.sprite = balloonSprite;
        fp.balloonImage.preserveAspect = true;
        fp.balloonImage.raycastTarget = false;
        fp.y = 0f; // координата от центра полосы
        fp.balloon.anchoredPosition = new Vector2(0f, fp.y);

        GameObject nameObject = new GameObject("Name", typeof(RectTransform));
        nameObject.transform.SetParent(laneObject.transform, false);
        TextMeshProUGUI nameText = nameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) nameText.font = font;
        nameText.text = player.name;
        nameText.fontSize = 28f;
        nameText.fontStyle = FontStyles.Bold;
        nameText.color = player.GetColor();
        nameText.alignment = TextAlignmentOptions.MidlineLeft;
        RectTransform nameRect = nameObject.GetComponent<RectTransform>();
        nameRect.anchorMin = new Vector2(0f, 0.5f);
        nameRect.anchorMax = new Vector2(0f, 0.5f);
        nameRect.pivot = new Vector2(0f, 0.5f);
        nameRect.sizeDelta = new Vector2(240f, 40f);
        nameRect.anchoredPosition = new Vector2(16f, 0f);

        GameObject scoreObject = new GameObject("Score", typeof(RectTransform));
        scoreObject.transform.SetParent(laneObject.transform, false);
        fp.scoreLabel = scoreObject.AddComponent<TextMeshProUGUI>();
        if (font != null) fp.scoreLabel.font = font;
        fp.scoreLabel.text = "0";
        fp.scoreLabel.fontSize = 32f;
        fp.scoreLabel.fontStyle = FontStyles.Bold;
        fp.scoreLabel.color = Color.white;
        fp.scoreLabel.alignment = TextAlignmentOptions.MidlineRight;
        RectTransform scoreRect = scoreObject.GetComponent<RectTransform>();
        scoreRect.anchorMin = new Vector2(1f, 0.5f);
        scoreRect.anchorMax = new Vector2(1f, 0.5f);
        scoreRect.pivot = new Vector2(1f, 0.5f);
        scoreRect.sizeDelta = new Vector2(160f, 40f);
        scoreRect.anchoredPosition = new Vector2(-16f, 0f);

        return fp;
    }

    // ------------------------------------------------------------------
    // Ввод
    // ------------------------------------------------------------------

    private void OnPhoneFly(string playerId, float value)
    {
        FlyPlayer fp;
        if (flyersById.TryGetValue(playerId, out fp))
        {
            fp.value = Mathf.Clamp(value, -1f, 1f);
            fp.hasPointerTarget = false;
        }
    }

    private void UpdateKeyboardInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || flyers.Count == 0) return;

        float p0 = 0f, p1 = 0f;
        if (keyboard[Key.W].isPressed) p0 += 1f;
        if (keyboard[Key.S].isPressed) p0 -= 1f;
        if (keyboard[Key.UpArrow].isPressed) p1 += 1f;
        if (keyboard[Key.DownArrow].isPressed) p1 -= 1f;

        ApplyLocalValue(0, p0);
        ApplyLocalValue(1, p1);
    }

    private void ApplyLocalValue(int index, float value)
    {
        if (Mathf.Abs(value) < 0.01f || index >= flyers.Count) return;
        flyers[index].value = value;
        flyers[index].hasPointerTarget = false;
    }

    private void UpdatePointerInput()
    {
        Pointer pointer = Pointer.current;
        if (pointer == null || !pointer.press.isPressed) return;

        Vector2 screen = pointer.position.ReadValue();
        foreach (FlyPlayer fp in flyers)
        {
            Vector3 world = fp.lane.TransformPoint(fp.lane.rect.center);
            bool inside = RectTransformUtility.RectangleContainsScreenPoint(fp.lane, screen, null);
            if (!inside) continue;

            Vector2 local;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(fp.lane, screen, null, out local))
            {
                fp.pointerTargetY = local.y;
                fp.hasPointerTarget = true;
            }
            break;
        }
    }

    // ------------------------------------------------------------------
    // Предметы: подарки и тучи
    // ------------------------------------------------------------------

    private IEnumerator SpawnLoop()
    {
        yield return new WaitForSeconds(0.8f);
        while (!roundFinished)
        {
            float progress = 1f - Mathf.Clamp01((roundEndTime - Time.time) / roundSeconds);
            float interval = Mathf.Lerp(spawnIntervalStart, spawnIntervalEnd, progress);
            yield return new WaitForSeconds(interval);
            if (roundFinished) yield break;

            foreach (FlyPlayer fp in flyers)
            {
                if (itemsByLane[fp.data.playerId].Count >= 6) continue;
                SpawnItem(fp);
            }
        }
    }

    private void SpawnItem(FlyPlayer fp)
    {
        bool isGift = Random.value < giftChance;
        float halfRange = Mathf.Max(40f, fp.lane.rect.height * 0.5f - 40f);
        float y = Random.Range(-halfRange, halfRange);
        SpawnItemAt(fp, isGift, y);
    }

    /// <summary>Тестовый хук: создать предмет на заданной высоте полосы (от центра).</summary>
    public void SpawnItemForTest(string playerId, bool isGift, float y)
    {
        FlyPlayer fp;
        if (!flyersById.TryGetValue(playerId, out fp)) return;

        SpawnItemAt(fp, isGift, y);

        // Ставим предмет прямо перед шаром, чтобы он столкнулся в ближайшие кадры
        List<FlyingItem> items = itemsByLane[playerId];
        FlyingItem item = items[items.Count - 1];
        float balloonX = fp.lane.rect.width * balloonXFraction;
        item.rect.anchoredPosition = new Vector2(balloonX - fp.lane.rect.width + 40f, y);
    }

    public float GetBalloonHeight(string playerId)
    {
        FlyPlayer fp;
        return flyersById.TryGetValue(playerId, out fp) ? fp.y : -1f;
    }

    private void SpawnItemAt(FlyPlayer fp, bool isGift, float y)
    {
        float laneHeight = fp.lane.rect.height;

        GameObject itemObject = new GameObject(isGift ? "Gift" : "Cloud", typeof(RectTransform));
        itemObject.transform.SetParent(fp.lane, false);
        RectTransform rect = itemObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(1f, 0.5f);
        rect.anchorMax = new Vector2(1f, 0.5f);
        rect.sizeDelta = isGift ? new Vector2(90f, 90f) : new Vector2(150f, 110f);
        rect.anchoredPosition = new Vector2(60f, y);


        Image image = itemObject.AddComponent<Image>();
        if (isGift)
        {
            if (giftSprites != null && giftSprites.Length > 0)
                image.sprite = giftSprites[Random.Range(0, giftSprites.Length)];
        }
        else
        {
            image.sprite = cloudSprite;
            image.color = new Color(0.75f, 0.8f, 0.95f, 0.95f);
        }
        image.preserveAspect = true;
        image.raycastTarget = false;

        itemsByLane[fp.data.playerId].Add(new FlyingItem { rect = rect, isGift = isGift, y = y });
    }

    private void MoveLaneItems(FlyPlayer fp, float dt)
    {
        List<FlyingItem> items = itemsByLane[fp.data.playerId];
        float laneWidth = fp.lane.rect.width;
        float balloonX = laneWidth * balloonXFraction;

        for (int i = items.Count - 1; i >= 0; i--)
        {
            FlyingItem item = items[i];
            if (item.rect == null) { items.RemoveAt(i); continue; }

            Vector2 pos = item.rect.anchoredPosition;
            pos.x -= currentItemSpeed * dt;
            item.rect.anchoredPosition = pos;

            // Предметы привязаны к правому краю полосы: мировая X центра = laneWidth + pos.x
            float itemX = laneWidth + pos.x;
            if (Mathf.Abs(itemX - balloonX) < 70f && Mathf.Abs(item.y - fp.y) < 65f)
            {
                if (item.isGift) CollectGift(fp);
                else HitCloud(fp);
                Destroy(item.rect.gameObject);
                items.RemoveAt(i);
                continue;
            }

            if (pos.x < -laneWidth)
            {
                Destroy(item.rect.gameObject);
                items.RemoveAt(i);
            }
        }
    }

    private void CollectGift(FlyPlayer fp)
    {
        fp.gifts++;
        fp.score += giftPoints;
        ApplyScore(fp);
    }

    private void HitCloud(FlyPlayer fp)
    {
        fp.score = Mathf.Max(0, fp.score - cloudPenalty);
        fp.stunUntil = Time.time + stunSeconds;
        ApplyScore(fp);
    }

    private void ApplyScore(FlyPlayer fp)
    {
        if (fp.scoreLabel != null) fp.scoreLabel.text = fp.score.ToString();
        GameManager.Instance.SetRoundScore(fp.data.playerId, 3, fp.score);
    }

    // ------------------------------------------------------------------
    // Итоги
    // ------------------------------------------------------------------

    private void FinishRound()
    {
        if (roundFinished) return;
        roundFinished = true;

        if (spawnRoutine != null) StopCoroutine(spawnRoutine);

        foreach (FlyPlayer fp in flyers)
            GameManager.Instance.SetRoundScore(fp.data.playerId, 3, fp.score);

        if (startButton != null) startButton.interactable = false;
        if (statusText != null) statusText.text = "Приземление! Смотрите таблицу лидеров.";

        if (roundLeaderboard != null) roundLeaderboard.Show(3);
        else Debug.LogError("MiniGame3Manager: не назначен RoundLeaderboardUI.", this);
    }
}
