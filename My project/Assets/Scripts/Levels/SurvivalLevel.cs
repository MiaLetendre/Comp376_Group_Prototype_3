using UnityEngine;

/// <summary>Won by staying alive for a set duration.</summary>
public class SurvivalLevel : Level
{
    [Header("Objective")]
    [SerializeField, Min(1f)] private float surviveSeconds = 90f;

    public override bool IsComplete()
    {
        return ElapsedTime >= surviveSeconds;
    }

    public override string GetObjectiveText()
    {
        return $"Survive {FormatTime(surviveSeconds - ElapsedTime)}";
    }
}
