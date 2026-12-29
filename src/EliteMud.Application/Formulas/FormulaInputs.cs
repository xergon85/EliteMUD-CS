using EliteMud.Application.Combat;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Formulas;

// Inputs shared by kinds of formulas. Each record's properties are the formula's variables, in camelCase
// (Level -> level). A formula reading anything else is rejected when content loads (FormulaChecker).
// A slot with its own unique inputs gets a nested record in its class instead.

/// <summary>For formulas that only depend on the actor's level (damage, healing, durations, bonuses).</summary>
public sealed record LevelInputs(int Level);

/// <summary>For skill success rolls, e.g. "return random(1,101) &lt;= skillPercent".</summary>
public sealed record SkillCheckInputs(int SkillPercent);

/// <summary>
/// For the chance of a skill made by its file, whichever skill it is. Level is the attacker's and VictimLevel the victim's,
/// VictimAC the victim's armor class without spells and equipment. VictimAsleep is true for whoever is asleep or worse,
/// such as stunned.
/// </summary>
public sealed record SkillChanceInputs(int SkillPercent, int Level, int VictimLevel, int VictimAC, bool VictimAsleep)
{
    /// <summary>The numbers of this skill in this attack.</summary>
    public static SkillChanceInputs For(SkillId skill, Attack attack) => new(
        attack.Attacker.GetProficiency(skill), attack.Attacker.Level, attack.Victim.Level,
        attack.Victim.ArmorClass, attack.Victim.Position <= Position.Sleeping);

    /// <param name="at">Where the formula is in the skill's file</param>
    public static FormulaSlot Slot(SkillMetadata skill, string at, string formula) =>
        new($"{skill.Name}.{at}", formula, typeof(SkillChanceInputs), FormulaResult.Boolean);
}

/// <summary>For passive defenses (dodge, parry) deciding whether they trigger.</summary>
public sealed record DefenseCheckInputs(int Damage, int SkillPercent);

/// <summary>For passive defenses (dodge, parry) changing the damage taken.</summary>
public sealed record DefenseEffectInputs(int Damage, int Level);

/// <summary>For formulas that take no variables, e.g. "return 10".</summary>
public sealed record NoInputs;

/// <summary>
/// For level-up gains (hit points, mana, movement). Level is the level before advancing, as in legacy
/// advance_level(); the stats are the character's current ones.
/// </summary>
public sealed record LevelUpInputs(int Level, int Str, int Int, int Wis, int Dex, int Con, int Cha);

/// <summary>For the per-gain XP cap: <c>needed</c> is the XP for the next level.</summary>
public sealed record GainCapInputs(int Needed, int Level);
