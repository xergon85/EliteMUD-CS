using EliteMud.Application.Combat;
using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>
/// Attacking someone with your shield: they end up on the ground, or you do (legacy do_bash,
/// act.offensive.c:548-582). It doesn't know how the victim was chosen; a player does that with
/// <see cref="EliteMud.Application.Commands.BashCommand"/>.
/// </summary>
public sealed class BashSkillExecutor
{
    private readonly BashSkill _bashSkill;
    private readonly CombatDamage _combatDamage;

    public BashSkillExecutor(SkillRegistry skillRegistry, CombatDamage combatDamage)
    {
        _bashSkill = (BashSkill)skillRegistry.GetActiveSkill(SkillType.Bash);
        _combatDamage = combatDamage;
    }

    /// <summary>
    /// Why this character can't bash at all right now, or null if they can. Lacking the skill is no reason: legacy
    /// lets anyone try, and fail.
    /// </summary>
    public string? WhyNot(ICombatant attacker)
    {
        // Legacy checks the position before any command (interpreter.c:935)
        switch (attacker.Position)
        {
            case Position.Dead:
                return "Lie still; you are DEAD!!! :-(";
            case Position.MortallyWounded or Position.Incapacitated:
                return "You are in a pretty bad shape, unable to do anything!";
            case Position.Stunned:
                return "All you can do right now is think about the stars!";
            case Position.Sleeping:
                return "In your dreams, or what?";
            case Position.Resting:
                return "Nah... You feel too relaxed to do that..";
            case Position.Sitting:
                return "Maybe you should get on your feet first?";
        }

        if (!attacker.Equipment.ContainsKey(EquipmentSlot.Shield))
        {
            return "You need to have a shield, to bash something.";
        }

        return _bashSkill.CanUse(attacker) ? null : _bashSkill.GetCannotUseMessage(attacker);
    }

    /// <summary>
    /// Rolls hit and knocks someone down; the shared damage path handles combat, death and experience.
    /// </summary>
    public SkillResult Execute(Attack attack)
    {
        var attacker = attack.Attacker;
        var victim = attack.Victim;

        if (WhyNot(attacker) is { } reason)
        {
            return SkillResult.Failed(reason);
        }

        // Roll hit/miss
        var hit = _bashSkill.RollHit(attacker);
        if (!hit)
        {
            // Legacy: damage(ch, victim, 0, SKILL_BASH), then the attacker falls down
            var miss = _combatDamage.Apply(attack, 0); // a miss can still make them wimp out or bleed
            attacker.Position = Position.Sitting;

            // Attacker gets 2 rounds WAIT_STATE
            attacker.Wait(CombatConstants.WaitStates.Bash);

            return SkillResult.Succeeded(attack.Messages(
                toAttacker: "You try to bash $N but kiss the ground instead.",
                toVictim: "$n tries to bash you but fails.",
                toOthers: "$n tries to bash $N but ends up eating dirt.").Concat(miss.Messages).ToArray());
        }

        // Success: victim falls down (and loses a round) before the damage, as legacy
        victim.Position = Position.Sitting;
        victim.Wait(CombatConstants.PULSE_VIOLENCE);

        var outcome = _combatDamage.Apply(attack, _bashSkill.CalculateDamage());

        var messages = attack.Messages(
            toAttacker: $"You easily bash $N. [{outcome.Damage}]",
            toVictim: $"$n easily bashes you! [{outcome.Damage}]",
            toOthers: "$n easily bashes $N.").ToList();
        messages.AddRange(outcome.Messages);

        // Improve skill on successful hit
        if (attacker.TryImproveSkill(SkillType.Bash))
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Actor, "Your skill - bash - just improved!"));
        }

        // Apply combat lag (WAIT_STATE) - bash takes 2 rounds
        attacker.Wait(CombatConstants.WaitStates.Bash);

        return new SkillResult(Success: true, Messages: messages.ToArray());
    }
}
