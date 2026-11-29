using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Base class for every playable level. Owns button/obstacle spawning (formerly ButtonDrop)
/// and exposes hooks so each level can define its own gameplay style and win/fail rules.
/// Level objects live in the scene (inactive) and are started by <see cref="LevelManager"/>.
/// </summary>
[DisallowMultipleComponent]
public abstract class Level : MonoBehaviour
{
    [Header("Info")]
    [SerializeField] private string displayName = "Level";
    [SerializeField, TextArea] private string description;

    [Header("Scene References")]
    [SerializeField] protected NeedleManager needleManager;
    [SerializeField] protected ButtonManager buttonManager;
    [SerializeField] protected Camera cam;
    [SerializeField, Tooltip("Parent for spawned obstacles.")]
    private Transform contentRoot;

    [Header("Button Pool")]
    [SerializeField, Tooltip("Button prefabs this level may spawn.")]
    private List<ButtonCollector> buttonPool = new List<ButtonCollector>();
    [SerializeField, Tooltip("Random gravity multiplier range applied to each spawned button.")]
    private Vector2 buttonGravityRange = new Vector2(0.5f, 1.5f);

    [Header("Difficulty Ramp")]
    [SerializeField, Min(0f), Tooltip("Seconds to go from easy to hard values. 0 = start at hard.")]
    private float rampDuration = 400f;
    [SerializeField] private float baseScrollSpeed = 1f;
    [SerializeField] private float maxScrollSpeed = 6f;

    [Header("Buttons")]
    [SerializeField, Min(0)] private int easyActiveButtons = 1;
    [SerializeField, Min(0)] private int hardActiveButtons = 11;
    [SerializeField] private float minButtonGap = 1.05f;
    [SerializeField] private float easyButtonGap = 2.4f;
    [SerializeField] private float hardButtonGap = 1.05f;
    [SerializeField] private float easyButtonJitter = 1.4f;
    [SerializeField] private float hardButtonJitter = 0.65f;
    [SerializeField, Range(0f, 1f)] private float easyPairChance = 0.25f;
    [SerializeField, Range(0f, 1f)] private float hardPairChance = 0.42f;
    [SerializeField] private float minLaneWidth = 3.5f;

    [Header("Obstacles")]
    [SerializeField] private bool spawnObstacles = true;
    [SerializeField, Tooltip("Obstacle prefabs. Each must have a Wall component.")]
    private GameObject[] obstaclePrefabs;
    [SerializeField] private float spawnAheadDistance = 12f;
    [SerializeField] private float minWallGap = 1.15f;
    [SerializeField] private float easyWallGap = 3.8f;
    [SerializeField] private float hardWallGap = 1.35f;
    [SerializeField] private float wallGapJitter = 1.5f;
    [SerializeField] private Vector2 obstacleGravityRange = new Vector2(0.5f, 1.5f);

    [Header("Cleanup")]
    [SerializeField] private float despawnBehindDistance = 10.5f;

    private const float SpeedNoiseFrequency = 0.12f;
    private const float LaneNoiseFrequency = 0.05f;
    private const float MinSpeedWobble = 0.85f;
    private const float MaxSpeedWobble = 1.15f;
    private const float ButtonSpawnLead = 1.5f;
    private const float ButtonSpawnLeadSpeedFactor = 0.55f;
    private const float ButtonClearance = 0.6f;
    private const int MaxButtonGroupsPerFrame = 3;

    private readonly List<GameObject> spawnedWalls = new List<GameObject>();
    private float nextObstacleSpawnTime;
    private bool obstacleConfigErrorLogged;

    public string DisplayName => displayName;
    public string Description => description;
    public float ElapsedTime { get; private set; }
    public bool IsRunning { get; private set; }

    /// <summary>True once the level's win condition is met.</summary>
    public abstract bool IsComplete();

    /// <summary>True if the level's own fail condition is met (needle death is handled separately).</summary>
    public virtual bool IsFailed() => false;

    /// <summary>Short HUD text describing progress toward the objective.</summary>
    public abstract string GetObjectiveText();

    /// <summary>Called every running frame before spawning. Override for level-specific behaviour.</summary>
    protected virtual void OnTick() { }

    /// <summary>0 = easy, 1 = hard. Default is a smooth ramp over <see cref="rampDuration"/>.</summary>
    protected virtual float Difficulty()
    {
        float t = rampDuration <= 0.01f ? 1f : Mathf.Clamp01(ElapsedTime / rampDuration);
        return Mathf.SmoothStep(0f, 1f, t);
    }

    public void Begin()
    {
        ElapsedTime = 0f;
        nextObstacleSpawnTime = 0f;
        spawnedWalls.Clear();
        IsRunning = true;
        OnBegin();
    }

