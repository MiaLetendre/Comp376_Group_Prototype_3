using UnityEngine;
using System;

public class WrapButtonCollector : ButtonCollector
{
    [Tooltip("The number of wraps required to collect this button.")]
    [SerializeField, Min(1)] int wrapsRequired = 1;
    [Tooltip("Sprite shown after the shield has absorbed a wrap.")]
    [SerializeField] private Sprite depletedShieldSprite;
    private int currentWraps;
    // Degrees of continuous opposite-direction motion that discards earlier wrap progress.
    private const float ReverseResetAngle = 45f;
    private float accumulatedAngle;
    private float reverseAngle;
    private bool trackingWrap;
    public event Action<int> OnWrapCounted;

    public int WrapsRequired => wrapsRequired;
    public int CurrentWraps => currentWraps;

    public override bool TryCollect(
        Vector2 previousNeedlePosition,
        Vector2 currentNeedlePosition,
        bool threadCrossingStarted,
        float buttonDistanceThreshold)
    {
        Vector2 buttonCenter = transform.position;
        Vector2 previousOffset = previousNeedlePosition - buttonCenter;
        Vector2 currentOffset = currentNeedlePosition - buttonCenter;
        if (previousOffset.sqrMagnitude <= Mathf.Epsilon ||
            currentOffset.sqrMagnitude <= Mathf.Epsilon)
        {
            trackingWrap = false;
            accumulatedAngle = 0f;
            reverseAngle = 0f;
            return false;
        }

        if (!trackingWrap)
        {
            trackingWrap = true;
            accumulatedAngle = 0f;
            reverseAngle = 0f;
        }

        float cross = previousOffset.x * currentOffset.y - previousOffset.y * currentOffset.x;
        float dot = Vector2.Dot(previousOffset, currentOffset);
        float deltaAngle = Mathf.Atan2(cross, dot) * Mathf.Rad2Deg;
        accumulatedAngle += deltaAngle;

        // Angle builds up from any needle movement since spawn (e.g. swiping past the button).
        // Once the needle clearly turns the other way, drop that stale progress so a circle in the
        // new direction isn't delayed by having to unwind it first. Small jitter is ignored.
        if (Mathf.Abs(deltaAngle) > 0f && Mathf.Sign(deltaAngle) != Mathf.Sign(accumulatedAngle - deltaAngle) &&
            Mathf.Abs(accumulatedAngle - deltaAngle) > Mathf.Epsilon)
        {
            reverseAngle += deltaAngle;
            if (Mathf.Abs(reverseAngle) >= ReverseResetAngle)
            {
                accumulatedAngle = reverseAngle;
                reverseAngle = 0f;
            }
        }
        else
        {
            reverseAngle = 0f;
        }

        if (Mathf.Abs(accumulatedAngle) < 360f)
        {
            return false;
        }

        currentWraps++;
        if (Type == ButtonType.Shield && currentWraps == 1 && depletedShieldSprite != null)
        {
            SpriteRenderer spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer != null)
            {
                spriteRenderer.sprite = depletedShieldSprite;
            }
        }

        OnWrapCounted?.Invoke(currentWraps);
        accumulatedAngle -= Mathf.Sign(accumulatedAngle) * 360f;
        return currentWraps >= wrapsRequired;
    }
}
