using System.Diagnostics;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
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
    ILogger<TriggerOrBlow> log)
{
    /// <param name="offHand">The dual-wield attack, which swings the held weapon</param>
    /// <returns>A failure only when the attacker is too winded to do anything at all</returns>
    public SkillResult Take(Attack attack, bool offHand = false) =>
        meleeHit.Winded(attack.Attacker)
        ?? Triggered(attack)?.Use(attack)
        ?? meleeHit.Strike(attack, offHand);

    private IAttackSkill? Triggered(Attack attack)
    {
        var own = attack.Attacker.Triggers;
        foreach (var trigger in own)
        {
            if (Usable(attack.Attacker, trigger.Skill) is { } skill && Succeeds(trigger, attack))
            {
                return skill;
            }
        }

        foreach (var trigger in skills.Triggers)
        {
            // Their own number replaces the skill's chance, also when its roll has just failed
            if (Usable(attack.Attacker, trigger.Skill) is { } skill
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
    /// a skill may let anyone try, as bash does.
    /// </summary>
    private IAttackSkill? Usable(ICombatant attacker, SkillId id) =>
        skills.ForAttack(id) is { } skill
        && attacker.GetProficiency(id) > 0
        && (skill.WaitRounds <= 0 || attacker.CanAct())
        && skill.WhyNot(attacker) is null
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
        var attacker = attack.Attacker;
        try
        {
            return formulas.EvaluateBool(
                chance.Text,
                new SkillChanceInputs(attacker.GetProficiency(skill), attacker.Level, attack.Victim.ArmorClass),
                chance.Name);
        }
        catch (FormulaEvaluationException error)
        {
            log.LogError(error, "{Attacker} didn't trigger skill {Id}, which stopped at a broken formula, {Formula}",
                attacker.Name, skill.Value, chance.Name);
            return false;
        }
    }
}
