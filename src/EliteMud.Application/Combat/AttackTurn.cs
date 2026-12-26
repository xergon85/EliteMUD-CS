using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// What someone does when it is their turn to attack, the first attack of a fight and every one of its rounds alike. A
/// player gives a blow. For a mob this is a trigger: the code owns the moment and what may happen, and the mob's zone file
/// chooses what and how often. One line of its list is drawn; no skill is named here. Legacy: hit(), fight.c:1300
/// </summary>
public sealed class AttackTurn(CombatCalculator combatCalculator, AttackSkills skills, MeleeHit meleeHit)
{
    private const int Rolls = 100;

    /// <param name="offHand">The dual-wield attack, which swings the held weapon</param>
    public SkillResult Take(Attack attack, bool offHand = false)
    {
        if (attack.Attacker is not MobInstance mob)
        {
            return meleeHit.Strike(attack, offHand);
        }

        var drawn = Draw(mob.Definition);

        // One rule for all, and nobody is told why: a skill the mob can't use right now becomes a blow. Whether it knows
        // the skill is asked first, since a skill may let anyone try, as bash does
        if (drawn is MobAttack.UseSkill { Skill: var id }
            && skills.ForAttack(id) is { } skill
            && mob.GetProficiency(id) > 0
            && skill.WhyNot(mob) is null)
        {
            return skill.Use(attack);
        }

        return meleeHit.Strike(attack, offHand, drawn as MobAttack.Blow ?? mob.Definition.FirstBlow);
    }

    /// <summary>With one line or none there is nothing to draw, so no die is rolled.</summary>
    private MobAttack Draw(MobDefinition mob) =>
        mob.Draw(mob.Attacks.Count > 1 ? combatCalculator.RollDice(1, Rolls) : 1);
}
