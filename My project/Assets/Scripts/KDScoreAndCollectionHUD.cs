using TMPro;
using UnityEngine;

/// <summary>
/// COMP376 Iteration 1 (KD): current score and session best score.
/// Lives on an in-scene "ScoreDisplay" UI object and updates its TMP labels.
/// Shows and hides the shared collection-feedback renderer with the score HUD.
/// </summary>
[DisallowMultipleComponent]
public sealed class KDScoreAndCollectionHUD : MonoBehaviour
{
    private static int sessionBestScore;

    [SerializeField] private NeedleManager needleManager;
    [SerializeField] private LevelManager levelManager;
    [SerializeField] private CollectionFeedbackEffect collectionFeedbackEffect;

    [Header("UI")]
    [SerializeField, Tooltip("Visual root toggled on/off. Must be a child of this object.")]
    private GameObject panel;
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private TMP_Text bestText;

    private bool visible;
    private int shownScore = -1;
    private int shownBest = -1;

    public int CurrentScore => needleManager != null ? needleManager.Score : 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSessionBestScore()
    {
        sessionBestScore = 0;
    }

    private void Awake()
    {
        visible = false;
        if (collectionFeedbackEffect != null)
            collectionFeedbackEffect.SetVisible(false);
        RefreshPanel();
    }

    public void SetVisible(bool isVisible)
    {
        // Keep feedback effect visible only while the score HUD is active.
        visible = isVisible;
        if (collectionFeedbackEffect != null)
            collectionFeedbackEffect.SetVisible(isVisible);
        RefreshPanel();
    }

    public int GetBestScore()
    {
        sessionBestScore = Mathf.Max(sessionBestScore, CurrentScore);
        return sessionBestScore;
    }

    private void LateUpdate()
    {
        if (needleManager == null || !visible) return;

        GetBestScore();
        RefreshPanel();
        if (panel == null || !panel.activeSelf) return;

        int score = CurrentScore;
        if (scoreText != null && score != shownScore)
        {
            shownScore = score;
            scoreText.text = "SCORE  " + score;
        }

        if (bestText != null && sessionBestScore != shownBest)
        {
            shownBest = sessionBestScore;
            bestText.text = "BEST  " + sessionBestScore;
        }
    }

    // Score-target and rush levels already show Score X / Y in the objective HUD,
    // so the panel stays hidden there to avoid showing the score twice.
    private void RefreshPanel()
    {
        if (panel == null) return;

        Level currentLevel = levelManager != null ? levelManager.CurrentLevel : null;
        bool show = visible && needleManager != null &&
                    !(currentLevel is ScoreTargetLevel) && !(currentLevel is RushLevel);

        if (panel.activeSelf != show)
            panel.SetActive(show);
    }

    private void OnEnable()
    {
        if (collectionFeedbackEffect != null)
            collectionFeedbackEffect.SetVisible(visible);
    }

    private void OnDisable()
    {
        if (collectionFeedbackEffect != null)
            collectionFeedbackEffect.SetVisible(false);
    }
}
