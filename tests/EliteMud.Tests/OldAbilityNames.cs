using EliteMud.Game;

namespace EliteMud.Tests;

/// <summary>
/// The names skills and spells had on a character before they shared one store
/// (docs/intents/39-one-ability-store.md), so the tests from then stay as they were. New tests use the store's names.
/// </summary>
internal static class OldAbilityNames
{
    public static byte GetSkill(this ICombatant who, SkillId skill) => who.GetProficiency(skill);

    public static byte GetSpell(this ICombatant who, SpellId spell) => who.GetProficiency(spell);

    public static bool HasSkill(this ICombatant who, SkillId skill) => who.GetProficiency(skill) > 0;

    public static bool TryImproveSkill(this ICombatant who, SkillId skill) => who.TryImprove(skill);

    public static void SetSkill(this PlayerState player, SkillId skill, byte proficiency) =>
        player.SetProficiency(skill, proficiency);

    public static void SetSpell(this PlayerState player, SpellId spell, byte proficiency) =>
        player.SetProficiency(spell, proficiency);

    public static void SetSkillgainTime(this PlayerState player, SkillId skill, DateTime time) =>
        player.Abilities.SetImprovedAt(skill, time);

    public static void SetSpellgainTime(this PlayerState player, SpellId spell, DateTime time) =>
        player.Abilities.SetImprovedAt(spell, time);

    public static IReadOnlyDictionary<SkillId, byte> GetAllSkills(this PlayerState player) =>
        Skills(player.Abilities.Proficiencies);

    public static IReadOnlyDictionary<SpellId, byte> GetAllSpells(this PlayerState player) =>
        Spells(player.Abilities.Proficiencies);

    public static IReadOnlyDictionary<SkillId, DateTime> GetAllSkillgainTimes(this PlayerState player) =>
        Skills(player.Abilities.ImprovedAt);

    public static IReadOnlyDictionary<SpellId, DateTime> GetAllSpellgainTimes(this PlayerState player) =>
        Spells(player.Abilities.ImprovedAt);

    private static Dictionary<SkillId, TValue> Skills<TValue>(IReadOnlyDictionary<AbilityId, TValue> abilities)
    {
        var skills = new Dictionary<SkillId, TValue>();
        foreach (var (ability, value) in abilities)
        {
            if (ability is SkillId skill)
            {
                skills.Add(skill, value);
            }
        }

        return skills;
    }

    private static Dictionary<SpellId, TValue> Spells<TValue>(IReadOnlyDictionary<AbilityId, TValue> abilities)
    {
        var spells = new Dictionary<SpellId, TValue>();
        foreach (var (ability, value) in abilities)
        {
            if (ability is SpellId spell)
            {
                spells.Add(spell, value);
            }
        }

        return spells;
    }
}
