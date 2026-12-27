using EliteMud.Application.Combat;
using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>
/// Attacking someone with your shield: they end up on the ground, or you do (legacy do_bash,
/// act.offensive.c:548-582). It doesn't know how the victim was chosen.
/// </summary>
public sealed class BashSkillExecutor : IAttackSkill
{
    private readonly BashSkill? _bashSkill;
    private readonly CombatDamage _combatDamage;

    public BashSkillExecutor(SkillRegistry skillRegistry, CombatDamage combatDamage)
    {
        _bashSkill = skillRegistry.TryGetActiveSkill(Id, out var skill) ? (BashSkill)skill! : null;
        _combatDamage = combatDamage;
    }

    public SkillId Id { get; } = new(324);

    public bool IsAvailable => _bashSkill is not null;

    /// <summary>What its file says (waitStateRounds). Legacy: 2, act.offensive.c</summary>
    public int WaitRounds => _bashSkill?.WaitStateRounds ?? 0;

    /// <summary>
    /// Why this character can't bash at all right now, or null if they can. Lacking the skill is no reason: legacy
    /// lets anyone try, and fail.
    /// </summary>
    public string? WhyNot(ICombatant attacker)
    {
        if (_bashSkill is not { } bashSkill)
        {
            return "The bash skill isn't available right now.";
        }

        // Legacy checks the position before any command
        if (PositionCheck.WhyNot(attacker, Position.Fighting) is { } offTheirFeet)
        {
            return offTheirFeet;
        }

        if (!attacker.Equipment.ContainsKey(EquipmentSlot.Shield))
        {
            return "You need to have a shield, to bash something.";
        }

        return bashSkill.CanUse(attacker) ? null : bashSkill.GetCannotUseMessage(attacker);
    }

    /// <summary>
    /// Rolls hit and knocks someone down; the shared damage path handles combat, death and experience.
    /// </summary>
    public SkillResult Use(Attack attack)
    {
        var attacker = attack.Attacker;
        var victim = attack.Victim;

        if (_bashSkill is not { } bashSkill)
        {
            return SkillResult.Failed("The bash skill isn't available right now.");
        }

        if (WhyNot(attacker) is { } reason)
        {
            return SkillResult.Failed(reason);
        }

        // Roll hit/miss
        var hit = bashSkill.RollHit(attacker);
        if (!hit)
        {
            // Legacy: damage(ch, victim, 0, SKILL_BASH), then the attacker falls down
            var miss = _combatDamage.Apply(attack, 0); // a miss can still make them wimp out or bleed
            attacker.Position = Position.Sitting;

            // Apply combat lag even on miss
            attacker.Wait(WaitRounds);

            return SkillResult.Succeeded(attack.Messages(
                toAttacker: "You try to bash $N but kiss the ground instead.",
                toVictim: "$n tries to bash you but fails.",
                toOthers: "$n tries to bash $N but ends up eating dirt.").Concat(miss.Messages).ToArray());
        }

        // Success: the victim falls as part of the damage, also when this starts the fight. Legacy knocks them down
        // before it, so there a player who wasn't fighting gets up again at once. The damage is worked out first, so a
        // formula that fails knocks nobody down
        var damage = bashSkill.CalculateDamage();
        victim.Wait(CombatConstants.PULSE_VIOLENCE);

        var outcome = _combatDamage.Apply(attack, damage, fallsTo: Position.Sitting);

        // Senseless for a pass of the round, before the one it takes to get up. After the damage, which is what gives
        // them an opponent, or takes their life
        victim.LosePasses(1);

        var messages = attack.Messages(
            toAttacker: $"You easily bash $N. [{outcome.Damage}]",
            toVictim: $"$n easily bashes you! [{outcome.Damage}]",
            toOthers: "$n easily bashes $N.").ToList();
        messages.AddRange(outcome.Messages);

        // Improve skill on successful hit
        if (attacker.TryImprove(bashSkill.SkillId))
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Actor, "Your skill - bash - just improved!"));
        }

        // Apply combat lag (WAIT_STATE)
        attacker.Wait(WaitRounds);

        return new SkillResult(Success: true, Messages: messages.ToArray());
    }
}