    public void Stop()
    {
        IsRunning = false;
    }

    protected virtual void OnBegin() { }

    private void Update()
    {
        if (!IsRunning || needleManager == null || buttonManager == null || cam == null) return;
        // GameUIController disables the needle manager while a page (pause/tutorial) is open.
        if (!needleManager.isActiveAndEnabled || !needleManager.IsNeedleAlive()) return;

        ElapsedTime += Time.deltaTime;

        OnTick();
        if (spawnObstacles) TrySpawnObstacle();
        TrySpawnButtons();
        CleanupBehindCamera();
    }

    protected float ScrollSpeed()
    {
        float noise = Mathf.PerlinNoise(ElapsedTime * SpeedNoiseFrequency, 0.37f);
        float wobble = Mathf.Lerp(MinSpeedWobble, MaxSpeedWobble, noise);
        return Mathf.Lerp(baseScrollSpeed, maxScrollSpeed, Difficulty()) * wobble;
    }

    protected float HalfPlayWidth()
    {
        // Stay inside the green board, with a small edge pad from PlayBounds.
        return PlayBounds.GetHalfWidth(cam);
    }

    protected float ViewTop()
    {
        return cam.transform.position.y + cam.orthographicSize;
    }

    private float EffectiveButtonSpawnLead()
    {
        // Keep buttons just above the top edge even at high speeds.
        return Mathf.Max(ButtonSpawnLead, ScrollSpeed() * ButtonSpawnLeadSpeedFactor + ButtonSpawnLead);
    }

    protected void GetOpenLane(float difficulty, out float openLeft, out float openRight)
    {
        float halfW = HalfPlayWidth();
        float minHalf = Mathf.Min(minLaneWidth * 0.5f, halfW);
        float laneHalf = Mathf.Lerp(halfW * 0.9f, minHalf, difficulty);
        float maxCenter = Mathf.Max(0f, halfW - laneHalf);
        float noise = Mathf.PerlinNoise(ElapsedTime * LaneNoiseFrequency + 20f, 8.2f);
        float center = Mathf.Lerp(-maxCenter, maxCenter, noise);
        openLeft = center - laneHalf;
        openRight = center + laneHalf;
    }

    protected int TargetActiveButtons(float difficulty)
    {
        return Mathf.RoundToInt(Mathf.Lerp(easyActiveButtons, hardActiveButtons, difficulty));
    }

    private void TrySpawnButtons()
    {
        if (buttonPool == null || buttonPool.Count == 0) return;

        float difficulty = Difficulty();
        int target = TargetActiveButtons(difficulty);

        int spawnedThisFrame = 0;
        while (buttonManager.ActiveButtonCount < target && spawnedThisFrame < MaxButtonGroupsPerFrame)
        {
            int room = target - buttonManager.ActiveButtonCount;
            if (!TrySpawnButtonGroup(difficulty, room)) break;
            spawnedThisFrame++;
        }
    }

    private bool TrySpawnButtonGroup(float difficulty, int room)
    {
        if (room <= 0) return false;

        float minSpawnY = ViewTop() + EffectiveButtonSpawnLead();
        float gap = Mathf.Lerp(easyButtonGap, hardButtonGap, difficulty);
        gap += Random.Range(0f, Mathf.Lerp(easyButtonJitter, hardButtonJitter, difficulty));

        GetOpenLane(difficulty, out float openLeft, out float openRight);
        // Always place at/above the top of the screen, never into the visible middle.
        float y = minSpawnY + Random.Range(0f, Mathf.Max(minButtonGap, gap));
        if (!TryPickButtonX(openLeft, openRight, y, false, 0f, out float x))
        {
            return false;
        }

        SpawnButtonAt(x, y);

        float pairChance = Mathf.Lerp(easyPairChance, hardPairChance, difficulty);
        if (room >= 2 && Random.value < pairChance)
        {
            float pairY = y + Random.Range(-0.15f, 0.15f);
            if (TryPickButtonX(openLeft, openRight, pairY, true, x, out float pairX))
            {
                SpawnButtonAt(pairX, pairY);
            }
        }

        return true;
    }

    private void SpawnButtonAt(float offsetX, float y)
    {
        Vector2 spawnPos = new Vector2(cam.transform.position.x + offsetX, y);
        buttonManager.SpawnRandomButton(spawnPos, buttonPool, buttonGravityRange);
    }

