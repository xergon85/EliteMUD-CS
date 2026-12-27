using EliteMud.Game;

namespace EliteMud.Application.Combat.DamageSteps;

/// <summary>
/// A hit that knocks its victim down puts them on the ground. It comes after the start of the fight, which gets a player
/// up, and before wimpy, since nobody flees from the ground. Whom the damage has stunned or worse is down already.
/// </summary>
public sealed class Fall : IDamageStep
{
    public void Apply(DamageContext context)
    {
        if (context.FallsTo is { } position && context.Victim.Position > Position.Stunned)
        {
            context.Victim.Position = position;
        }
    }
}
