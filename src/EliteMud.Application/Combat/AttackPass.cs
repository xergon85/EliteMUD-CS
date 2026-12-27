using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// One of the passes of a combat round, in which everyone in a fight gets a chance at one attack. Legacy:
/// perform_violence(), fight.c:1665
/// </summary>
/// <param name="Skill">What the chance depends on; null when everyone gets the attack</param>
/// <param name="Difficulty">The highest the roll can show</param>
/// <param name="OffHand">Whether the attack is the off hand's, and takes a weapon in it</param>
internal sealed record AttackPass(SkillId? Skill, int Difficulty = 0, bool OffHand = false)
{
    /// <summary>A round's passes, in order.</summary>
    public static IReadOnlyList<AttackPass> InOrder { get; } =
    [
        new(Skill: null),
        new(new SkillId(304), 120),
        new(new SkillId(326), 140),
        new(new SkillId(327), 160),
        new(new SkillId(317), 160, OffHand: true)
    ];

    /// <summary>The skills that give an extra attack. The first pass takes none.</summary>
    public static IEnumerable<SkillId> ExtraAttackSkills => InOrder.Select(pass => pass.Skill).OfType<SkillId>();

    /// <summary>
    /// Whether the body gets this attack: number(1, difficulty) &lt; skill. No die is rolled when it can't.
    /// </summary>
    public bool IsGivenTo(ICombatant body, SkillRegistry skills, CombatCalculator dice)
    {
        if (Skill is not { } skill)
        {
            return true;
        }

        if (!skills.IsAvailable(skill) || (OffHand && MeleeRoll.OffHandWeapon(body) is null))
        {
            return false;
        }

        var known = body.GetProficiency(skill);
        return known > 0 && dice.RollDice(1, Difficulty) < known;
    }
}