    private bool TryPickButtonX(float openLeft, float openRight, float y, bool avoidOther, float avoidOffsetX, out float offsetX)
    {
        const float pad = 0.4f;
        float left = openLeft + pad;
        float right = openRight - pad;
        if (right - left < 0.5f)
        {
            left = openLeft;
            right = openRight;
        }

        float camX = cam.transform.position.x;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            float candidate = Random.Range(left, right);
            if (avoidOther && Mathf.Abs(candidate - avoidOffsetX) < 1.6f)
            {
                continue;
            }

            if (!OverlapsWall(new Vector2(camX + candidate, y), ButtonClearance))
            {
                offsetX = candidate;
                return true;
            }
        }

        offsetX = 0f;
        return false;
    }

    private void TrySpawnObstacle()
    {
        if (ElapsedTime < nextObstacleSpawnTime) return;

        GameObject obstaclePrefab = PickObstaclePrefab();
        if (obstaclePrefab == null)
        {
            LogObstacleConfigError($"No valid obstacle prefabs are configured on level '{displayName}'.");
            return;
        }

        float gap = Mathf.Lerp(easyWallGap, hardWallGap, Difficulty());
        gap += Random.Range(0f, wallGapJitter);
        nextObstacleSpawnTime = ElapsedTime + Mathf.Max(minWallGap, gap) / Mathf.Max(ScrollSpeed(), 0.1f);

        Quaternion rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        int randomXPos = Random.Range(-4, 4);
        Vector3 spawnPosition = new Vector3(
            cam.transform.position.x + randomXPos,
            ViewTop() + spawnAheadDistance,
            0f);
        GameObject obstacle = Instantiate(obstaclePrefab, spawnPosition, rotation, contentRoot);

        Rigidbody2D body = obstacle.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.gravityScale *= Random.Range(obstacleGravityRange.x, obstacleGravityRange.y);
        }

        // Shift up so the obstacle's bottom edge sits at the spawn line.
        Collider2D obstacleCollider = obstacle.GetComponentInChildren<Collider2D>();
        if (obstacleCollider != null)
        {
            Vector3 position = obstacle.transform.position;
            position.y += spawnPosition.y - obstacleCollider.bounds.min.y;
            obstacle.transform.position = position;
        }

        Wall wall = obstacle.GetComponent<Wall>();
        if (wall != null)
        {
            wall.Initialize(needleManager);
        }
        else
        {
            LogObstacleConfigError($"Obstacle prefab '{obstaclePrefab.name}' is missing a Wall component.");
        }

        spawnedWalls.Add(obstacle);
    }

    private GameObject PickObstaclePrefab()
    {
        if (obstaclePrefabs == null || obstaclePrefabs.Length == 0) return null;

        int startIndex = Random.Range(0, obstaclePrefabs.Length);
        for (int i = 0; i < obstaclePrefabs.Length; i++)
        {
            GameObject candidate = obstaclePrefabs[(startIndex + i) % obstaclePrefabs.Length];
            if (candidate != null) return candidate;
        }

        return null;
    }

    private void LogObstacleConfigError(string message)
    {
        if (obstacleConfigErrorLogged) return;

        Debug.LogError(message, this);
        obstacleConfigErrorLogged = true;
    }

    private bool OverlapsWall(Vector2 worldPos, float padding)
    {
        for (int i = 0; i < spawnedWalls.Count; i++)
        {
            GameObject wall = spawnedWalls[i];
            if (wall == null) continue;

            Collider2D wallCollider = wall.GetComponentInChildren<Collider2D>();
            Vector2 center = wallCollider != null ? wallCollider.bounds.center : (Vector2)wall.transform.position;
            Vector2 half = wallCollider != null
                ? wallCollider.bounds.extents + Vector3.one * padding
                : (Vector2)wall.transform.localScale * 0.5f + Vector2.one * padding;
            Vector2 delta = worldPos - center;
            if (Mathf.Abs(delta.x) <= half.x && Mathf.Abs(delta.y) <= half.y)
            {
                return true;
            }
        }

        return false;
    }

    private void CleanupBehindCamera()
    {
        float cutoff = cam.transform.position.y - cam.orthographicSize - despawnBehindDistance;
        buttonManager.DespawnButtonsBelow(cutoff);

        for (int i = spawnedWalls.Count - 1; i >= 0; i--)
        {
            GameObject wall = spawnedWalls[i];
            if (wall == null)
            {
                spawnedWalls.RemoveAt(i);
                continue;
            }

            Collider2D wallCollider = wall.GetComponentInChildren<Collider2D>();
            float bottom = wallCollider != null
                ? wallCollider.bounds.min.y
                : wall.transform.position.y - wall.transform.localScale.y * 0.5f;
            if (bottom < cutoff)
            {
                Destroy(wall);
                spawnedWalls.RemoveAt(i);
            }
        }
    }

    protected static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return $"{total / 60}:{total % 60:00}";
    }
}
