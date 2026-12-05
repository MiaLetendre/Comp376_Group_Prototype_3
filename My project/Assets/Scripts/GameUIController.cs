using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class GameUIController : MonoBehaviour
{
    private enum Page { Playing, Tutorial, Pause, Death, HowToPlay, LevelSelect, LevelComplete }

    private static GameUIController instance;

    private const string GreenButtonHelpText = "Slash green buttons\nbefore they explode!";
    // Other left-column tips sit at x=-185; shift this one left so the 2-line copy doesn't clip.
    private static readonly Vector2 GreenButtonHelpPosition = new Vector2(-205f, -220f);
    private static readonly Vector2 GreenButtonHelpSize = new Vector2(420f, 140f);

    [Header("Pages")]
    [SerializeField] private GameObject tutorialPage;
    [SerializeField] private GameObject pausePage;
    [SerializeField] private GameObject deathPage;
    [SerializeField] private GameObject howToPlayPage;
    [SerializeField] private TMP_Text deathScoreText;
    [SerializeField] private TMP_Text deathHighScoreText;
    [SerializeField] private TMP_Text greenButtonHelpText;
    [SerializeField, Tooltip("In-game SCORE / BEST panel.")] private KDScoreAndCollectionHUD scoreDisplay;

    [Header("Levels")]
    [SerializeField] private LevelManager levelManager;
    [SerializeField] private GameObject levelSelectPage;
    [SerializeField] private GameObject levelCompletePage;
    [SerializeField] private TMP_Text levelCompleteScoreText;
    [SerializeField, Tooltip("Hidden on the last level.")] private GameObject nextLevelButton;
    [SerializeField, Tooltip("HUD label showing the current level's objective progress.")] private TMP_Text objectiveText;

    [Header("Sensitivity")]
    [SerializeField] private Slider sensitivitySlider;

    private NeedleManager needleManager;
    private HealthDisplay healthDisplay;
    private LineRenderer threadLine;
    private Page page = Page.Playing;
    private Page tutorialReturn = Page.Playing;
    private Page howToPlayReturn = Page.Playing;
    private bool watchForDeath;
    private bool wasNeedleManagerEnabled;
    private bool reloading;
    
    private float previousTimeScale = 1f;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
    }

    // Start (not Awake) so every scene object, including NeedleManager and LevelManager, is initialized.
    // This controller is not DontDestroyOnLoad, so each scene load creates a fresh one.
    private void Start()
    {
        ConnectToCurrentScene();
    }

    private void ConnectToCurrentScene()
    {
        watchForDeath = false;
        if (page != Page.Playing)
            UnfreezeGame();
        page = Page.Playing;

        needleManager = FindFirstObjectByType<NeedleManager>();
        threadLine = needleManager != null ? needleManager.GetComponent<LineRenderer>() : null;

        if (sensitivitySlider != null && needleManager != null)
        {
            sensitivitySlider.onValueChanged.RemoveListener(OnSensitivityChanged);
            sensitivitySlider.value = needleManager.GetSensitivity();
            sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
        }

        if (needleManager == null)
        {
            SetPage(Page.Playing);
            return;
        }

        if (levelManager == null)
        {
            Debug.LogError("GameUIController needs a LevelManager reference to run levels.", this);
            SetPage(Page.Tutorial);
            return;
        }

        // Level scenes load asynchronously; show the objective once the level actually begins.
        levelManager.LevelStarted -= OnLevelStarted;
        levelManager.LevelStarted += OnLevelStarted;

        // Retry / Next Level reload the scene with a level queued; otherwise let the player choose.
        if (LevelManager.ConsumePendingLevel(out int pendingIndex) && levelManager.StartLevel(pendingIndex))
            SetPage(Page.Tutorial);
        else
        {
            // Back on the select page: revert from any level music to the default soundtrack.
            if (AudioManager.Instance != null)
                AudioManager.Instance.StartSoundtrack();
            SetPage(Page.LevelSelect);
        }
    }

    private Level CurrentLevel => levelManager != null ? levelManager.CurrentLevel : null;

    // The current level's own start screen, or the shared tutorialPage if none is assigned.
    private GameObject ActiveTutorialPage
    {
        get
        {
            LevelManager.LevelEntry entry = levelManager != null ? levelManager.GetEntry(levelManager.CurrentIndex) : null;
            return entry != null && entry.TutorialPage != null ? entry.TutorialPage : tutorialPage;
        }
    }

    private void Update()
    {
        if (needleManager == null || reloading) return;

        if (page == Page.Playing)
        {
            Level level = CurrentLevel;
            UpdateObjectiveText(level);

            if (!watchForDeath)
            {
                watchForDeath = needleManager.GetNeedleTransform() != null;
            }
            else if (!needleManager.IsNeedleAlive() || (level != null && level.IsFailed()))
            {
                SetPage(Page.Death);
                return;
            }

            if (level != null && level.IsComplete())
            {
                SetPage(Page.LevelComplete);
                return;
            }
        }

        Keyboard keys = Keyboard.current;
        if (keys == null) return;

        if (keys.escapeKey.wasPressedThisFrame)
        {
            if (page == Page.Playing) SetPage(Page.Pause);
            else if (page == Page.Tutorial) CloseTutorial();
            else if (page == Page.Pause) Resume();
            else if (page == Page.HowToPlay) CloseHowToPlay();
        }
        else if (page == Page.Tutorial &&
                 (keys.enterKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame))
        {
            CloseTutorial();
        }
    }

    private void LateUpdate()
    {
        bool anyPageActive =
            page == Page.Tutorial ||
            (pausePage != null && pausePage.activeInHierarchy) ||
            (howToPlayPage != null && howToPlayPage.activeInHierarchy) ||
            (deathPage != null && deathPage.activeInHierarchy) ||
            (levelSelectPage != null && levelSelectPage.activeInHierarchy) ||
            (levelCompletePage != null && levelCompletePage.activeInHierarchy);

        Cursor.visible = anyPageActive;
    
        if (anyPageActive){
            Cursor.lockState = CursorLockMode.None;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Confined;
        }
    }

    private void SetPage(Page next)
    {
        if (next != Page.Playing && page == Page.Playing)
        {
            previousTimeScale = Time.timeScale;
            wasNeedleManagerEnabled = needleManager != null && needleManager.enabled;
            if (needleManager != null)
                needleManager.enabled = false;
            Time.timeScale = 0f;
        }

        if (next == Page.Playing)
        {
            SetGameplayVisualsVisible(true);
            SetHealthDisplayVisible(true);
            SetScoreDisplayVisible(true);
            UnfreezeGame();
        }
        else
        {
            SetHealthDisplayVisible(false);
            SetScoreDisplayVisible(false);
        }

        SetObjectiveVisible(next == Page.Playing);

        if (next == Page.Death || next == Page.LevelComplete)
        {
            if (levelManager != null)
                levelManager.StopCurrentLevel();
        }

        if (next == Page.Death)
            UpdateDeathScoreDisplay();

        if (next == Page.LevelComplete)
        {
            if (levelManager != null)
                levelManager.MarkCurrentLevelCompleted();
            UpdateLevelCompleteDisplay();
        }

        if (next == Page.Tutorial || next == Page.LevelSelect)
            SetGameplayVisualsVisible(false);

        if (next == Page.HowToPlay)
            ApplyGreenButtonHelpText();

        page = next;
        UpdatePageVisibility();
    }

    private void ApplyGreenButtonHelpText()
    {
        TMP_Text target = greenButtonHelpText;
        if (target == null && howToPlayPage != null)
        {
            TMP_Text[] texts = howToPlayPage.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (text == null)
                {
                    continue;
                }

                // Prefer the dedicated green-help object; fall back to the old copy string.
                string objectName = text.gameObject.name;
                string current = text.text ?? string.Empty;
                if (objectName == "CircleButtons (4)" ||
                    objectName == "GreenButtonHelp" ||
                    current.IndexOf("greeb", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    current.IndexOf("green button", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    current.IndexOf("before they explode", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    current.IndexOf("run away", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    target = text;
                    break;
                }
            }
        }

        if (target == null)
        {
            return;
        }

        target.text = GreenButtonHelpText;
        RectTransform rect = target.rectTransform;
        if (rect != null)
        {
            rect.anchoredPosition = GreenButtonHelpPosition;
            rect.sizeDelta = GreenButtonHelpSize;
        }

        target.ForceMeshUpdate();
    }

    private void UpdatePageVisibility()
    {
        SetPageActive(ActiveTutorialPage, page == Page.Tutorial);
        SetPageActive(pausePage, page == Page.Pause);
        SetPageActive(howToPlayPage, page == Page.HowToPlay);
        SetPageActive(deathPage, page == Page.Death);
        SetPageActive(levelSelectPage, page == Page.LevelSelect);
        SetPageActive(levelCompletePage, page == Page.LevelComplete);
    }

    private static void SetPageActive(GameObject pageObject, bool active)
    {
        if (pageObject != null && pageObject.activeSelf != active)
            pageObject.SetActive(active);
    }

    private void SetHealthDisplayVisible(bool visible)
    {
        if (healthDisplay == null)
            healthDisplay = FindFirstObjectByType<HealthDisplay>();

        if (healthDisplay != null)
            healthDisplay.SetVisible(visible);
    }

    private void SetScoreDisplayVisible(bool visible)
    {
        if (scoreDisplay != null)
            scoreDisplay.SetVisible(visible);
    }

    private void UpdateDeathScoreDisplay()
    {
        if (scoreDisplay == null)
            return;

        if (deathScoreText != null)
            deathScoreText.text = $"Score: {scoreDisplay.CurrentScore}";
        if (deathHighScoreText != null)
            deathHighScoreText.text = $"High Score: {scoreDisplay.GetBestScore()}";
    }

    private void UpdateLevelCompleteDisplay()
    {
        if (scoreDisplay != null)
        {
            scoreDisplay.GetBestScore(); // record the run in the session best
            if (levelCompleteScoreText != null)
                levelCompleteScoreText.text = $"Score: {scoreDisplay.CurrentScore}";
        }

        if (nextLevelButton != null)
            nextLevelButton.SetActive(levelManager != null && levelManager.HasNextLevel);
    }

    private void UpdateObjectiveText(Level level)
    {
        if (objectiveText != null && level != null)
            objectiveText.text = level.GetObjectiveText();
    }

    private void SetObjectiveVisible(bool visible)
    {
        if (objectiveText != null)
            objectiveText.gameObject.SetActive(visible && CurrentLevel != null);
    }

    private void SetGameplayVisualsVisible(bool visible)
    {
        if (threadLine == null && needleManager != null)
            threadLine = needleManager.GetComponent<LineRenderer>();

        if (threadLine != null)
            threadLine.enabled = visible;
    }

    private void UnfreezeGame()
    {
        Time.timeScale = previousTimeScale;
        if (needleManager != null && wasNeedleManagerEnabled)
            needleManager.enabled = true;
    }

    public void CloseTutorial()
    {
        if (page != Page.Tutorial)
            return;

        SetPage(Page.Playing);
    }

    public void ShowTutorial()
    {
        if (page == Page.Tutorial)
            return;

        tutorialReturn = page;
        SetPage(Page.Tutorial);
    }

    //Begins Game
    public void CloseHowToPlay()
    {
        if (page != Page.HowToPlay)
            return;
    
        SetPage(Page.Playing);

    }

    public void ShowHowToPlay()
    {
        if (page == Page.HowToPlay)
            return;

        howToPlayReturn = page;
        SetPage(Page.HowToPlay);

    }

    

    

    public void Resume()
    {
        SetPage(Page.Playing);
    }

    // Level Select page buttons call this (via LevelSelectButton).
    public void SelectLevel(int index)
    {
        if (page != Page.LevelSelect || levelManager == null)
            return;

        if (levelManager.StartLevel(index))
            SetPage(Page.Tutorial);
    }

    // Replays the current level (or returns to Level Select if none is running).
    public void RetryLevel()
    {
        int index = levelManager != null ? levelManager.CurrentIndex : -1;
        ReloadWithPendingLevel(index);
    }

    public void NextLevel()
    {
        if (levelManager == null || !levelManager.HasNextLevel)
        {
            ShowLevelSelect();
            return;
        }

        ReloadWithPendingLevel(levelManager.CurrentIndex + 1);
    }

    public void ShowLevelSelect()
    {
        ReloadWithPendingLevel(-1);
    }

    // Kept for existing Restart buttons wired in the scene.
    public void RestartWithTutorial()
    {
        RetryLevel();
    }

    private void ReloadWithPendingLevel(int levelIndex)
    {
        LevelManager.SetPendingLevel(levelIndex);
        SetPage(Page.Playing);
        // The load completes next frame; don't re-detect death/completion before then.
        reloading = true;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void LoadMenu()
    {
        SetPage(Page.Playing);
        SceneManager.LoadScene("Menu");
    }

    private void OnLevelStarted(Level level)
    {
        SetObjectiveVisible(page == Page.Playing);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;

        if (levelManager != null)
            levelManager.LevelStarted -= OnLevelStarted;

        if (page != Page.Playing) UnfreezeGame();
    }

    private void OnSensitivityChanged(float value)
    {
        if (needleManager != null)
        {
            needleManager.SetSensitivity(value);
        }
    }
}
