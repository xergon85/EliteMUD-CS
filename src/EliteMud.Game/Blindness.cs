namespace EliteMud.Game;

/// <summary>Whether someone is blind: the one place that answers it, for players and mobs alike.</summary>
public static class Blindness
{
    /// <summary>What an affect that blinds sets as its flag (legacy AFF_BLIND), spelled as mobs' files spell it.</summary>
    public const string Flag = "Blind";

    /// <summary>Whether an affect that is on them blinds them, whatever gave it.</summary>
    public static bool Is(ICombatant combatant) => combatant.Affects.Any(affect => affect.Flag == Flag);
}
