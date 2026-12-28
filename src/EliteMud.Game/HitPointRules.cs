namespace EliteMud.Game;

/// <summary>What <see cref="ICombatant.RestoreHitPoints"/> did.</summary>
/// <param name="Amount">The hit points restored; 0 or more</param>
/// <param name="RegainedConsciousness">Whether they were stunned or worse, and are standing now</param>
public readonly record struct RestoredHitPoints(int Amount, bool RegainedConsciousness);

/// <summary>What hit points mean for anyone who has them.</summary>
internal static class HitPointRules
{
    /// <summary>A player with this many hit points or fewer is dead.</summary>
    public const int DeadAt = -11;

    /// <summary>
    /// The position of a player who can't keep the one they had: standing with 1 hit point or more, and otherwise how
    /// badly hurt they are. The limits are only here, for damage and for restoring. Legacy: update_pos, fight.c:159
    /// </summary>
    public static Position PositionAt(int hitPoints) => hitPoints switch
    {
        > 0 => Position.Standing,
        > -3 => Position.Stunned,
        > -6 => Position.Incapacitated,
        > DeadAt => Position.MortallyWounded,
        _ => Position.Dead
    };

    /// <summary>
    /// Whether someone can get up by themselves: anyone conscious, and the stunned who have hit points left. In legacy the
    /// stunned lie there until the next blow hits them.
    /// </summary>
    public static bool CanGetUp(ICombatant who) =>
        who.Position > Position.Stunned || who.Position == Position.Stunned && who.HitPoints > 0;

    /// <summary>
    /// The hit points after restoring some, up to the maximum. Never fewer than before: a negative amount restores
    /// nothing, and someone above their maximum keeps what they have.
    /// </summary>
    public static short Restore(short before, int amount, int maximum) =>
        (short)Math.Max(before, Math.Min((long)before + Math.Max(amount, 0), Math.Min(maximum, short.MaxValue)));
}
