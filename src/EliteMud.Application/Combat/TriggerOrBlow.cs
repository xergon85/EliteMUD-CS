using System.Diagnostics;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Combat;

/// <summary>
/// What an attack is when nobody has picked a skill or a spell: the first trigger that succeeds, or else an ordinary blow.
/// The attacker's own triggers are tried first, and then those of the other skills they know that have one. It is the same
/// for the first attack of a fight and for every one in the rounds. Legacy: hit(), "Skills that replace attacks",
/// fight.c:1171
/// </summary>
public sealed class TriggerOrBlow(
    CombatCalculator combatCalculator, AttackSkills skills, MeleeHit meleeHit, FormulaEvaluator formulas,
    CombatDamage combat, IWorldState world, Things things, ILogger<TriggerOrBlow> log)
{
    private readonly StillHere _stillHere = new(world);

    /// <param name="offHand">The dual-wield attack, which swings the held weapon</param>
    /// <returns>A failure only when the attacker is too winded to do anything at all</returns>
    public SkillResult Take(Attack attack, bool offHand = false) =>
        meleeHit.Winded(attack.Attacker)
        ?? (Triggered(attack) is { } skill ? Use(skill, attack) : meleeHit.Strike(attack, offHand));

    /// <summary>
    /// The fight has started after it, also when the skill's miss starts none (legacy hit(), fight.c:1340), unless one of
    /// them died or left.
    /// </summary>
    private SkillResult Use(IAttackSkill skill, Attack attack)
    {
        var result = skill.Use(attack);
        if (attack.Attacker.Fighting is null && _stillHere.WhyNot(attack.Attacker, attack.Victim) is null)
        {
            combat.StartFight(attack);
        }

        return result;
    }

    private IAttackSkill? Triggered(Attack attack)
    {
        var own = attack.Attacker.Triggers;
        foreach (var trigger in own)
        {
            if (Usable(attack, trigger.Skill) is { } skill && Succeeds(trigger, attack))
            {
                return skill;
            }
        }

        foreach (var trigger in skills.Triggers)
        {
            // Their own number replaces the skill's chance, also when its roll has just failed
            if (Usable(attack, trigger.Skill) is { } skill
                && own.All(replaced => replaced.Skill != trigger.Skill)
                && Succeeds(trigger, attack))
            {
                return skill;
            }
        }

        return null;
    }

    /// <summary>
    /// The skill, or null when it can't trigger right now: nobody is told why. Whether they know it is asked here, since
    /// a skill may let anyone try, as bash does. One for an opponent can't be the attack that starts the fight.
    /// </summary>
    private IAttackSkill? Usable(Attack attack, SkillId id) =>
        skills.ForAttack(id) is { } skill
        && attack.Attacker.GetProficiency(id) > 0
        && (skill.WaitRounds <= 0 || attack.Attacker.CanAct())
        && (!skill.OnlyOpponent || attack.Attacker.Fighting == attack.Victim)
        && skill.WhyNot(attack.Attacker) is null
        && skill.WhyNotOn(attack.Victim, things.WieldedBy(attack.Victim, attack.Attacker)) is null
            ? skill
            : null;

    private bool Succeeds(Trigger trigger, Attack attack) => trigger.Chance switch
    {
        TriggerChance.Percent(var of100) => combatCalculator.RollDice(1, 100) <= of100,
        TriggerChance.Formula formula => Succeeds(formula, trigger.Skill, attack),
        _ => throw new UnreachableException($"Unknown chance: {trigger.Chance}")
    };

    /// <summary>A formula that fails is the builder's to fix, so it is logged, and counts as a roll that failed.</summary>
    private bool Succeeds(TriggerChance.Formula chance, SkillId skill, Attack attack)
    {
        try
        {
            return formulas.EvaluateBool(chance.Text, SkillChanceInputs.For(skill, attack), chance.Name);
        }
        catch (FormulaEvaluationException error)
        {
            log.LogError(error, "{Attacker} didn't trigger skill {Id}, which stopped at a broken formula, {Formula}",
                attack.Attacker.Name, skill.Value, chance.Name);
            return false;
        }
    }
}
