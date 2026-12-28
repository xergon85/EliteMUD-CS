using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>Being out of movement. Only players have movement, so a mob never is.</summary>
public static class Exhaustion
{
    /// <summary>
    /// What to tell someone who is too exhausted for something that takes being on their feet, or null if they aren't
    /// (legacy interpreter.c:965).
    /// </summary>
    public static string? WhyNot(ICombatant user) => user.IsExhausted() ? "You are too exhausted." : null;

    /// <summary>Whether they have no movement left.</summary>
    public static bool IsExhausted(this ICombatant character) => character is PlayerState { Movement: < 1 };
}
