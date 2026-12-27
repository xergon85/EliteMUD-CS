using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// What happens when an attack is due, the same for every body. Its triggers are tried in order, and the first that
/// succeeds takes the place of the blow; without one it is an ordinary blow. No skill is named here, and nothing asks
/// whose body it is. Legacy: hit(), "Skills that replace attacks", fight.c:1171
/// </summary>
public sealed class AttackTurn(CombatCalculator combatCalculator, AttackSkills skills, MeleeHit meleeHit)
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
