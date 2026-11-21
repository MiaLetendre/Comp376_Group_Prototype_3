using UnityEngine;

/// <summary>
/// Shared horizontal play-area limits based on the green board background.
/// </summary>
public static class PlayBounds
{
    private const float EdgePadding = 0.4f;
    private static SpriteRenderer cachedBoard;

    public static float GetHalfWidth(Camera cam)
    {
        SpriteRenderer board = GetBoard();
        if (board != null)
        {
            return Mathf.Max(1.5f, board.bounds.extents.x - EdgePadding);
        }

        if (cam == null)
        {
            return 4f;
        }

        return Mathf.Max(2f, cam.orthographicSize * cam.aspect - 0.55f);
    }

    public static float GetCenterX(Camera cam)
    {
        SpriteRenderer board = GetBoard();
        if (board != null)
        {
            return board.bounds.center.x;
        }

        return cam != null ? cam.transform.position.x : 0f;
    }

    public static float ClampX(float worldX, Camera cam)
    {
        float half = GetHalfWidth(cam);
        float centerX = GetCenterX(cam);
        return Mathf.Clamp(worldX, centerX - half, centerX + half);
    }

    private static SpriteRenderer GetBoard()
    {
        if (cachedBoard != null)
        {
            return cachedBoard;
        }

        SpriteRenderer[] renderers = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer renderer = renderers[i];
            if (renderer == null || renderer.gameObject.name != "Background")
            {
                continue;
            }

            // Prefer the world sprite board, not a UI Image background.
            if (renderer.GetComponent<RectTransform>() != null)
            {
                continue;
            }

            cachedBoard = renderer;
            break;
        }

        return cachedBoard;
    }
}
