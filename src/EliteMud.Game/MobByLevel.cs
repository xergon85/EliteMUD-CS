namespace EliteMud.Game;

/// <summary>The numbers that say what a mob is: how much it can take, how hard it is to hit, and what it is worth.</summary>
public sealed record MobNumbers(HitDice HitDice, int ArmorClass, int Experience, StatBlock Stats);

/// <summary>
/// The one place that knows what is normal for a mob of a level. What a mob's own file says goes before it, one value
/// at a time. Legacy: character_with_EEMMS (db.c:1276) and set_character_abilities (db.c:1249).
/// </summary>
/// <param name="xpCurve">The content's mobXpCurve: what a warrior needs at each level (exp_needed, limits.c:149)</param>
public sealed class MobByLevel(XpCurveDefinition xpCurve)
{
    /// <param name="level">Kept within what a mob's level can be, 0 to 255</param>
    public MobNumbers For(int level)
    {
        level = Math.Clamp(level, 0, byte.MaxValue);
        return new MobNumbers(
            new HitDice(1, level, level * 15 + 25),
            (int)(100 - 10 * level / 1.8), // worked out with decimals and then cut toward 0, as in C
            // A curve without levels is an error that stops the server, once the rules are checked
            xpCurve.Thresholds.Count > 0 ? xpCurve.XpNeeded(level) / 10 : 0,
            new StatBlock(
                Strength: 9 + level / 10,
                Dexterity: 9 + level / 8,
                Intelligence: 9 + level / 12,
                Wisdom: 9 + level / 12,
                Constitution: 9 + level / 8,
                Charisma: 9 + level / 16));
    }
}
