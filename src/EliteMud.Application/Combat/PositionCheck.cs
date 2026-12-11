using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>Whether someone is enough on their feet for an attack (legacy interpreter.c:935).</summary>
public static class PositionCheck
{
    /// <summary>What to tell them, or null if their position will do.</summary>
    public static string? WhyNot(ICombatant attacker, Position minimum)
    {
        // Someone knocked down who stood up again is standing, but still in the fight
        var position = attacker is { Position: Position.Standing, Fighting: not null }
            ? Position.Fighting
            : attacker.Position;
        if (position >= minimum)
        {
            return null;
        }

        return position switch
        {
            Position.Dead => "Lie still; you are DEAD!!! :-(",
            Position.MortallyWounded or Position.Incapacitated =>
                "You are in a pretty bad shape, unable to do anything!",
            Position.Stunned => "All you can do right now is think about the stars!",
            Position.Sleeping => "In your dreams, or what?",
            Position.Resting => "Nah... You feel too relaxed to do that..",
            Position.Sitting => "Maybe you should get on your feet first?",
            _ => "No way!  You're fighting for your life!"
        };
    }
}
