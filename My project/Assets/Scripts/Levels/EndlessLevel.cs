/// <summary>No win condition: play until the needle breaks, chasing a high score.</summary>
public class EndlessLevel : Level
{
    public override bool IsComplete() => false;

    public override string GetObjectiveText()
    {
        return $"Endless   {FormatTime(ElapsedTime)}";
    }
}
