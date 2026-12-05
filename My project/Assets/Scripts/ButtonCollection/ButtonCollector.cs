using System.Collections.Generic;
using UnityEngine;

public enum ButtonType
{
    None,
    Regular,
    Shield,
    Dynamite,
    Strike,
    Heart,
    Dodger,
    Attacker
}

[DisallowMultipleComponent]
public abstract class ButtonCollector : MonoBehaviour
{
    [SerializeField] ButtonType buttonType;
    [SerializeField, Min(0)] int scorePoints = 1;
    [SerializeField, Min(0f), Tooltip("Relative spawn weight; the manager adjusts it based on the current population of this button type.")]
    float spawnWeight = 25f;

    protected NeedleManager NeedleManager { get; private set; }
    protected Transform Needle { get; private set; }

    public ButtonType Type => buttonType;
    public int ScorePoints => scorePoints;
    public float SpawnWeight => spawnWeight;
    public virtual bool CountsAsCollected => true;

    public void Initialize(NeedleManager needleManager, Transform needle)
    {
        NeedleManager = needleManager;
        Needle = needle;

        SpriteRenderer spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer != null)
        {
            spriteRenderer.sortingOrder = 6;
        }

        OnButtonSpawned();
    }

    protected virtual void Update()
    {
        OnButtonUpdate();
    }

    protected virtual void OnButtonSpawned() { }
    protected virtual void OnButtonUpdate() { }
    public virtual void OnCollected(ButtonManager buttonManager) { }

    /// <param name="previousTipPosition">Needle tip before this sample.</param>
    /// <param name="currentTipPosition">Needle tip after this sample.</param>
    /// <param name="closedThreadLoop">
    /// Newly closed thread polygon (eye-end loop), or null/empty when none formed this step.
    /// Circling collectors use this; striking collectors use tip movement.
    /// </param>
    public abstract bool TryCollect(
        Vector2 previousTipPosition,
        Vector2 currentTipPosition,
        IReadOnlyList<Vector2> closedThreadLoop,
        float buttonDistanceThreshold);
}
