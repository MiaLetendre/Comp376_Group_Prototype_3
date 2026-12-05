using System.Collections.Generic;
using UnityEngine;

public class ButtonManager : MonoBehaviour
{
    // Softens population balancing so rare button types are favored without overwhelming other types.
    private const float SpawnBalanceSmoothing = 0.35f;

    [Header("Button Spawning")]
    [SerializeField] private Transform buttonParent;
    [SerializeField] private float buttonDistanceThreshold = 2f;

    [Header("Effects")]
    [SerializeField] private SlowMoVignetteEffect slowMoVignetteEffect;

    private readonly Dictionary<GameObject, ButtonCollector> buttons = new Dictionary<GameObject, ButtonCollector>();
    private readonly Dictionary<ButtonType, int> activeButtonCountsByType = new Dictionary<ButtonType, int>();
    // Reused snapshot of button keys so iteration can remove entries without allocating every frame.
    private readonly List<GameObject> buttonKeyBuffer = new List<GameObject>();
    private NeedleManager needleManager;
    private CollectionFeedbackEffect collectionFeedbackEffect;
    private int buttonsCollected;
    private int score;

    public int ButtonsCollected => buttonsCollected;
    public int Score => score;
    public event System.Action<Vector2> DynamiteCaptured;

    public void NotifyDynamiteCaptured(Vector2 position)
    {
        DynamiteCaptured?.Invoke(position);
    }

    public void AddScorePoints(int points)
    {
        if (points < 0)
        {
            Debug.LogError("Cannot add a negative number of score points.", this);
            return;
        }

        // Keep the cumulative score within the int-backed score range.
        long updatedScore = (long)score + points;
        score = updatedScore > int.MaxValue ? int.MaxValue : (int)updatedScore;
    }

    public int ActiveButtonCount
    {
        get
        {
            int count = 0;
            foreach (int typeCount in activeButtonCountsByType.Values)
            {
                count += typeCount;
            }
            return count;
        }
    }

    public void Initialize(NeedleManager needleManagerOwner)
    {
        needleManager = needleManagerOwner;
        if (buttonParent == null && needleManagerOwner != null)
        {
            buttonParent = needleManagerOwner.transform;
        }

        // Ensure a CollectionFeedbackEffect exists on the needle manager for button collection feedback
        if (collectionFeedbackEffect == null && needleManagerOwner != null)
        {
            collectionFeedbackEffect = needleManagerOwner.GetComponent<CollectionFeedbackEffect>();
            if (collectionFeedbackEffect == null)
            {
                collectionFeedbackEffect = needleManagerOwner.gameObject.AddComponent<CollectionFeedbackEffect>();
            }
        }
    }

    private List<GameObject> SnapshotButtonKeys()
    {
        buttonKeyBuffer.Clear();
        buttonKeyBuffer.AddRange(buttons.Keys);
        return buttonKeyBuffer;
    }

    private int GetActiveButtonCountByType(ButtonType type)
    {
        return activeButtonCountsByType.TryGetValue(type, out int count) ? count : 0;
    }

    public void ProcessTipStrikes(Vector2 previousTipPosition, Vector2 currentTipPosition)
    {
        ProcessButtonCollection(previousTipPosition, currentTipPosition, null, stopAfterFirstCollect: true);
    }

    public void ProcessClosedThreadLoop(IReadOnlyList<Vector2> closedThreadLoop)
    {
        if (closedThreadLoop == null || closedThreadLoop.Count < 3)
        {
            return;
        }

        // Anything enclosed by the new thread loop can be collected in the same closure.
        ProcessButtonCollection(Vector2.zero, Vector2.zero, closedThreadLoop, stopAfterFirstCollect: false);
    }

    private void ProcessButtonCollection(
        Vector2 previousTipPosition,
        Vector2 currentTipPosition,
        IReadOnlyList<Vector2> closedThreadLoop,
        bool stopAfterFirstCollect)
    {
        if (buttons.Count == 0) return;

        List<GameObject> buttonKeys = SnapshotButtonKeys();
        for (int i = 0; i < buttonKeys.Count; i++)
        {
            GameObject button = buttonKeys[i];
            if (button == null ||
                !buttons.TryGetValue(button, out ButtonCollector collector) ||
                collector == null)
            {
                RemoveAndDestroyButton(button, playSound: true);
                continue;
            }

            if (!collector.TryCollect(
                    previousTipPosition,
                    currentTipPosition,
                    closedThreadLoop,
                    buttonDistanceThreshold))
            {
                continue;
            }

            // Feedback uses the actual score change, including collector-specific awards.
            int previousScore = score;
            collector.OnCollected(this);
            bool countsAsCollected = collector.CountsAsCollected;
            if (countsAsCollected)
            {
                OnButtonCollected(collector.ScorePoints);
            }

            ShowCollectionFeedback(collector, Mathf.Max(0, score - previousScore));
            RemoveAndDestroyButton(button, playSound: true);
            if (stopAfterFirstCollect)
            {
                break;
            }
        }
    }

