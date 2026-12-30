namespace EliteMud.Game;

/// <summary>
/// The numbers that say what a mob is: how much it can take, how hard it is to hit, what it is worth, how well it aims
/// and the gold it has.
/// </summary>
public sealed record MobNumbers(
    HitDice HitDice, int ArmorClass, int Experience, StatBlock Stats, int Hitroll, int Gold);

/// <summary>
/// The one place that knows what is normal for a mob of a level, and for its blow, of a race. What a mob's own file says
/// goes before it, one value at a time. Legacy: character_with_EEMMS (db.c:1276) and set_character_abilities (db.c:1249).
/// </summary>
/// <param name="xpCurve">The content's mobXpCurve: what a warrior needs at each level (exp_needed, limits.c:149)</param>
public sealed class MobByLevel(XpCurveDefinition xpCurve)
{
    /// <summary>What a race strikes with; a race that isn't here hits.</summary>
    private static readonly Dictionary<string, DamageType> BlowOfRace = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Catbeast"] = DamageType.Bite,
        ["Hound"] = DamageType.Bite,
        ["Bird"] = DamageType.Bite,
        ["Mount"] = DamageType.Bite,
        ["MountFly"] = DamageType.Bite,
        ["Flybeast"] = DamageType.Bite,
        ["Bearbeast"] = DamageType.Claw,
        ["Giant"] = DamageType.Crush,
        ["Dragon"] = DamageType.Whip,
        ["Insect"] = DamageType.Sting
    };

    /// <summary>
    /// The blow of a mob whose file gives none. Without the +1 legacy has in its attack data: level / 2 is all it adds.
    /// </summary>
    /// <param name="level">Kept within what a mob's level can be, 0 to 255</param>
    public static MobAttack.Blow Blow(int level, string race)
    {
        level = Within(level);
        return new MobAttack.Blow(
            100,
            BlowOfRace.GetValueOrDefault(race, DamageType.Hit),
            new Dice(1, level <= 12 ? 6 : level / 2, level / 2));
    }

    private static int Within(int level) => Math.Clamp(level, 0, byte.MaxValue);

    /// <param name="level">Kept within what a mob's level can be, 0 to 255</param>
    public MobNumbers For(int level)
    {
        level = Within(level);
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
                Charisma: 9 + level / 16),
            (int)(level / 1.9), // with decimals and then cut off, as the armor class
            level * level); // db.c:1345
    }
}
