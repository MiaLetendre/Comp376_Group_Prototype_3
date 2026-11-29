using UnityEngine;

/// <summary>Won by reaching a target score.</summary>
public class ScoreTargetLevel : Level
{
    [Header("Objective")]
    [SerializeField, Min(1)] private int targetScore = 150;

    public override bool IsComplete()
    {
        return needleManager != null && needleManager.Score >= targetScore;
    }

    public override string GetObjectiveText()
    {
        int score = needleManager != null ? needleManager.Score : 0;
        return $"Score {Mathf.Min(score, targetScore)} / {targetScore}";
    }
}