    // Displays the feeback for the button collection, including any custom message and awarded points.
    private void ShowCollectionFeedback(ButtonCollector collector, int pointsAwarded)
    {
        if (collectionFeedbackEffect == null)
        {
            Debug.LogError("CollectionFeedbackEffect is missing from ButtonManager.", this);
            return;
        }

        // Feedback is shown at needle tip, or at the button as a fallback
        Vector3 defaultPosition = needleManager != null ? needleManager.GetNeedleHeadPosition() : collector.transform.position;

        CollectionFeedbackSettings settings = collector.GetComponent<CollectionFeedbackSettings>();
        if (settings != null)
        {
            // Prefab settings choose the message, colors, and whether to anchor at the button.
            settings.Show(collectionFeedbackEffect, defaultPosition, pointsAwarded);
            return;
        }

        // Default feedback shows only the points awarded, with no custom message. 
        // This is used for gold-button slashes, which have their own prefab settings
        string text = pointsAwarded > 0 ? "+" + pointsAwarded : "NICE!";
        collectionFeedbackEffect.Show(defaultPosition, text);
    }

    private void OnButtonCollected(int scorePoints)
    {
        buttonsCollected++;
        AddScorePoints(scorePoints);
    }

    public void DespawnButton(GameObject button)
    {
        RemoveAndDestroyButton(button, playSound: true);
    }

    public void ClearRunState()
    {
        List<GameObject> buttonKeys = SnapshotButtonKeys();
        for (int i = 0; i < buttonKeys.Count; i++)
        {
            RemoveAndDestroyButton(buttonKeys[i], playSound: false);
        }

        buttonsCollected = 0;
        score = 0;
        activeButtonCountsByType.Clear();
    }

    private void RemoveAndDestroyButton(GameObject button, bool playSound = true)
    {
        if (button == null)
        {
            return;
        }

        if (buttons.TryGetValue(button, out ButtonCollector collector))
        {
            buttons.Remove(button);
            if (collector != null)
            {
                DecrementActiveButtonCount(collector.Type);

                if (collector is StrikeButtonCollector strikeCollector)
                {
                    strikeCollector.OnStrikeCounted -= PlayButtonHitSound;
                }

                if (collector is WrapButtonCollector wrapCollector && collector.Type == ButtonType.Shield)
                {
                    wrapCollector.OnWrapCounted -= OnShieldWrapCounted;
                }
            }
            else
            {
                RebuildActiveButtonCountsByType();
            }
        }

        // Destroy the button.
        if (button != null)
        {
            if (playSound && AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayButtonDestroyedSound();
            }

            Destroy(button);
        }
    }

