using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GnomeRunner : MonoBehaviour
{
    public enum RunnerState { Running, WaitingForAnswer, Finished, Frozen }

    [Header("Спрайты персонажа")]
    [SerializeField] private SpriteRenderer bodyRenderer;
    [SerializeField] private SpriteRenderer hatRenderer;
    [SerializeField] private SpriteRenderer iceOverlay;
    [SerializeField] private Transform boxStackRoot;

    [Header("Руки и ноги")]
    [SerializeField] private Transform leftHand;
    [SerializeField] private Transform rightHand;
    [SerializeField] private Transform leftFoot;
    [SerializeField] private Transform rightFoot;
    [SerializeField] private float handHoldWidth = 0.45f;
    [SerializeField] private float handHoldHeightOffset = 0.05f;
    [SerializeField] private float stepSpeed = 12f;
    [SerializeField] private float footSwingDistance = 0.14f;
    [SerializeField] private float footLiftHeight = 0.08f;

    [Header("Баланс стопки")]
    [SerializeField, Min(0f)] private float runSpeed = 3.2f;
    [SerializeField, Min(0f)] private float windAmplitude = 12f;
    [SerializeField, Min(0f)] private float windFrequency = 1.7f;
    [SerializeField, Min(0f)] private float tiltInfluence = 20f;
    [SerializeField, Min(0f)] private float balanceResponse = 100f;
    [SerializeField, Min(1f)] private float tippingAngle = 27f;
    [SerializeField, Min(0f)] private float boxDropCooldown = 0.8f;
    [SerializeField, Min(0.01f)] private float boxSpacing = 0.32f;
    [SerializeField] private Vector2 stackOffset = new Vector2(0f, 1.25f);
    [SerializeField, Min(0.01f)] private float boxScale = 0.55f;
    [SerializeField, Min(0.05f)] private float fallingDuration = 0.45f;
    [SerializeField] private float fallingDistance = 0.8f;

    private readonly List<SpriteRenderer> stackBoxes = new List<SpriteRenderer>();
    private PlayerData player;
    private Sprite boxSprite;
    private RunnerState state;
    private float finishX;
    private float windPhase;
    private float balanceAngle;
    private float tiltInput;
    private float nextAllowedBoxDropTime;
    private int boxesCount;

    private Vector3 leftFootStartPos;
    private Vector3 rightFootStartPos;
    private Vector3 leftHandStartPos;
    private Vector3 rightHandStartPos;
    private Quaternion leftHandStartRot;
    private Quaternion rightHandStartRot;

    public string PlayerId { get { return player != null ? player.playerId : string.Empty; } }
    public string PlayerName { get { return player != null ? player.name : gameObject.name; } }
    public int BoxesCount { get { return boxesCount; } }
    public RunnerState State { get { return state; } }
    public bool IsRunning { get { return state == RunnerState.Running; } }
    public bool IsWaitingForAnswer { get { return state == RunnerState.WaitingForAnswer; } }
    public bool IsFinished { get { return state == RunnerState.Finished; } }
    public bool IsFrozen { get { return state == RunnerState.Frozen; } }
    public bool IsTerminal { get { return IsFinished || IsFrozen; } }

    private void Awake()
    {
        if (bodyRenderer == null)
            bodyRenderer = GetComponent<SpriteRenderer>();

        if (boxStackRoot == null)
        {
            GameObject stack = new GameObject("BoxStack");
            stack.transform.SetParent(transform, false);
            boxStackRoot = stack.transform;
        }

        if (iceOverlay != null)
            iceOverlay.enabled = false;

        if (leftFoot != null) leftFootStartPos = leftFoot.localPosition;
        if (rightFoot != null) rightFootStartPos = rightFoot.localPosition;
        if (leftHand != null)
        {
            leftHandStartPos = leftHand.localPosition;
            leftHandStartRot = leftHand.localRotation;
        }
        if (rightHand != null)
        {
            rightHandStartPos = rightHand.localPosition;
            rightHandStartRot = rightHand.localRotation;
        }
    }

    private void Update()
    {
        if (state != RunnerState.Running)
            return;

        transform.position += Vector3.right * runSpeed * Time.deltaTime;
        AnimateFeet();

        float wind = Mathf.Sin(Time.time * windFrequency + windPhase) * windAmplitude;
        float targetAngle = wind - tiltInput * tiltInfluence;
        balanceAngle = Mathf.MoveTowards(balanceAngle, targetAngle, balanceResponse * Time.deltaTime);

        if (boxStackRoot != null)
            boxStackRoot.localRotation = Quaternion.Euler(0f, 0f, balanceAngle);

        UpdateHandsHold();

        if (boxesCount > 0 && Time.time >= nextAllowedBoxDropTime && Mathf.Abs(balanceAngle) >= tippingAngle)
        {
            LoseOneBox();
            balanceAngle = Mathf.Sign(balanceAngle) * tippingAngle * 0.45f;
            nextAllowedBoxDropTime = Time.time + boxDropCooldown;
        }
    }

    private void AnimateFeet()
    {
        float cycle = Time.time * stepSpeed + windPhase;
        float wave = Mathf.Sin(cycle);

        if (leftFoot != null)
        {
            float lift = Mathf.Max(0f, wave) * footLiftHeight;
            leftFoot.localPosition = leftFootStartPos + new Vector3(wave * footSwingDistance, lift, 0f);
        }

        if (rightFoot != null)
        {
            float lift = Mathf.Max(0f, -wave) * footLiftHeight;
            rightFoot.localPosition = rightFootStartPos + new Vector3(-wave * footSwingDistance, lift, 0f);
        }
    }

    private void UpdateHandsHold()
    {
        if (boxesCount > 0 && boxStackRoot != null)
        {
            Vector3 leftTarget = boxStackRoot.TransformPoint(new Vector3(-handHoldWidth, handHoldHeightOffset, 0f));
            Vector3 rightTarget = boxStackRoot.TransformPoint(new Vector3(handHoldWidth, handHoldHeightOffset, 0f));

            if (leftHand != null)
            {
                leftHand.position = leftTarget;
                leftHand.rotation = boxStackRoot.rotation;
            }
            if (rightHand != null)
            {
                rightHand.position = rightTarget;
                rightHand.rotation = boxStackRoot.rotation;
            }
        }
        else
        {
            if (leftHand != null)
            {
                leftHand.localPosition = leftHandStartPos;
                leftHand.localRotation = leftHandStartRot;
            }
            if (rightHand != null)
            {
                rightHand.localPosition = rightHandStartPos;
                rightHand.localRotation = rightHandStartRot;
            }
        }
    }

    private void ResetFeet()
    {
        if (leftFoot != null) leftFoot.localPosition = leftFootStartPos;
        if (rightFoot != null) rightFoot.localPosition = rightFootStartPos;
    }

    public void Initialize(PlayerData playerData, Sprite crateSprite, int startingBoxes, float targetFinishX, float phase)
    {
        player = playerData;
        boxSprite = crateSprite;
        finishX = targetFinishX;
        windPhase = phase;
        boxesCount = Mathf.Max(0, startingBoxes);
        balanceAngle = 0f;
        tiltInput = 0f;
        state = RunnerState.Running;

        if (bodyRenderer == null)
            bodyRenderer = GetComponent<SpriteRenderer>();

        if (player != null)
        {
            Color playerColor = player.GetColor();
            if (hatRenderer != null)
                hatRenderer.color = playerColor;
        }

        if (iceOverlay != null)
            iceOverlay.enabled = false;

        ResetFeet();
        BuildBoxStack();
        UpdateHandsHold();
    }

    public void SetBalanceInput(float value)
    {
        if (state == RunnerState.Running)
            tiltInput = Mathf.Clamp(value, -1f, 1f);
    }

    public void PauseForQuestion()
    {
        if (state != RunnerState.Running)
            return;

        state = RunnerState.WaitingForAnswer;
        tiltInput = 0f;
        ResetFeet();
    }

    public void ResumeAfterAnswer(bool correct)
    {
        if (state != RunnerState.WaitingForAnswer)
            return;

        if (!correct)
            LoseOneBox();

        state = RunnerState.Running;
        nextAllowedBoxDropTime = Mathf.Max(nextAllowedBoxDropTime, Time.time + boxDropCooldown * 0.5f);
    }

    public void LoseOneBox()
    {
        if (boxesCount == 0)
            return;

        boxesCount--;
        if (stackBoxes.Count == 0)
            return;

        int topIndex = stackBoxes.Count - 1;
        SpriteRenderer droppedBox = stackBoxes[topIndex];
        stackBoxes.RemoveAt(topIndex);

        if (droppedBox != null)
            StartCoroutine(AnimateDroppedBox(droppedBox));

        UpdateHandsHold();
    }

    public void MarkFinished()
    {
        if (IsTerminal)
            return;

        state = RunnerState.Finished;
        tiltInput = 0f;
        ResetFeet();
        if (boxStackRoot != null)
            boxStackRoot.localRotation = Quaternion.identity;
        UpdateHandsHold();
    }

    public void Freeze()
    {
        if (IsTerminal)
            return;

        state = RunnerState.Frozen;
        tiltInput = 0f;
        ResetFeet();
        if (bodyRenderer != null)
            bodyRenderer.color = new Color(0.55f, 0.82f, 1f, 1f);
        if (hatRenderer != null)
            hatRenderer.color = new Color(0.48f, 0.74f, 0.95f, 1f);
        if (iceOverlay != null)
            iceOverlay.enabled = true;
    }

    private void BuildBoxStack()
    {
        int childCount = boxStackRoot.childCount;
        while (childCount != 0)
        {
            childCount--;
            Destroy(boxStackRoot.GetChild(childCount).gameObject);
        }

        stackBoxes.Clear();
        boxStackRoot.localPosition = stackOffset;
        boxStackRoot.localRotation = Quaternion.identity;

        if (boxSprite == null)
            return;

        int baseOrder = bodyRenderer != null ? bodyRenderer.sortingOrder + 2 : 2;
        string sortingLayer = bodyRenderer != null ? bodyRenderer.sortingLayerName : "Default";

        int i = 0;
        while (i != boxesCount)
        {
            GameObject boxObject = new GameObject("GiftBox_" + (i + 1));
            boxObject.transform.SetParent(boxStackRoot, false);
            boxObject.transform.localPosition = Vector3.up * (i * boxSpacing);
            boxObject.transform.localScale = Vector3.one * boxScale;

            SpriteRenderer renderer = boxObject.AddComponent(typeof(SpriteRenderer)) as SpriteRenderer;
            renderer.sprite = boxSprite;
            renderer.sortingLayerName = sortingLayer;
            renderer.sortingOrder = baseOrder + i;
            stackBoxes.Add(renderer);
            i++;
        }
    }

    private IEnumerator AnimateDroppedBox(SpriteRenderer droppedBox)
    {
        if (droppedBox == null)
            yield break;

        Transform boxTransform = droppedBox.transform;
        boxTransform.SetParent(null, true);

        Vector3 start = boxTransform.position;
        Vector3 end = start + Vector3.down * fallingDistance;
        float elapsed = 0f;

        while (fallingDuration - elapsed > 0f && droppedBox != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fallingDuration);
            boxTransform.position = Vector3.Lerp(start, end, t);
            boxTransform.Rotate(0f, 0f, 240f * Time.deltaTime);
            yield return null;
        }

        if (droppedBox != null)
            Destroy(droppedBox.gameObject);
    }
}

