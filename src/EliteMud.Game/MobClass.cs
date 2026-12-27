namespace EliteMud.Game;

/// <summary>
/// A skill as a mob class or a mob's own file has it: a percent, or the mob's level so many times. Legacy: LVL, LVL2 and
/// LVL3 (to_percentage, utility.c:74)
/// </summary>
/// <param name="Percent">0 to 100; 0 says that the mob doesn't know it</param>
/// <param name="TimesLevel">Once, twice or three times the level instead of the percent; 0 when the percent counts</param>
public readonly record struct MobSkill(SkillId Skill, int Percent, int TimesLevel = 0)
{
    /// <summary>What it comes to for a mob of that level, at most 100.</summary>
    public byte At(int level) => (byte)Math.Clamp(TimesLevel > 0 ? (long)TimesLevel * level : Percent, 0, 100);
}

/// <summary>
/// What every mob of a class knows, from content/mob-classes. Legacy: npc_skill_table (constants.c:2292)
/// </summary>
public sealed record MobClass(string Id, string Name, IReadOnlyList<MobSkill> Skills)
{
    /// <summary>The class of a mob whose file names none, or one that isn't there.</summary>
    public const string Normal = "normal";

    /// <summary>Legacy's five, which the content must have.</summary>
    public static IReadOnlyList<string> Required { get; } = [Normal, "magic-user", "cleric", "thief", "warrior"];

    /// <summary>
    /// What a mob of that level knows: its class's skills, and its own before them, one skill at a time. A skill that
    /// comes to 0 is left out. Legacy: get_mob_skill (utility.c:88)
    /// </summary>
    /// <param name="mobClass">Null for a mob without any class</param>
    public static IReadOnlyList<KnownAbility> KnownBy(MobClass? mobClass, IReadOnlyList<MobSkill> own, int level)
    {
        var known = new Dictionary<SkillId, byte>();
        foreach (var skill in (mobClass?.Skills ?? []).Concat(own))
        {
            known[skill.Skill] = skill.At(level);
        }

        return known.Where(skill => skill.Value > 0)
            .Select(skill => new KnownAbility(skill.Key, skill.Value))
            .ToList();
    }
}