    private void PlayButtonHitSound()
    {
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayButtonHitSound();
        }
    }

    private void OnShieldWrapCounted(int wrapCount)
    {
        if (wrapCount == 1 && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayShieldRemovedSound();
        }
    }

    private void DecrementActiveButtonCount(ButtonType type)
    {
        int typeCount = GetActiveButtonCountByType(type) - 1;
        if (typeCount <= 0)
        {
            activeButtonCountsByType.Remove(type);
        }
        else
        {
            activeButtonCountsByType[type] = typeCount;
        }
    }

    private void RebuildActiveButtonCountsByType()
    {
        activeButtonCountsByType.Clear();
        foreach (KeyValuePair<GameObject, ButtonCollector> entry in buttons)
        {
            if (entry.Key == null || entry.Value == null) continue;

            ButtonType type = entry.Value.Type;
            activeButtonCountsByType[type] = GetActiveButtonCountByType(type) + 1;
        }
    }

    // The active Level supplies which prefabs may spawn, how fast they move, and which way
    // (direction +1 = falls, -1 = rises).
    public void SpawnRandomButton(Vector2 position, IReadOnlyList<ButtonCollector> pool, Vector2 gravityRange, float direction = 1f)
    {
        ButtonCollector selectedButtonType = PickRandomButton(pool);
        if (selectedButtonType != null)
        {
            SpawnButton(position, selectedButtonType, gravityRange, direction);
        }
    }

    private ButtonCollector PickRandomButton(IReadOnlyList<ButtonCollector> pool)
    {
        if (pool == null) return null;

        float totalWeight = 0f;
        int activeCount = Mathf.Max(1, ActiveButtonCount);
        ButtonCollector selectedButtonType = null;

        // Favor underrepresented types while maintaining a weighted random choice.
        foreach (ButtonCollector buttonType in pool)
        {
            if (buttonType == null || buttonType.SpawnWeight <= 0f) continue;
            if (buttonType.Type == ButtonType.None)
            {
                Debug.LogError($"Button prefab '{buttonType.name}' needs a valid button type.", buttonType);
                continue;
            }

            // Allow only one gold button to exist in the scene at a time.
            if (buttonType is GoldButtonCollector && GetActiveButtonCountByType(buttonType.Type) > 0)
            {
                continue;
            }

            // Cap dodge/fuse bombs so the screen doesn't fill with ticking threats.
            if (buttonType.Type == ButtonType.Dodger && GetActiveButtonCountByType(ButtonType.Dodger) >= 2)
            {
                continue;
            }

            // Calculate this type's share of the currently active buttons.
            float share = GetActiveButtonCountByType(buttonType.Type) / (float)activeCount;
            float weight = buttonType.SpawnWeight / (SpawnBalanceSmoothing + share);
            weight *= GetHealthDependentSpawnMultiplier(buttonType);
            if (weight <= 0f) continue;

            totalWeight += weight;
            // Replace the current choice with probability proportional to this type's weight.
            if (Random.value * totalWeight < weight)
            {
                selectedButtonType = buttonType;
            }
        }

        if (selectedButtonType == null)
        {
            Debug.LogError("No valid button prefabs are configured in the current level's button pool.", this);
            return null;
        }

        return selectedButtonType;
    }

    private float GetHealthDependentSpawnMultiplier(ButtonCollector buttonType)
    {
        if (buttonType == null || buttonType.Type != ButtonType.Heart || needleManager == null)
        {
            return 1f;
        }

        int health = needleManager.GetNeedleHealth();
        int maxHealth = needleManager.GetMaxNeedleHealth();

        // 1 HP: current chance. 2 HP: half. Full HP: much rarer.
        if (health >= maxHealth)
        {
            return 0.1f;
        }

        if (health == maxHealth - 1)
        {
            return 0.5f;
        }

        return 1f;
    }

    // For a button authored into a level scene instead of spawned (e.g. L8's Button Master).
    public void TrackPlacedButton(ButtonCollector collector)
    {
        if (collector == null || buttons.ContainsKey(collector.gameObject)) return;

        collector.Initialize(needleManager, needleManager != null ? needleManager.GetNeedleTransform() : null);
        buttons.Add(collector.gameObject, collector);
        activeButtonCountsByType[collector.Type] = GetActiveButtonCountByType(collector.Type) + 1;
    }

    private void SpawnButton(Vector2 position, ButtonCollector selectedButtonType, Vector2 gravityRange, float direction)
    {
        // Instantiate the selected prefab and initialize its collector and spawn-specific behaviors.
        Transform parent = buttonParent != null ? buttonParent : needleManager != null ? needleManager.transform : transform;
        GameObject newButton = Instantiate(selectedButtonType.gameObject, position, Quaternion.identity, parent);
        ButtonCollector collector = newButton.GetComponent<ButtonCollector>();
        if (collector == null || collector.Type == ButtonType.None)
        {
            Debug.LogError($"Spawned button '{newButton.name}' needs a valid ButtonCollector type.", newButton);
            Destroy(newButton);
            return;
        }

        
        

        collector.Initialize(needleManager, needleManager != null ? needleManager.GetNeedleTransform() : null);

        Rigidbody2D body = newButton.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.gravityScale *= Random.Range(gravityRange.x, gravityRange.y) * direction;
        }


        if (collector is GoldButtonCollector goldCollector)
        {
            goldCollector.SetEffectController(slowMoVignetteEffect);
        }

        if (collector is StrikeButtonCollector strikeCollector)
        {
            strikeCollector.OnStrikeCounted += PlayButtonHitSound;
        }

        if (collector is WrapButtonCollector wrapCollector && collector.Type == ButtonType.Shield)
        {
            wrapCollector.OnWrapCounted += OnShieldWrapCounted;
        }

        buttons.Add(newButton, collector);
        activeButtonCountsByType[collector.Type] = GetActiveButtonCountByType(collector.Type) + 1;
    }

    // Removes buttons that have left the screen through the edge they are moving toward:
    // falling buttons below bottomCutoff, rising (negative gravity) buttons above topCutoff.
    public void DespawnButtonsPastExit(float bottomCutoff, float topCutoff)
    {
        if (buttons == null || buttons.Count == 0) return;

        List<GameObject> buttonKeys = SnapshotButtonKeys();
        for (int i = 0; i < buttonKeys.Count; i++)
        {
            GameObject button = buttonKeys[i];
            if (button == null)
            {
                RemoveAndDestroyButton(button, playSound: true);
                continue;
            }

            Rigidbody2D body = button.GetComponent<Rigidbody2D>();
            bool rising = body != null && body.gravityScale < 0f;
            float y = button.transform.position.y;
            if (rising ? y > topCutoff : y < bottomCutoff)
            {
                RemoveAndDestroyButton(button, playSound: true);
            }
        }
    }

}
