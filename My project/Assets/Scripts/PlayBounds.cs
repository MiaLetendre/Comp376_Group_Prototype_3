using UnityEngine;

/// <summary>
/// Shared horizontal play-area limits based on the 16:9 reference view.
/// The width is derived from the camera's orthographic size at a fixed 16:9 aspect,
/// so spawning covers the full designed screen regardless of the actual window shape.
/// </summary>
public static class PlayBounds
{
    private const float EdgePadding = 0.4f;
    private const float ReferenceAspect = 16f / 9f;

    public static float GetHalfWidth(Camera cam)
    {
        if (cam == null)
        {
            return 4f;
        }

        return Mathf.Max(1.5f, cam.orthographicSize * ReferenceAspect - EdgePadding);
    }

    public static float GetCenterX(Camera cam)
    {
        return cam != null ? cam.transform.position.x : 0f;
    }

    public static float ClampX(float worldX, Camera cam)
    {
        float half = GetHalfWidth(cam);
        float centerX = GetCenterX(cam);
        return Mathf.Clamp(worldX, centerX - half, centerX + half);
    }
}
