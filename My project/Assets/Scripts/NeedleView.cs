using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class NeedleView : MonoBehaviour
{
    private const string TipGlowChildName = "NeedleTipGlow";
    private const int NeedleTextureWidth = 32;
    private const int NeedleTextureHeight = 128;
    private const int GlowTextureSize = 48;

    [Header("Sewing Visuals")]
    [SerializeField] private LineRenderer lineRenderer;
    [SerializeField] private Transform sewingPoint;
    [SerializeField, Min(2), Tooltip("Number of rope points. Total length ≈ (Tail Nodes - 1) × Tail Segment Length.")]
    private int tailNodes = 90;
    [SerializeField, Min(0.01f), Tooltip("Spacing between rope points. Raise this to make the thread look longer on screen.")]
    private float tailSegmentLength = 0.21f;
    [SerializeField] private float tailSegmentWidth = 0.01f;
    [SerializeField] private float threadGravity = 5f;
    [SerializeField] private Transform needleSprite;
    [SerializeField, Tooltip("Optional needle art. If empty, uses the Image sprite or a generated thin needle.")]
    private Sprite needleArt;
    [SerializeField, Min(1f), Tooltip("Display width of the thin needle.")]
    private float needleWidth = 14f;
    [SerializeField, Min(1f), Tooltip("Display length of the thin needle.")]
    private float needleLength = 78f;
    [SerializeField, Tooltip("Fixed tilt in degrees. Tip stays on the cursor; the needle does not rotate with movement.")]
    private float fixedNeedleAngle = -28f;
    [SerializeField] private Color needleColor = new Color(0.86f, 0.88f, 0.92f, 1f);
    [SerializeField] private Color tipGlowColor = new Color(0.95f, 0.82f, 0.62f, 0.28f);
    [SerializeField, Min(4), Tooltip("Ignore the nearest thread segments when detecting a closed loop.")]
    private int loopDetectionSkipSegments = 8;
    [SerializeField, Min(0.01f), Tooltip("Minimum closed-loop area required to count as a circle.")]
    private float minimumLoopArea = 0.12f;

    private static Sprite sharedThinNeedleSprite;
    private static Sprite sharedTipGlowSprite;

    private Vector2[] threadNodes;
    private Vector2 lastEyeWorldPosition;
    private bool hasLastEyeWorldPosition;
    private Image stitchCoreImage;
    private Image stitchHaloImage;
    private Color coreBaseColor = Color.white;
    private Color haloBaseColor = Color.white;
    private bool stitchVisualsReady;

    public void Initialize()
    {
        hasLastEyeWorldPosition = false;
        SetupNeedleVisuals();

        Vector2 initialTip = Vector2.zero;
        if (Mouse.current != null && Camera.main != null)
        {
            initialTip = GetMouseWorldPosition(Mouse.current.position.ReadValue());
        }

        PositionNeedleAt(initialTip);
        Vector2 initialEye = GetNeedleEyePosition();
        EnsureThreadNodeCount(initialEye);

        lastEyeWorldPosition = initialEye;
        hasLastEyeWorldPosition = true;

        if (lineRenderer == null)
        {
            lineRenderer = GetComponent<LineRenderer>();
            if (lineRenderer == null)
            {
                lineRenderer = gameObject.AddComponent<LineRenderer>();
            }
        }

        lineRenderer.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 1f);
        lineRenderer.startWidth = tailSegmentWidth;
        lineRenderer.endWidth = tailSegmentWidth;
        RenderThread();
    }

    public void UpdateView(Vector3 mouseScreenPosition, float deltaTime)
    {
        Vector2 tipWorldPosition = GetMouseWorldPosition(mouseScreenPosition);
        PositionNeedleAt(tipWorldPosition);
        EnsureThreadNodeCount(GetNeedleEyePosition());
        UpdateThreadNodesAlongPath(GetNeedleEyePosition(), deltaTime);
        RenderThread();
    }

    private void EnsureThreadNodeCount(Vector2 fillPosition)
    {
        int requested = Mathf.Max(2, tailNodes);
        if (threadNodes != null && threadNodes.Length == requested)
        {
            return;
        }

        Vector2[] resized = new Vector2[requested];
        int copyCount = threadNodes != null ? Mathf.Min(threadNodes.Length, requested) : 0;
        for (int i = 0; i < copyCount; i++)
        {
            resized[i] = threadNodes[i];
        }

        for (int i = copyCount; i < requested; i++)
        {
            resized[i] = copyCount > 0 ? threadNodes[copyCount - 1] : fillPosition;
        }

        threadNodes = resized;
        if (lineRenderer != null)
        {
            lineRenderer.positionCount = threadNodes.Length;
        }
    }

    public Vector2 GetMouseWorldPosition(Vector3 mouseScreenPosition)
    {
        float zDistance = Mathf.Abs(Camera.main.transform.position.z);
        Vector3 mouseWorldPosition = Camera.main.ScreenToWorldPoint(
            new Vector3(mouseScreenPosition.x, mouseScreenPosition.y, zDistance));
        return new Vector2(mouseWorldPosition.x, mouseWorldPosition.y);
    }

    public Vector2 GetThreadNodePosition(int index)
    {
        return threadNodes[index];
    }

    public int ThreadNodeCount => threadNodes != null ? threadNodes.Length : 0;

    public Transform GetNeedleTransform()
    {
        return needleSprite;
    }

    public Vector2 GetNeedleHeadPosition()
    {
        if (needleSprite == null)
        {
            return Vector2.zero;
        }

        return needleSprite.position;
    }

    public Vector2 GetNeedleEyePosition()
    {
        if (needleSprite == null)
        {
            return Vector2.zero;
        }

        if (needleSprite is RectTransform rect)
        {
            // Pivot is on the tip (top). The eye sits at the bottom of the sprite.
            return needleSprite.TransformPoint(new Vector3(0f, -rect.rect.height, 0f));
        }

        return needleSprite.position;
    }

    /// <summary>
    /// If the eye movement just crossed an older part of the thread, builds that closed loop polygon.
    /// </summary>
    public bool TryExtractClosedThreadLoop(
        Vector2 previousEyePosition,
        Vector2 currentEyePosition,
        List<Vector2> loopBuffer)
    {
        if (loopBuffer == null || threadNodes == null)
        {
            return false;
        }

        loopBuffer.Clear();
        int skip = Mathf.Max(4, loopDetectionSkipSegments);
        if (threadNodes.Length <= skip + 1)
        {
            return false;
        }

        Vector2 eyeMove = currentEyePosition - previousEyePosition;
        if (eyeMove.sqrMagnitude <= 0.00000001f)
        {
            return false;
        }

        for (int i = skip; i < threadNodes.Length; i++)
        {
            Vector2 segmentStart = threadNodes[i - 1];
            Vector2 segmentEnd = threadNodes[i];
            if (!TrySegmentIntersection(
                    previousEyePosition,
                    currentEyePosition,
                    segmentStart,
                    segmentEnd,
                    out Vector2 hit))
            {
                continue;
            }

            // Closed stitch: from the eye along the thread to the crossing point.
            loopBuffer.Add(threadNodes[0]);
            for (int nodeIndex = 1; nodeIndex <= i - 1; nodeIndex++)
            {
                loopBuffer.Add(threadNodes[nodeIndex]);
            }

            loopBuffer.Add(hit);
            if (loopBuffer.Count >= 3 && Mathf.Abs(PolygonArea(loopBuffer)) >= minimumLoopArea)
            {
                return true;
            }

            loopBuffer.Clear();
        }

        return false;
    }

    private static bool TrySegmentIntersection(
        Vector2 a0,
        Vector2 a1,
        Vector2 b0,
        Vector2 b1,
        out Vector2 intersection)
    {
        Vector2 a = a1 - a0;
        Vector2 b = b1 - b0;
        float denominator = a.x * b.y - a.y * b.x;
        if (Mathf.Abs(denominator) < 0.000001f)
        {
            intersection = Vector2.zero;
            return false;
        }

        Vector2 offset = b0 - a0;
        float t = (offset.x * b.y - offset.y * b.x) / denominator;
        float u = (offset.x * a.y - offset.y * a.x) / denominator;
        if (t < 0f || t > 1f || u < 0f || u > 1f)
        {
            intersection = Vector2.zero;
            return false;
        }

        intersection = a0 + a * t;
        return true;
    }

    private static float PolygonArea(IReadOnlyList<Vector2> points)
    {
        float area = 0f;
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 current = points[i];
            Vector2 next = points[(i + 1) % points.Count];
            area += current.x * next.y - next.x * current.y;
        }

        return area * 0.5f;
    }

    public void SynchronizeNeedlePosition()
    {
        if (needleSprite == null)
        {
            return;
        }

        Vector2 tip = GetNeedleHeadPosition();
        if (sewingPoint != null && sewingPoint != needleSprite)
        {
            sewingPoint.position = tip;
        }

        if (threadNodes != null && threadNodes.Length > 0)
        {
            Vector2 eye = GetNeedleEyePosition();
            threadNodes[0] = eye;
            lastEyeWorldPosition = eye;
            hasLastEyeWorldPosition = true;
            RenderThread();
        }
    }

    public void SetDamageFlashActive(bool active)
    {
        EnsureNeedleVisualsCached();
        if (!active)
        {
            ApplyNeedleColors(coreBaseColor, haloBaseColor);
            return;
        }

        float pulse = (Mathf.Sin(Time.unscaledTime * 28f) + 1f) * 0.5f;
        float alpha = Mathf.Lerp(0.2f, 1f, pulse);

        Color coreFlash = coreBaseColor;
        coreFlash.a = coreBaseColor.a * alpha;
        Color haloFlash = haloBaseColor;
        haloFlash.a = haloBaseColor.a * alpha;
        ApplyNeedleColors(coreFlash, haloFlash);
    }

    private void SetupNeedleVisuals()
    {
        if (needleSprite == null)
        {
            stitchVisualsReady = false;
            return;
        }

        stitchCoreImage = needleSprite.GetComponent<Image>();
        if (stitchCoreImage == null)
        {
            stitchCoreImage = needleSprite.gameObject.AddComponent<Image>();
        }

        Sprite bodySprite = ResolveNeedleBodySprite(stitchCoreImage.sprite);
        stitchCoreImage.sprite = bodySprite;
        stitchCoreImage.type = Image.Type.Simple;
        stitchCoreImage.preserveAspect = true;
        stitchCoreImage.raycastTarget = false;
        stitchCoreImage.color = needleColor;
        coreBaseColor = needleColor;

        needleSprite.localScale = Vector3.one;
        needleSprite.localRotation = Quaternion.Euler(0f, 0f, fixedNeedleAngle);
        if (needleSprite is RectTransform coreRect)
        {
            coreRect.anchorMin = new Vector2(0.5f, 0.5f);
            coreRect.anchorMax = new Vector2(0.5f, 0.5f);
            coreRect.pivot = new Vector2(0.5f, 1f);
            coreRect.sizeDelta = new Vector2(needleWidth, needleLength);
        }

        Transform glowTransform = needleSprite.Find(TipGlowChildName);
        if (glowTransform == null)
        {
            Transform legacyHalo = needleSprite.Find("StitchHalo");
            if (legacyHalo != null)
            {
                Destroy(legacyHalo.gameObject);
            }

            GameObject glowObject = new GameObject(TipGlowChildName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            glowTransform = glowObject.transform;
            glowTransform.SetParent(needleSprite, false);
            glowTransform.SetAsFirstSibling();
        }

        stitchHaloImage = glowTransform.GetComponent<Image>();
        if (stitchHaloImage == null)
        {
            stitchHaloImage = glowTransform.gameObject.AddComponent<Image>();
        }

        stitchHaloImage.sprite = GetOrCreateTipGlowSprite();
        stitchHaloImage.type = Image.Type.Simple;
        stitchHaloImage.preserveAspect = true;
        stitchHaloImage.raycastTarget = false;
        stitchHaloImage.color = tipGlowColor;
        haloBaseColor = tipGlowColor;

        if (glowTransform is RectTransform glowRect)
        {
            float glowSize = needleWidth * 1.6f;
            glowRect.anchorMin = new Vector2(0.5f, 1f);
            glowRect.anchorMax = new Vector2(0.5f, 1f);
            glowRect.pivot = new Vector2(0.5f, 0.5f);
            glowRect.anchoredPosition = Vector2.zero;
            glowRect.localRotation = Quaternion.identity;
            glowRect.localScale = Vector3.one;
            glowRect.sizeDelta = new Vector2(glowSize, glowSize);
        }

        stitchVisualsReady = true;
    }

    private Sprite ResolveNeedleBodySprite(Sprite currentSprite)
    {
        if (needleArt != null)
        {
            return needleArt;
        }

        if (currentSprite != null &&
            currentSprite.name != "StitchPointCircle" &&
            currentSprite.name != "ThinNeedleSprite" &&
            currentSprite.name != "NeedleTipGlow")
        {
            return currentSprite;
        }

        return GetOrCreateThinNeedleSprite();
    }

    private void EnsureNeedleVisualsCached()
    {
        if (stitchVisualsReady || needleSprite == null)
        {
            return;
        }

        SetupNeedleVisuals();
    }

    private void ApplyNeedleColors(Color coreColor, Color haloColor)
    {
        if (stitchCoreImage != null)
        {
            stitchCoreImage.color = coreColor;
        }

        if (stitchHaloImage != null)
        {
            stitchHaloImage.color = haloColor;
        }
    }

    private void PositionNeedleAt(Vector2 worldPosition)
    {
        if (needleSprite == null)
        {
            return;
        }

        needleSprite.position = worldPosition;
        if (sewingPoint != null && sewingPoint != needleSprite)
        {
            sewingPoint.position = worldPosition;
        }
    }

    private static Sprite GetOrCreateThinNeedleSprite()
    {
        if (sharedThinNeedleSprite != null)
        {
            return sharedThinNeedleSprite;
        }

        Texture2D texture = new Texture2D(NeedleTextureWidth, NeedleTextureHeight, TextureFormat.RGBA32, false);
        texture.name = "ThinNeedleSprite";
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;

        Color clear = new Color(0f, 0f, 0f, 0f);
        for (int y = 0; y < NeedleTextureHeight; y++)
        {
            for (int x = 0; x < NeedleTextureWidth; x++)
            {
                texture.SetPixel(x, y, clear);
            }
        }

        float centerX = (NeedleTextureWidth - 1) * 0.5f;
        float tipY = NeedleTextureHeight - 2f;
        float eyeCenterY = NeedleTextureHeight * 0.18f;
        float eyeRadius = NeedleTextureWidth * 0.16f;
        float shaftTopY = tipY - 4f;
        float shaftBottomY = eyeCenterY + eyeRadius + 2f;

        for (int y = 0; y < NeedleTextureHeight; y++)
        {
            for (int x = 0; x < NeedleTextureWidth; x++)
            {
                float dx = x - centerX;
                float fy = y;

                if (fy >= shaftTopY && fy <= tipY)
                {
                    float t = Mathf.InverseLerp(shaftTopY, tipY, fy);
                    float halfWidth = Mathf.Lerp(NeedleTextureWidth * 0.11f, 0.6f, t);
                    if (Mathf.Abs(dx) <= halfWidth)
                    {
                        texture.SetPixel(x, y, Color.white);
                    }
                    continue;
                }

                if (fy >= shaftBottomY && fy <= shaftTopY)
                {
                    float t = Mathf.InverseLerp(shaftBottomY, shaftTopY, fy);
                    float halfWidth = Mathf.Lerp(NeedleTextureWidth * 0.14f, NeedleTextureWidth * 0.11f, t);
                    if (Mathf.Abs(dx) <= halfWidth)
                    {
                        float highlight = 1f - Mathf.Clamp01(Mathf.Abs(dx) / halfWidth);
                        Color metal = Color.Lerp(new Color(0.75f, 0.78f, 0.84f, 1f), Color.white, highlight * 0.65f);
                        texture.SetPixel(x, y, metal);
                    }
                    continue;
                }

                float eyeDx = dx / (eyeRadius * 0.85f);
                float eyeDy = (fy - eyeCenterY) / (eyeRadius * 1.35f);
                float eyeDist = eyeDx * eyeDx + eyeDy * eyeDy;
                if (eyeDist <= 1.05f && eyeDist >= 0.42f)
                {
                    texture.SetPixel(x, y, Color.white);
                }
                else if (fy < shaftBottomY && fy > 1f && Mathf.Abs(dx) <= NeedleTextureWidth * 0.16f)
                {
                    texture.SetPixel(x, y, new Color(0.8f, 0.82f, 0.86f, 1f));
                }
            }
        }

        texture.Apply(false, false);
        sharedThinNeedleSprite = Sprite.Create(
            texture,
            new Rect(0f, 0f, NeedleTextureWidth, NeedleTextureHeight),
            new Vector2(0.5f, 1f),
            100f);
        sharedThinNeedleSprite.name = "ThinNeedleSprite";
        return sharedThinNeedleSprite;
    }

    private static Sprite GetOrCreateTipGlowSprite()
    {
        if (sharedTipGlowSprite != null)
        {
            return sharedTipGlowSprite;
        }

        Texture2D texture = new Texture2D(GlowTextureSize, GlowTextureSize, TextureFormat.RGBA32, false);
        texture.name = "NeedleTipGlow";
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;

        float center = (GlowTextureSize - 1) * 0.5f;
        float radius = center;
        for (int y = 0; y < GlowTextureSize; y++)
        {
            for (int x = 0; x < GlowTextureSize; x++)
            {
                float dx = x - center;
                float dy = y - center;
                float distance = Mathf.Sqrt(dx * dx + dy * dy) / radius;
                float alpha = Mathf.Clamp01(1f - distance);
                alpha *= alpha;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply(false, false);
        sharedTipGlowSprite = Sprite.Create(
            texture,
            new Rect(0f, 0f, GlowTextureSize, GlowTextureSize),
            new Vector2(0.5f, 0.5f),
            100f);
        sharedTipGlowSprite.name = "NeedleTipGlow";
        return sharedTipGlowSprite;
    }

    private void UpdateThreadNodesAlongPath(Vector2 eyeWorldPosition, float deltaTime)
    {
        if (!hasLastEyeWorldPosition)
        {
            ApplyThreadConstraints(eyeWorldPosition, deltaTime);
            lastEyeWorldPosition = eyeWorldPosition;
            hasLastEyeWorldPosition = true;
            return;
        }

        Vector2 eyeMovement = eyeWorldPosition - lastEyeWorldPosition;
        float distance = eyeMovement.magnitude;
        float stepSize = Mathf.Max(0.01f, tailSegmentLength * 0.5f);

        if (distance > stepSize)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(distance / stepSize), 1, 48);
            float stepDeltaTime = deltaTime / steps;
            for (int i = 1; i <= steps; i++)
            {
                Vector2 sampleEye = Vector2.Lerp(lastEyeWorldPosition, eyeWorldPosition, i / (float)steps);
                ApplyThreadConstraints(sampleEye, stepDeltaTime);
            }
        }
        else
        {
            ApplyThreadConstraints(eyeWorldPosition, deltaTime);
        }

        lastEyeWorldPosition = eyeWorldPosition;
        hasLastEyeWorldPosition = true;
    }

    private void ApplyThreadConstraints(Vector2 headNodePosition, float deltaTime)
    {
        threadNodes[0] = headNodePosition;
        float gravityOffset = threadGravity * deltaTime;

        for (int i = 1; i < threadNodes.Length; i++)
        {
            threadNodes[i].y -= gravityOffset;

            float nodeAngle = Mathf.Atan2(
                threadNodes[i - 1].y - threadNodes[i].y,
                threadNodes[i - 1].x - threadNodes[i].x);
            threadNodes[i] = new Vector2(
                threadNodes[i - 1].x - Mathf.Cos(nodeAngle) * tailSegmentLength,
                threadNodes[i - 1].y - Mathf.Sin(nodeAngle) * tailSegmentLength);
        }
    }

    private void RenderThread()
    {
        if (lineRenderer == null || threadNodes == null || threadNodes.Length == 0)
        {
            return;
        }

        // SetPositions ignores extra points if positionCount is stale — keep them matched.
        if (lineRenderer.positionCount != threadNodes.Length)
        {
            lineRenderer.positionCount = threadNodes.Length;
        }

        lineRenderer.startWidth = tailSegmentWidth;
        lineRenderer.endWidth = tailSegmentWidth;

        Vector3[] linePositions = new Vector3[threadNodes.Length];
        for (int i = 0; i < threadNodes.Length; i++)
        {
            linePositions[i] = new Vector3(threadNodes[i].x, threadNodes[i].y, 0f);
        }
        lineRenderer.SetPositions(linePositions);
    }
}
