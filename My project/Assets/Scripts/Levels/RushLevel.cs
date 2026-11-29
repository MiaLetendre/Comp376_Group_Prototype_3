using UnityEngine;

/// <summary>Won by reaching a target score before the timer runs out; failed when time expires.</summary>
public class RushLevel : Level
{
    [Header("Objective")]
    [SerializeField, Min(1)] private int targetScore = 600;
    [SerializeField, Min(1f)] private float timeLimit = 75f;

    private int Score => needleManager != null ? needleManager.Score : 0;

    public override bool IsComplete()
    {
        return Score >= targetScore;
    }

    public override bool IsFailed()
    {
        return !IsComplete() && ElapsedTime >= timeLimit;
    }

    public override string GetObjectiveText()
    {
        return $"Score {Mathf.Min(Score, targetScore)} / {targetScore}   Time {FormatTime(timeLimit - ElapsedTime)}";
    }
}
