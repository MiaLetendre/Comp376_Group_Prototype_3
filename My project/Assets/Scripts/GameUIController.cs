using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.UI;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
public sealed class GameUIController : MonoBehaviour
{
    private enum Page { Playing, Tutorial, Pause, Death, HowToPlay, LevelSelect, LevelComplete }

    private static GameUIController instance;

    private const string GreenButtonHelpText = "Circle the red buttons WITHOUT TOUCHING THEM!";
    // Other left-column tips sit at x=-185; shift this one left so the 2-line copy doesn't clip.
    private static readonly Vector2 GreenButtonHelpPosition = new Vector2(-205f, -220f);
    private static readonly Vector2 GreenButtonHelpSize = new Vector2(420f, 140f);

    [Header("Pages")]
    [SerializeField] private GameObject tutorialPage;
    [SerializeField] private GameObject pausePage;
    [SerializeField] private GameObject deathPage;
    [SerializeField] private GameObject howToPlayPage;
    [SerializeField] private TMP_Text deathScoreText;
    [SerializeField, FormerlySerializedAs("deathHighScoreText")] private TMP_Text deathObjectiveText;
    [SerializeField] private TMP_Text greenButtonHelpText;
    [SerializeField, Tooltip("In-game SCORE / BEST panel.")] private KDScoreAndCollectionHUD scoreDisplay;

    [Header("Levels")]
    [SerializeField] private LevelManager levelManager;
    [SerializeField] private GameObject levelSelectPage;
    [SerializeField] private GameObject levelCompletePage;
    [SerializeField] private TMP_Text levelCompleteScoreText;
    [SerializeField, Tooltip("Hidden on the last level.")] private GameObject nextLevelButton;
    [SerializeField, Tooltip("HUD label showing the current level's objective progress.")] private TMP_Text objectiveText;
    [SerializeField, Tooltip("Boss health bar, shown when the level's placed button needs several wraps (L8 Button Master).")]
    private Slider bossHealthBar;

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
    private GameObject backToLevelSelectButton;
    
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

        EnsureBackToLevelSelectButton();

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

            // Endless has no win condition: having played it counts as completing it on Level Select.
            if (level != null && level.CompletesWhenPlayed && levelManager != null)
                levelManager.MarkCurrentLevelCompleted();

            UpdateObjectiveText(level);
            UpdateBossHealthBar();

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

        if (keys.pKey.wasPressedThisFrame)
        {
            if (page == Page.Playing) SetPage(Page.Pause);
            else if (page == Page.Pause) Resume();
        }
        else if (keys.escapeKey.wasPressedThisFrame)
        {
            if (page == Page.Tutorial) CloseTutorial();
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
        SetBossHealthVisible(next == Page.Playing);

        if (next == Page.Death || next == Page.LevelComplete)
        {
            if (levelManager != null)
                levelManager.StopCurrentLevel();
        }

        if (next == Page.Death)
        {
            UpdateDeathScoreDisplay();
            Level level = CurrentLevel;
            if (level != null)
                level.PlayDeathSound();
        }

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
        // Always clear every level tutorial first. Soft-returning to Level Select can leave
        // a previous level's page active if we only toggle ActiveTutorialPage.
        HideAllTutorialPages();
        if (page == Page.Tutorial)
        {
            SetPageActive(ActiveTutorialPage, true);
        }

        SetPageActive(pausePage, page == Page.Pause);
        SetPageActive(howToPlayPage, page == Page.HowToPlay);
        SetPageActive(deathPage, page == Page.Death);
        SetPageActive(levelSelectPage, page == Page.LevelSelect);
        SetPageActive(levelCompletePage, page == Page.LevelComplete);
        UpdateBackToLevelSelectButton();
    }

    private void HideAllTutorialPages()
    {
        SetPageActive(tutorialPage, false);

        if (levelManager == null)
        {
            return;
        }

        for (int i = 0; i < levelManager.LevelCount; i++)
        {
            LevelManager.LevelEntry entry = levelManager.GetEntry(i);
            if (entry != null)
            {
                SetPageActive(entry.TutorialPage, false);
            }
        }
    }

    private void EnsureBackToLevelSelectButton()
    {
        if (backToLevelSelectButton != null)
        {
            return;
        }

        Transform parent = transform.parent != null ? transform.parent : transform;
        backToLevelSelectButton = new GameObject(
            "BackToLevelSelect",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(Button));

        RectTransform root = backToLevelSelectButton.GetComponent<RectTransform>();
        root.SetParent(parent, false);
        root.SetAsLastSibling();
        root.anchorMin = new Vector2(0f, 1f);
        root.anchorMax = new Vector2(0f, 1f);
        root.pivot = new Vector2(0f, 1f);
        // Inset from the corner so it sits in the upper-left area, not flush with the edge.
        root.anchoredPosition = new Vector2(72f, -58f);
        root.sizeDelta = new Vector2(210f, 40f);
        root.localScale = Vector3.one;

        Image image = backToLevelSelectButton.GetComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0.655f);
        image.raycastTarget = true;
        Image styleSource = FindExistingMenuButtonImage();
        if (styleSource != null)
        {
            image.sprite = styleSource.sprite;
            image.type = styleSource.type;
            image.preserveAspect = styleSource.preserveAspect;
        }

