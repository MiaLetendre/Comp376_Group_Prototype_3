using UnityEngine;

[DisallowMultipleComponent]
public class HeartButtonCollector : StrikeButtonCollector
{
    [SerializeField, Min(0), Tooltip("Points awarded when collected at full health (same as a normal button).")]
    private int fullHealthScorePoints = 10;

    public override void OnCollected(ButtonManager buttonManager)
    {
        if (NeedleManager == null)
        {
            return;
        }

        // Full health: no heal available, so it scores like a normal button instead.
        if (NeedleManager.IsNeedleAtFullHealth())
        {
            if (buttonManager != null && fullHealthScorePoints > 0)
            {
                buttonManager.AddScorePoints(fullHealthScorePoints);
            }
            return;
        }

        NeedleManager.RestoreNeedleHealth(1);
    }
}
