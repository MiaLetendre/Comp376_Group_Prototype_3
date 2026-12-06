using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class NeedleManager : MonoBehaviour
{
    private const int MaxNeedleHealth = 3;


    [Header("Movement")]
    // [SerializeField] private float baseMovementSpeed = .02f;
    [SerializeField] private float sensitivity = 1f;
    [SerializeField, Min(0.01f), Tooltip("World-space distance between path samples when the needle jumps far in one frame.")]
    private float fastMoveSubstepDistance = 0.08f;
    [Header("Damage")]
    [SerializeField, Min(0f), Tooltip("Invulnerability time after taking damage.")]
    private float damageGracePeriod = 3f;
    [Header("Fast Move Sound")]
    [SerializeField, Min(0f), Tooltip("Smoothed cursor speed (world units/sec) that triggers the fast-move sound.")]
    private float fastMoveSpeedThreshold = 25f;
    [SerializeField, Min(0f), Tooltip("Speed must drop below this before the sound can trigger again.")]
    private float fastMoveRearmSpeed = 10f;
    [SerializeField, Min(0.0001f), Tooltip("Speed smoothing time constant in seconds. Higher = ignores short spikes more.")]
    private float fastMoveSpeedSmoothing = 0.05f;
    [SerializeField, Min(0f), Tooltip("Minimum time between fast-move sounds.")]
    private float fastMoveSoundCooldown = 0.25f;
    private Vector2 virtualNeedlePos;

    public int ButtonsCollected => buttonManager != null ? buttonManager.ButtonsCollected : 0;
    public int Score => buttonManager != null ? buttonManager.Score : 0;
    public int ActiveButtonCount => buttonManager != null ? buttonManager.ActiveButtonCount : 0;
    public event System.Action OnDamageTaken;
    public bool IsInvulnerable => gracePeriodRemaining > 0f;

    private NeedleView needleView;
    private ButtonManager buttonManager;
    private int needleHealth = MaxNeedleHealth;
    private Vector2 lastMouseWorldPosition;
    private float gracePeriodRemaining;
    private float smoothedCursorSpeed;
    private bool fastMoveArmed = true;
    private float fastMoveCooldownRemaining;
    private const string SensitivityPrefKey = "MouseSensitivity";

    public event System.Action<Vector2> OnDynamiteCaptured // forward the event from the button manager    
    {
        add
        {
            if (buttonManager != null)
            {
                buttonManager.DynamiteCaptured += value;
            }
        }
        remove
        {
            if (buttonManager != null)
            {
                buttonManager.DynamiteCaptured -= value;
            }
        }
    }

    private void Awake()
    {
        needleView = GetComponent<NeedleView>();
        if (needleView == null)
        {
            Debug.LogError("NeedleView must be added to the NeedleManager GameObject.", this);
        }

        buttonManager = GetComponent<ButtonManager>();
        if (buttonManager == null)
        {
            Debug.LogError("ButtonManager must be added and configured on the NeedleManager GameObject.", this);
        }
        else
        {
            buttonManager.Initialize(this);
        }
        sensitivity = PlayerPrefs.GetFloat(SensitivityPrefKey, 1f);
        SyncToDisplayRefreshRate();
        if (needleView != null)
        {
            virtualNeedlePos = transform.position;
        }
    }

    private void Start()
    {
        SyncToDisplayRefreshRate();

        if (needleView == null)
        {
            return;
        }

        needleView.Initialize();

        // Initialize the needle position so it does not start at origin
        if (Mouse.current != null && Camera.main != null)
        {
            virtualNeedlePos = Mouse.current.position.ReadValue();
            lastMouseWorldPosition = needleView.GetMouseWorldPosition(virtualNeedlePos);
        }
    }

    private static void SyncToDisplayRefreshRate()
    {
        // Match the monitor refresh rate instead of forcing 60 FPS.
        QualitySettings.vSyncCount = 1;
        Application.targetFrameRate = -1;
    }

    private void Update()
    {
        UpdateDamageGracePeriod();

        if (needleHealth <= 0)
        {
            return;
        }

        if (needleView == null || Mouse.current == null || Camera.main == null)
        {
            return;
        }

        Vector2 mouseDelta = Mouse.current.delta.ReadValue() * sensitivity;
        virtualNeedlePos += mouseDelta;

        virtualNeedlePos.x = Mathf.Clamp(virtualNeedlePos.x, 0f, Screen.width);
        virtualNeedlePos.y = Mathf.Clamp(virtualNeedlePos.y, 0f, Screen.height);

        Vector2 currentMouseWorldPosition = needleView.GetMouseWorldPosition(virtualNeedlePos);

        // Fast flicks can skip over thread/buttons in one frame — walk the path in small steps.
        ProcessMovementAlongPath(lastMouseWorldPosition, currentMouseWorldPosition);
        UpdateFastMoveSound(lastMouseWorldPosition, currentMouseWorldPosition);

        needleView.UpdateView(virtualNeedlePos, Time.deltaTime);

        lastMouseWorldPosition = currentMouseWorldPosition;
    }

    private void UpdateDamageGracePeriod()
    {
        if (gracePeriodRemaining <= 0f)
        {
            return;
        }

        gracePeriodRemaining -= Time.deltaTime;
        if (gracePeriodRemaining <= 0f)
        {
            gracePeriodRemaining = 0f;
            if (needleView != null)
            {
                needleView.SetDamageFlashActive(false);
            }
            return;
        }

        if (needleView != null)
        {
            needleView.SetDamageFlashActive(true);
        }
    }

    // Plays a sound once per fast flick, based on how far the cursor moved over time.
    private void UpdateFastMoveSound(Vector2 previousPosition, Vector2 currentPosition)
    {
        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f)
        {
            return;
        }

        fastMoveCooldownRemaining -= deltaTime;

        // Framerate-independent smoothing so single-frame spikes don't trigger the sound.
        float instantSpeed = Vector2.Distance(previousPosition, currentPosition) / deltaTime;
        float blend = 1f - Mathf.Exp(-deltaTime / Mathf.Max(0.0001f, fastMoveSpeedSmoothing));
        smoothedCursorSpeed = Mathf.Lerp(smoothedCursorSpeed, instantSpeed, blend);

        if (fastMoveArmed && smoothedCursorSpeed >= fastMoveSpeedThreshold && fastMoveCooldownRemaining <= 0f)
        {
            fastMoveArmed = false;
            fastMoveCooldownRemaining = fastMoveSoundCooldown;
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayNeedleFastMoveSound();
            }
        }
        else if (!fastMoveArmed && smoothedCursorSpeed < fastMoveRearmSpeed)
        {
            // Hysteresis: re-arm only after the needle slows down.
            fastMoveArmed = true;
        }
    }

    private void ProcessMovementAlongPath(Vector2 previousHeadPosition, Vector2 currentHeadPosition)
    {
        if (buttonManager == null)
        {
            return;
        }

        float distance = Vector2.Distance(previousHeadPosition, currentHeadPosition);
        float stepSize = Mathf.Max(0.01f, fastMoveSubstepDistance);
        int steps = Mathf.Clamp(Mathf.CeilToInt(distance / stepSize), 1, 48);

        Vector2 prior = previousHeadPosition;
        for (int i = 1; i <= steps; i++)
        {
            Vector2 sample = Vector2.Lerp(previousHeadPosition, currentHeadPosition, i / (float)steps);
            bool threadCrossingStarted = TryFindNeedleThreadCrossing(prior, sample);
            buttonManager.ProcessButtonCollection(prior, sample, threadCrossingStarted);
            prior = sample;
        }
    }

    private bool TryFindNeedleThreadCrossing(Vector2 previousHeadPosition, Vector2 currentHeadPosition)
    {
        // Ignore if the needle view is not available or if the needle has not moved significantly
        if (needleView == null ||
            (currentHeadPosition - previousHeadPosition).sqrMagnitude <= 0.00000001f)
        {
            return false;
        }

        // Treat the needle's movement this frame as a segment and test it against each thread segment
        Vector2 needleDirection = currentHeadPosition - previousHeadPosition;
        for (int i = 9; i < needleView.ThreadNodeCount; i++)
        {
            // Get the thread segment's start and direction, and compute the cross product to determine if they are parallel.
            Vector2 threadStart = needleView.GetThreadNodePosition(i - 1);
            Vector2 threadDirection = needleView.GetThreadNodePosition(i) - threadStart;
            float denominator = CrossProduct(needleDirection, threadDirection);

            if (Mathf.Abs(denominator) < 0.000001f)
            {
                // If parallel, skip
                continue;
            }

            // Solve for each segment's normalized intersection position (between 0-1 means within that segment)
            Vector2 offset = threadStart - previousHeadPosition;
            float needleAmount = CrossProduct(offset, threadDirection) / denominator;
            float threadAmount = CrossProduct(offset, needleDirection) / denominator;

            // A crossing occurs only if the intersection lies on both segments.
            if (needleAmount >= 0f && needleAmount <= 1f &&
                threadAmount >= 0f && threadAmount <= 1f)
            {
                return true;
            }
        }

        return false;
    }

    private static float CrossProduct(Vector2 first, Vector2 second)
    {
        return first.x * second.y - first.y * second.x;
    }

    public void RestoreNeedleHealth(int amount)
    {
        if (needleHealth <= 0)
        {
            return;
        }

        needleHealth = Mathf.Min(MaxNeedleHealth, needleHealth + amount);
    }

    public void ResetRunState()
    {
        needleHealth = MaxNeedleHealth;
        gracePeriodRemaining = 0f;
        smoothedCursorSpeed = 0f;
        fastMoveArmed = true;
        fastMoveCooldownRemaining = 0f;
        if (needleView != null)
        {
            needleView.SetDamageFlashActive(false);
        }

        if (buttonManager != null)
        {
            buttonManager.ClearRunState();
        }
    }

    public bool DamageNeedle(int amount, Vector2 knockback)
    {
        if (needleHealth <= 0 || IsInvulnerable || amount <= 0)
        {
            return false;
        }

        int previousHealth = needleHealth;
        needleHealth = Mathf.Max(0, needleHealth - amount);
        if (needleHealth >= previousHealth)
        {
            return false;
        }

        gracePeriodRemaining = damageGracePeriod;
        if (needleView != null)
        {
            needleView.SetDamageFlashActive(true);
        }

        OnDamageTaken?.Invoke();
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayNailDamagedSound();
        }

        Transform needleTransform = GetNeedleTransform();
        if (needleTransform != null && knockback.sqrMagnitude > 0.0001f)
        {
            needleTransform.position += (Vector3)knockback;
            if (needleView != null)
            {
                needleView.SynchronizeNeedlePosition();
            }
        }

        if (needleHealth <= 0)
        {
            gracePeriodRemaining = 0f;
            if (needleView != null)
            {
                needleView.SetDamageFlashActive(false);
            }
            Debug.Log("Needle broke! Buttons collected: " + ButtonsCollected);
        }

        return true;
    }

    public void NotifyExplosion(Vector2 position)
    {
        if (buttonManager != null)
        {
            buttonManager.NotifyDynamiteCaptured(position);
        }
    }

    public void DespawnButton(GameObject button)
    {
        if (buttonManager != null)
        {
            buttonManager.DespawnButton(button);
        }
    }

    public Transform GetNeedleTransform()
    {
        return needleView != null ? needleView.GetNeedleTransform() : null;
    }

    public Vector2 GetNeedleHeadPosition()
    {
        return needleView != null ? needleView.GetNeedleHeadPosition() : Vector2.zero;
    }

    public int GetNeedleHealth()
    {
        return needleHealth;
    }

    public int GetMaxNeedleHealth()
    {
        return MaxNeedleHealth;
    }

    public bool IsNeedleAtFullHealth()
    {
        return needleHealth >= MaxNeedleHealth;
    }

    public void AddScorePoints(int points)
    {
        if (buttonManager == null)
        {
            Debug.LogError("Cannot add score points because ButtonManager is missing.", this);
            return;
        }

        // ButtonManager owns the score, so all awards pass through it.
        buttonManager.AddScorePoints(points);
    }

    // Show the collection feedback effect for a button collector, using its custom settings if available.
    public void ShowScoreFeedback(ButtonCollector collector, int pointsAwarded)
    {
        if (collector == null)
        {
            Debug.LogError("Cannot show button feedback because its collector is missing.", this);
            return;
        }

        CollectionFeedbackEffect feedbackEffect = GetComponent<CollectionFeedbackEffect>();
        if (feedbackEffect == null)
        {
            Debug.LogError("CollectionFeedbackEffect is missing from NeedleManager.", this);
            return;
        }

        CollectionFeedbackSettings settings = collector.GetComponent<CollectionFeedbackSettings>();
        Vector3 defaultPosition = GetNeedleHeadPosition();
        if (settings != null)
        {
            // Keep the prefab's visual settings but omit its collection message during slashes.
            settings.ShowScoreOnly(feedbackEffect, defaultPosition, pointsAwarded);
            return;
        }

        feedbackEffect.Show(defaultPosition, "+" + pointsAwarded);
    }

    public bool IsNeedleAlive()
    {
        return needleHealth > 0;
    }

    public void SetSensitivity(float sens)
    {
        sensitivity = sens;
        //sets player preference for sensitivity
        PlayerPrefs.SetFloat(SensitivityPrefKey, sens);
    }

    public float GetSensitivity()
    {
        return sensitivity;
    }

    private void ResetVirtualCursorToCenter()
    {
        virtualNeedlePos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        if (needleView != null && Camera.main != null)
        {
            lastMouseWorldPosition = needleView.GetMouseWorldPosition(virtualNeedlePos);
        }
    }



}