        Button button = backToLevelSelectButton.GetComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.96f, 0.96f, 0.96f, 1f);
        colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.selectedColor = new Color(0.96f, 0.96f, 0.96f, 1f);
        colors.fadeDuration = 0.1f;
        button.colors = colors;
        button.onClick.AddListener(ShowLevelSelect);

        GameObject labelObject = new GameObject(
            "Label",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.SetParent(root, false);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(8f, 2f);
        labelRect.offsetMax = new Vector2(-8f, -2f);

        TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
        label.text = "Back to level selection";
        label.fontSize = 15f;
        label.fontStyle = FontStyles.Normal;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.953f, 0.692f, 0.972f, 1f);
        label.enableWordWrapping = true;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.raycastTarget = false;

        TMP_Text styleText = greenButtonHelpText != null ? greenButtonHelpText : objectiveText;
        if (styleText == null && howToPlayPage != null)
        {
            styleText = howToPlayPage.GetComponentInChildren<TMP_Text>(true);
        }

        if (styleText != null)
        {
            label.font = styleText.font;
            label.fontSharedMaterial = styleText.fontSharedMaterial;
        }
        else if (TMP_Settings.defaultFontAsset != null)
        {
            label.font = TMP_Settings.defaultFontAsset;
        }

        backToLevelSelectButton.SetActive(false);
    }

    private Image FindExistingMenuButtonImage()
    {
        GameObject[] pages = { howToPlayPage, pausePage, levelSelectPage, deathPage };
        for (int p = 0; p < pages.Length; p++)
        {
            if (pages[p] == null)
            {
                continue;
            }

            Button[] buttons = pages[p].GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Image image = buttons[i] != null ? buttons[i].targetGraphic as Image : null;
                if (image != null && image.sprite != null)
                {
                    return image;
                }
            }
        }

        return null;
    }

    private void UpdateBackToLevelSelectButton()
    {
        EnsureBackToLevelSelectButton();
        if (backToLevelSelectButton == null)
        {
            return;
        }

        // Only on the level start/how-to screen after picking a level — not Button Overview or other pages.
        bool show = page == Page.Tutorial;
        if (backToLevelSelectButton.activeSelf != show)
        {
            backToLevelSelectButton.SetActive(show);
        }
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
        if (scoreDisplay != null)
        {
            scoreDisplay.GetBestScore(); // record the run in the session best
            if (deathScoreText != null)
                deathScoreText.text = $"Score: {scoreDisplay.CurrentScore}";
        }

        // Same progress text as the in-game objective HUD, frozen at the moment of death.
        Level level = CurrentLevel;
        if (deathObjectiveText != null && level != null)
        {
            // Keep it on one line: a wrapped second line ends up hidden behind the buttons below.
            deathObjectiveText.textWrappingMode = TextWrappingModes.NoWrap;
            if (!deathObjectiveText.enableAutoSizing)
            {
                deathObjectiveText.fontSizeMax = deathObjectiveText.fontSize;
                deathObjectiveText.enableAutoSizing = true;
            }
            deathObjectiveText.text = $"Objective: {level.GetObjectiveText()}";
        }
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

    // The level's placed multi-wrap button (L8 Button Master), or null. Uses Unity's == so a
    // collected (destroyed) boss counts as gone.
    private WrapButtonCollector CurrentBoss
    {
        get
        {
            Level level = CurrentLevel;
            WrapButtonCollector boss = level != null ? level.PlacedButton as WrapButtonCollector : null;
            return boss != null && boss.WrapsRequired > 1 ? boss : null;
        }
    }

    private void UpdateBossHealthBar()
    {
        if (bossHealthBar == null || !bossHealthBar.gameObject.activeSelf) return;

        WrapButtonCollector boss = CurrentBoss;
        if (boss == null)
        {
            bossHealthBar.value = bossHealthBar.minValue;
            return;
        }

        bossHealthBar.maxValue = boss.WrapsRequired;
        bossHealthBar.value = Mathf.Max(0, boss.WrapsRequired - boss.CurrentWraps);
    }

    private void SetBossHealthVisible(bool visible)
    {
        if (bossHealthBar == null) return;

        bool show = visible && CurrentBoss != null;
        if (bossHealthBar.gameObject.activeSelf != show)
            bossHealthBar.gameObject.SetActive(show);
        if (show)
            UpdateBossHealthBar();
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

    // Back from the button-info screen to wherever it was opened (pause, tutorial, etc.).
    public void CloseHowToPlay()
    {
        if (page != Page.HowToPlay)
            return;

        Page returnTo = howToPlayReturn;
        if (returnTo == Page.HowToPlay)
            returnTo = Page.Playing;

        SetPage(returnTo);
    }

    // Begin from the button-info screen — start / resume gameplay.
    public void BeginHowToPlay()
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
        // Soft return: unload the level in place so we never flash gameplay UI or hitch on a full reload.
        if (levelManager != null)
        {
            levelManager.UnloadCurrentLevel();
        }

        if (needleManager != null)
        {
            needleManager.ResetRunState();
        }

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.StartSoundtrack();
        }

        watchForDeath = false;
        SetPage(Page.LevelSelect);
    }

    // Kept for existing Restart buttons wired in the scene.
    public void RestartWithTutorial()
    {
        RetryLevel();
    }

    private void ReloadWithPendingLevel(int levelIndex)
    {
        LevelManager.SetPendingLevel(levelIndex);
        // Hide gameplay chrome immediately — never flash hearts/score during a reload.
        SetHealthDisplayVisible(false);
        SetScoreDisplayVisible(false);
        SetGameplayVisualsVisible(false);
        SetObjectiveVisible(false);
        SetBossHealthVisible(false);
        if (backToLevelSelectButton != null)
        {
            backToLevelSelectButton.SetActive(false);
        }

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
        SetBossHealthVisible(page == Page.Playing);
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
