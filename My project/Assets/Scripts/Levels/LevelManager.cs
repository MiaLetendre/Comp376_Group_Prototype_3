using UnityEngine;

/// <summary>
/// Holds the scene's levels (kept inactive until chosen) and starts the selected one.
/// The pending index survives a scene reload so Retry / Next Level can skip the select page.
/// </summary>
[DisallowMultipleComponent]
public class LevelManager : MonoBehaviour
{
    [SerializeField] private Level[] levels;

    private static int pendingLevelIndex = -1;

    public Level CurrentLevel { get; private set; }
    public int CurrentIndex { get; private set; } = -1;
    public int LevelCount => levels != null ? levels.Length : 0;
    public bool HasNextLevel => CurrentIndex >= 0 && CurrentIndex + 1 < LevelCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        pendingLevelIndex = -1;
    }

    private void Awake()
    {
        // Only the started level should be active.
        for (int i = 0; i < LevelCount; i++)
        {
            if (levels[i] != null && levels[i] != CurrentLevel)
                levels[i].gameObject.SetActive(false);
        }
    }

    public Level GetLevel(int index)
    {
        return index >= 0 && index < LevelCount ? levels[index] : null;
    }

    public bool StartLevel(int index)
    {
        Level level = GetLevel(index);
        if (level == null)
        {
            Debug.LogError($"No level configured at index {index}.", this);
            return false;
        }

        for (int i = 0; i < LevelCount; i++)
        {
            if (levels[i] != null && i != index)
                levels[i].gameObject.SetActive(false);
        }

        CurrentIndex = index;
        CurrentLevel = level;
        level.gameObject.SetActive(true);
        level.Begin();
        return true;
    }

    public void StopCurrentLevel()
    {
        if (CurrentLevel != null)
            CurrentLevel.Stop();
    }

    /// <summary>Queue a level to auto-start after the next scene load (-1 shows the select page).</summary>
    public static void SetPendingLevel(int index)
    {
        pendingLevelIndex = index;
    }

    public static bool ConsumePendingLevel(out int index)
    {
        index = pendingLevelIndex;
        pendingLevelIndex = -1;
        return index >= 0;
    }
}
