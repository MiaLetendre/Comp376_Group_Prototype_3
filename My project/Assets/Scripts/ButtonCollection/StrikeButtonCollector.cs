using System;
using UnityEngine;
using System.Collections.Generic;

[DisallowMultipleComponent]
public class StrikeButtonCollector : ButtonCollector
{
    [Tooltip("The number of tip strikes required to collect this button.")]
    [SerializeField, Min(1)] int strikesRequired = 1;

    private CircleCollider2D buttonCollider;
    private int currentStrikes;
    private bool tipWasInside;
    public event Action OnStrikeCounted;

    protected virtual bool IsCollectionReady => currentStrikes >= strikesRequired;

    protected virtual void Awake()
    {
        buttonCollider = GetComponent<CircleCollider2D>();
        if (buttonCollider == null)
        {
            CircleCollider2D circle = gameObject.AddComponent<CircleCollider2D>();
            circle.isTrigger = true;
            SpriteRenderer spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer != null && spriteRenderer.sprite != null)
            {
                Vector3 extents = spriteRenderer.sprite.bounds.extents;
                circle.radius = Mathf.Min(extents.x, extents.y);
                circle.offset = spriteRenderer.sprite.bounds.center;
            }

            buttonCollider = circle;
        }
    }

    public override bool TryCollect(
        Vector2 previousTipPosition,
        Vector2 currentTipPosition,
        IReadOnlyList<Vector2> closedThreadLoop,
        float buttonDistanceThreshold)
    {
        // Striking is tip-only. Loop-closure passes must not count as tip hits.
        if (closedThreadLoop != null && closedThreadLoop.Count >= 3)
        {
            return false;
        }

        if (IsCollectionReady)
        {
            return true;
        }

        if (buttonCollider == null)
        {
            return false;
        }

        Vector2 center = buttonCollider.transform.TransformPoint(buttonCollider.offset);
        Vector3 scale = buttonCollider.transform.lossyScale;
        float radius = buttonCollider.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        float radiusSq = radius * radius;

        bool tipHit = TipSegmentIntersectsCircle(previousTipPosition, currentTipPosition, center, radius) ||
                      (currentTipPosition - center).sqrMagnitude <= radiusSq;

        if (tipHit && !tipWasInside)
        {
            currentStrikes++;
            tipWasInside = true;
            OnStrikeCounted?.Invoke();
            return IsCollectionReady;
        }

        if (!tipHit)
        {
            tipWasInside = false;
        }

        return false;
    }

    private static bool TipSegmentIntersectsCircle(Vector2 from, Vector2 to, Vector2 center, float radius)
    {
        Vector2 movement = to - from;
        float distance = movement.magnitude;
        if (distance <= Mathf.Epsilon)
        {
            return (from - center).sqrMagnitude <= radius * radius;
        }

        Vector2 direction = movement / distance;
        Vector2 fromCenter = from - center;
        float distanceFromPathToCenter = Mathf.Abs(fromCenter.x * direction.y - fromCenter.y * direction.x);
        if (distanceFromPathToCenter > radius)
        {
            return false;
        }

        float halfChordLength = Mathf.Sqrt(radius * radius - distanceFromPathToCenter * distanceFromPathToCenter);
        float pathStart = Vector2.Dot(fromCenter, direction);
        float pathEnd = pathStart + distance;
        return pathEnd >= -halfChordLength && pathStart <= halfChordLength;
    }
}
