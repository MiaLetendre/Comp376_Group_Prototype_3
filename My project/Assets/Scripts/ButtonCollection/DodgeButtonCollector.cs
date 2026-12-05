using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class DodgeButtonCollector : StrikeButtonCollector
{
    [SerializeField] private float detectionRadius = 3.5f;
    [SerializeField] private float fleeSpeed = 4.5f;
    [SerializeField] private float wanderSpeed = 1.2f;
    [SerializeField] private float wanderChangeInterval = 1.1f;
    [Header("Fuse")]
    [SerializeField, Min(0.1f)] private float fuseDuration = 5f;

    private Camera cam;
    private Vector2 wanderDirection;
    private float nextWanderTime;
    private SpriteRenderer spriteRenderer;
    private Color baseColor = Color.white;
    private float bodyRadius = 0.35f;
    private float fuseRemaining;
    private bool exploded;

    protected override void OnButtonSpawned()
    {
        cam = Camera.main;
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer != null)
        {
            baseColor = spriteRenderer.color;
        }

        bodyRadius = EstimateBodyRadius();
        fuseRemaining = fuseDuration;
        exploded = false;
        PickNewWanderDirection();
    }

    protected override void OnButtonUpdate()
    {
        if (exploded)
        {
            return;
        }

        UpdateFuse();

        if (Needle == null || cam == null)
        {
            return;
        }

        Vector2 position = transform.position;
        Vector2 needlePosition = Needle.position;
        float distance = Vector2.Distance(position, needlePosition);

        Vector2 velocity;
        if (distance < detectionRadius && distance > 0.001f)
        {
            velocity = (position - needlePosition).normalized * fleeSpeed;
            velocity.y *= 0.35f;
        }
        else
        {
            if (Time.time >= nextWanderTime)
            {
                PickNewWanderDirection();
            }

            velocity = wanderDirection * wanderSpeed;
            velocity.y *= 0.35f;
        }

        Vector2 desired = position + velocity * Time.deltaTime;
        desired = MoveAvoidingWalls(position, desired);
        desired = ClampToVisiblePlayArea(desired);

        // If we hit a screen edge, bounce wander away from it so they don't stick off-screen.
        if (Mathf.Abs(desired.x - position.x) < 0.0001f && Mathf.Abs(velocity.x) > 0.01f)
        {
            wanderDirection.x = -Mathf.Sign(velocity.x);
        }

        if (Mathf.Abs(desired.y - position.y) < 0.0001f && Mathf.Abs(velocity.y) > 0.01f)
        {
            wanderDirection.y = -Mathf.Sign(velocity.y);
        }

        if (wanderDirection.sqrMagnitude > 0.0001f)
        {
            wanderDirection.Normalize();
        }

        transform.position = new Vector3(desired.x, desired.y, transform.position.z);
    }

    private Vector2 ClampToVisiblePlayArea(Vector2 position)
    {
        float pad = bodyRadius + 0.2f;
        float centerX = PlayBounds.GetCenterX(cam);
        float halfWidth = Mathf.Max(0.5f, PlayBounds.GetHalfWidth(cam) - pad);
        float camY = cam.transform.position.y;
        float halfHeight = Mathf.Max(0.5f, cam.orthographicSize - pad);

        position.x = Mathf.Clamp(position.x, centerX - halfWidth, centerX + halfWidth);
        // Keep them on-camera so they can't flee above/below into uncatchable space.
        position.y = Mathf.Clamp(position.y, camY - halfHeight, camY + halfHeight);
        return position;
    }

    private void UpdateFuse()
    {
        fuseRemaining -= Time.deltaTime;
        float progress = 1f - Mathf.Clamp01(fuseRemaining / fuseDuration);

        // Slow, prominent dark <-> light pulse (not a fast alpha flicker).
        float pulsesPerSecond = Mathf.Lerp(0.55f, 1.1f, progress);
        float pulse = (Mathf.Sin(Time.time * pulsesPerSecond * Mathf.PI * 2f) + 1f) * 0.5f;
        if (spriteRenderer != null)
        {
            Color dark = baseColor * 0.35f;
            dark.a = baseColor.a;
            Color light = Color.Lerp(baseColor, Color.white, 0.65f);
            light.a = baseColor.a;
            spriteRenderer.color = Color.Lerp(dark, light, pulse);
        }

        if (fuseRemaining <= 0f)
        {
            Explode();
        }
    }

    private float EstimateBodyRadius()
    {
        if (spriteRenderer != null && spriteRenderer.sprite != null)
        {
            Vector3 extents = spriteRenderer.bounds.extents;
            return Mathf.Max(extents.x, extents.y) * 0.85f;
        }

        CircleCollider2D circle = GetComponent<CircleCollider2D>();
        if (circle != null)
        {
            Vector3 scale = transform.lossyScale;
            return circle.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        }

        return 0.35f;
    }

    private Vector2 MoveAvoidingWalls(Vector2 from, Vector2 to)
    {
        Vector2 resolved = from;
        Vector2 tryX = new Vector2(to.x, from.y);
        if (!OverlapsWall(tryX, bodyRadius))
        {
            resolved.x = tryX.x;
        }

        Vector2 tryY = new Vector2(resolved.x, to.y);
        if (!OverlapsWall(tryY, bodyRadius))
        {
            resolved.y = tryY.y;
        }

        if (OverlapsWall(resolved, bodyRadius))
        {
            resolved = PushOutOfWalls(resolved, bodyRadius);
        }

        return resolved;
    }

    // Reused query results so wall checks do not allocate every frame.
    private static readonly List<Collider2D> OverlapResults = new List<Collider2D>();
    private static readonly ContactFilter2D OverlapFilter = ContactFilter2D.noFilter;

    private static bool OverlapsWall(Vector2 position, float radius)
    {
        int count = Physics2D.OverlapCircle(position, radius, OverlapFilter, OverlapResults);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = OverlapResults[i];
            if (hit != null && hit.TryGetComponent(out Wall _))
            {
                return true;
            }
        }

        return false;
    }

    private static Vector2 PushOutOfWalls(Vector2 position, float radius)
    {
        int count = Physics2D.OverlapCircle(position, radius, OverlapFilter, OverlapResults);
        Vector2 result = position;
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = OverlapResults[i];
            if (hit == null || !hit.TryGetComponent(out Wall _))
            {
                continue;
            }

            Vector2 closest = hit.ClosestPoint(result);
            Vector2 away = result - closest;
            if (away.sqrMagnitude < 0.0001f)
            {
                away = result - (Vector2)hit.bounds.center;
                if (away.sqrMagnitude < 0.0001f)
                {
                    away = Vector2.up;
                }
            }

            result = closest + away.normalized * (radius + 0.05f);
        }

        return result;
    }

    private void Explode()
    {
        if (exploded)
        {
            return;
        }

        exploded = true;

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayDynamiteExplodeSound();
        }

        if (NeedleManager != null)
        {
            NeedleManager.DamageNeedle(1, Vector2.zero);
            NeedleManager.NotifyExplosion(transform.position);
            NeedleManager.DespawnButton(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void PickNewWanderDirection()
    {
        float angle = Random.Range(0f, Mathf.PI * 2f);
        wanderDirection = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        nextWanderTime = Time.time + wanderChangeInterval;
    }
}
