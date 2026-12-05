using System;
using System.Collections.Generic;
using UnityEngine;

public class WrapButtonCollector : ButtonCollector
{
    [Tooltip("The number of thread loops that must enclose this button to collect it.")]
    [SerializeField, Min(1)] int wrapsRequired = 1;
    [Tooltip("World-space forgiveness around the loop. Buttons slightly outside the thread still count as circled.")]
    [SerializeField, Min(0f)] private float enclosureBuffer = 0.45f;
    [Tooltip("Ignore follow-up loop detections that are basically the same circle.")]
    [SerializeField, Min(0.05f)] private float duplicateLoopCooldown = 0.55f;
    [Tooltip("Sprite shown after the shield has absorbed a wrap.")]
    [SerializeField] private Sprite depletedShieldSprite;

    private int currentWraps;
    private float nextWrapAllowedTime;
    private Vector2 lastCountedLoopCentroid;
    private float lastCountedLoopArea;
    private bool hasLastCountedLoop;
    public event Action<int> OnWrapCounted;

    public override bool TryCollect(
        Vector2 previousTipPosition,
        Vector2 currentTipPosition,
        IReadOnlyList<Vector2> closedThreadLoop,
        float buttonDistanceThreshold)
    {
        // Circling is driven by the thread: a button is only affected when a closed loop forms around it.
        if (closedThreadLoop == null || closedThreadLoop.Count < 3)
        {
            return false;
        }

        Vector2 buttonCenter = transform.position;
        float buffer = enclosureBuffer + GetButtonRadius() * 0.35f;
        if (!IsEnclosedByLoop(buttonCenter, closedThreadLoop, buffer))
        {
            return false;
        }

        GetLoopSignature(closedThreadLoop, out Vector2 centroid, out float area);

        // One physical circle often closes for several frames — only count distinct loops.
        if (Time.time < nextWrapAllowedTime || IsDuplicateOfLastCountedLoop(centroid, area))
        {
            return false;
        }

        currentWraps++;
        nextWrapAllowedTime = Time.time + duplicateLoopCooldown;
        lastCountedLoopCentroid = centroid;
        lastCountedLoopArea = area;
        hasLastCountedLoop = true;

        if (Type == ButtonType.Shield && currentWraps == 1 && depletedShieldSprite != null)
        {
            SpriteRenderer spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer != null)
            {
                spriteRenderer.sprite = depletedShieldSprite;
            }
        }

        OnWrapCounted?.Invoke(currentWraps);
        return currentWraps >= wrapsRequired;
    }

    private bool IsDuplicateOfLastCountedLoop(Vector2 centroid, float area)
    {
        if (!hasLastCountedLoop)
        {
            return false;
        }

        float areaDelta = Mathf.Abs(area - lastCountedLoopArea);
        float areaTolerance = Mathf.Max(0.35f, Mathf.Abs(lastCountedLoopArea) * 0.35f);
        return (centroid - lastCountedLoopCentroid).sqrMagnitude <= 0.75f * 0.75f &&
               areaDelta <= areaTolerance;
    }

    private float GetButtonRadius()
    {
        CircleCollider2D circle = GetComponent<CircleCollider2D>();
        if (circle != null)
        {
            Vector3 scale = transform.lossyScale;
            return circle.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        }

        SpriteRenderer spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer != null && spriteRenderer.sprite != null)
        {
            Vector3 extents = spriteRenderer.bounds.extents;
            return Mathf.Max(extents.x, extents.y);
        }

        return 0.2f;
    }

    private static void GetLoopSignature(IReadOnlyList<Vector2> polygon, out Vector2 centroid, out float area)
    {
        centroid = Vector2.zero;
        area = 0f;
        int count = polygon.Count;
        if (count == 0)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            Vector2 current = polygon[i];
            Vector2 next = polygon[(i + 1) % count];
            float cross = current.x * next.y - next.x * current.y;
            area += cross;
            centroid += (current + next) * cross;
        }

        area *= 0.5f;
        if (Mathf.Abs(area) > 0.000001f)
        {
            centroid /= (6f * area);
        }
        else
        {
            for (int i = 0; i < count; i++)
            {
                centroid += polygon[i];
            }

            centroid /= count;
        }

        area = Mathf.Abs(area);
    }

    private static bool IsEnclosedByLoop(Vector2 point, IReadOnlyList<Vector2> polygon, float buffer)
    {
        if (IsPointInsidePolygon(point, polygon))
        {
            return true;
        }

        // Buffer zone: close enough to the loop edge still counts as circled.
        return buffer > 0f && DistanceToPolygonEdge(point, polygon) <= buffer;
    }

    private static bool IsPointInsidePolygon(Vector2 point, IReadOnlyList<Vector2> polygon)
    {
        // Even-odd ray cast.
        bool inside = false;
        int count = polygon.Count;
        for (int i = 0, j = count - 1; i < count; j = i++)
        {
            Vector2 a = polygon[i];
            Vector2 b = polygon[j];
            bool crosses =
                ((a.y > point.y) != (b.y > point.y)) &&
                (point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y + Mathf.Epsilon) + a.x);
            if (crosses)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static float DistanceToPolygonEdge(Vector2 point, IReadOnlyList<Vector2> polygon)
    {
        float best = float.MaxValue;
        int count = polygon.Count;
        for (int i = 0; i < count; i++)
        {
            Vector2 a = polygon[i];
            Vector2 b = polygon[(i + 1) % count];
            best = Mathf.Min(best, DistanceToSegment(point, a, b));
        }

        return best;
    }

    private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSq = ab.sqrMagnitude;
        if (lengthSq <= Mathf.Epsilon)
        {
            return Vector2.Distance(point, a);
        }

        float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / lengthSq);
        Vector2 closest = a + ab * t;
        return Vector2.Distance(point, closest);
    }
}
