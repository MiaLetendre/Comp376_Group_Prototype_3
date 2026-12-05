using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Lives in the core gameplay scene. Each level is its own scene (holding a <see cref="Level"/> root)
/// that is loaded additively on top of the core scene and handed the shared core references.
/// The pending index survives a core scene reload so Retry / Next Level can skip the select page.
/// </summary>
[DisallowMultipleComponent]
public class LevelManager : MonoBehaviour
{
    [Serializable]
    public class LevelEntry
    {
        [SerializeField] private string displayName = "Level";
        [SerializeField, TextArea] private string description;
        [SerializeField, Tooltip("Name of the level scene. It must be listed in Build Settings.")]
        private string sceneName;
        [SerializeField, Tooltip("Optional music for this level. Leave empty to keep the current track.")]
        private AudioClip music;
        [SerializeField, Tooltip("Start/tutorial screen shown before this level. Child of the main UI canvas.")]
        private GameObject tutorialPage;

        public string DisplayName => displayName;
        public string Description => description;
        public string SceneName => sceneName;
        public AudioClip Music => music;
        public GameObject TutorialPage => tutorialPage;
    }

    [SerializeField] private LevelEntry[] levelScenes;

    [Header("Core References (handed to each level when its scene loads)")]
    [SerializeField] private NeedleManager needleManager;
    [SerializeField] private ButtonManager buttonManager;
    [SerializeField] private Camera cam;

    private static int pendingLevelIndex = -1;
    private int loadGeneration;

    // Levels completed this play session (not persisted).
    private static readonly HashSet<int> completedLevels = new HashSet<int>();

    /// <summary>Raised once a level scene has loaded and its level has begun.</summary>
    public event Action<Level> LevelStarted;

    public Level CurrentLevel { get; private set; }
    public int CurrentIndex { get; private set; } = -1;
    public int LevelCount => levelScenes != null ? levelScenes.Length : 0;
    public bool HasNextLevel => CurrentIndex >= 0 && CurrentIndex + 1 < LevelCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        pendingLevelIndex = -1;
        completedLevels.Clear();
    }

    public static bool IsLevelCompleted(int index) => completedLevels.Contains(index);

    public void MarkCurrentLevelCompleted()
    {
        if (CurrentIndex >= 0)
            completedLevels.Add(CurrentIndex);
    }

    public LevelEntry GetEntry(int index)
    {
        return index >= 0 && index < LevelCount ? levelScenes[index] : null;
    }

    /// <summary>Loads the level's scene additively; the level begins once loading completes.</summary>
    public bool StartLevel(int index)
    {
        LevelEntry entry = GetEntry(index);
        if (entry == null || string.IsNullOrEmpty(entry.SceneName))
        {
            Debug.LogError($"No level scene configured at index {index}.", this);
            return false;
        }

        if (CurrentIndex >= 0)
        {
            Debug.LogError("A level is already running; reload the core scene to start another.", this);
            return false;
        }

        Scene loaded = SceneManager.GetSceneByName(entry.SceneName);
        if (loaded.IsValid() && loaded.isLoaded)
        {
            CurrentIndex = index;
            BeginLevelIn(loaded, loadGeneration);
            return true;
        }

        if (!Application.CanStreamedLevelBeLoaded(entry.SceneName))
        {
            Debug.LogError($"Level scene '{entry.SceneName}' is not in Build Settings.", this);
            return false;
        }

        CurrentIndex = index;
        string sceneName = entry.SceneName;
        int generation = loadGeneration;
        AsyncOperation load = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
        load.completed += _ => BeginLevelIn(SceneManager.GetSceneByName(sceneName), generation);
        return true;
    }

    private void BeginLevelIn(Scene scene, int generation)
    {
        // Cancelled, destroyed, or core reloaded while this level was still loading: drop the orphan.
        if (this == null || generation != loadGeneration || CurrentIndex < 0)
        {
            if (scene.IsValid() && scene.isLoaded)
                SceneManager.UnloadSceneAsync(scene);
            return;
        }

        Level level = FindLevelIn(scene);
        if (level == null)
        {
            Debug.LogError($"Level scene '{scene.name}' has no Level component on its root objects.", this);
            return;
        }

        level.Bind(needleManager, buttonManager, cam);
        CurrentLevel = level;
        level.Begin();

        AudioClip music = GetEntry(CurrentIndex)?.Music;
        if (music != null && AudioManager.Instance != null)
            AudioManager.Instance.PlayMusic(music);

        LevelStarted?.Invoke(level);
    }

    private static Level FindLevelIn(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return null;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Level level = root.GetComponentInChildren<Level>(true);
            if (level != null) return level;
        }

        return null;
    }

    public void StopCurrentLevel()
    {
        if (CurrentLevel != null)
            CurrentLevel.Stop();
    }

    /// <summary>
    /// Stops and unloads the additive level scene so the player can return to level select
    /// without reloading the whole core scene.
    /// </summary>
    public void UnloadCurrentLevel()
    {
        // Invalidate any in-flight additive loads so they unload instead of starting.
        loadGeneration++;

        Scene levelScene = default;
        bool hasLevelScene = false;

        if (CurrentLevel != null)
        {
            levelScene = CurrentLevel.gameObject.scene;
            hasLevelScene = levelScene.IsValid();
            CurrentLevel.Stop();
            CurrentLevel = null;
        }

        CurrentIndex = -1;

        if (hasLevelScene &&
            levelScene.isLoaded &&
            levelScene != gameObject.scene)
        {
            SceneManager.UnloadSceneAsync(levelScene);
        }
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
