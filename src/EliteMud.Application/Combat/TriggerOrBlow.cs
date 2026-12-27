using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// What an attack is when nobody has picked a skill or a spell: the first of the attacker's triggers that succeeds, or
/// else an ordinary blow. It is the same for the first attack of a fight and for every one in the rounds. Legacy: hit(),
/// "Skills that replace attacks", fight.c:1171
/// </summary>
public sealed class TriggerOrBlow(CombatCalculator combatCalculator, AttackSkills skills, MeleeHit meleeHit)
{
    /// <param name="offHand">The dual-wield attack, which swings the held weapon</param>
    /// <returns>A failure only when the attacker is too winded to do anything at all</returns>
    public SkillResult Take(Attack attack, bool offHand = false) =>
        meleeHit.Winded(attack.Attacker)
        ?? Triggered(attack.Attacker)?.Use(attack)
        ?? meleeHit.Strike(attack, offHand);

    private IAttackSkill? Triggered(ICombatant attacker)
    {
        foreach (var trigger in attacker.Triggers)
        {
            if (Usable(attacker, trigger.Skill) is { } skill && Succeeds(trigger))
            {
                return skill;
            }
        }

        return null;
    }

    /// <summary>
    /// The skill, or null when it can't trigger right now: nobody is told why. Whether they know it is asked here, since
    /// a skill may let anyone try, as bash does.
    /// </summary>
    private IAttackSkill? Usable(ICombatant attacker, SkillId id) =>
        skills.ForAttack(id) is { } skill
        && attacker.GetProficiency(id) > 0
        && (skill.WaitRounds <= 0 || attacker.CanAct())
        && skill.WhyNot(attacker) is null
            ? skill
            : null;

    private bool Succeeds(Trigger trigger) => combatCalculator.RollDice(1, 100) <= trigger.Chance;
}
