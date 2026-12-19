using EliteMud.Application.Combat;
using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>
/// Opening a fight with a stab in the back (legacy do_backstab, act.offensive.c:218-254). Neither of them may be
/// fighting: you can't get behind someone who faces you. It doesn't know how the victim was chosen; a player does that
/// with <see cref="EliteMud.Application.Commands.BackstabCommand"/>.
/// </summary>
public sealed class BackstabSkillExecutor
{
    /// <summary>Legacy value[3] of a weapon that can be used for it. Type 12 pierces too, but is no good for this.</summary>
    private const int Piercing = 11;

    private readonly BackstabSkill? _backstabSkill;
    private readonly MeleeRoll _meleeRoll;
    private readonly CombatDamage _combatDamage;

    public BackstabSkillExecutor(SkillRegistry skillRegistry, MeleeRoll meleeRoll, CombatDamage combatDamage)
    {
        _combatDamage = combatDamage;
        _backstabSkill = skillRegistry.TryGetActiveSkill(new SkillId(315), out var skill) ? (BackstabSkill)skill! : null;
        _meleeRoll = meleeRoll;
    }

    public bool IsAvailable => _backstabSkill is not null;

    /// <summary>Why this character can't backstab anyone right now, or null if they can.</summary>
    public string? WhyNot(ICombatant attacker)
    {
        if (_backstabSkill is not { } backstab)
        {
            return "The backstab skill isn't available right now.";
        }

        if (PositionCheck.WhyNot(attacker, Position.Standing) is { } notStanding)
        {
            return notStanding;
        }

        if (!attacker.Equipment.TryGetValue(EquipmentSlot.Wield, out var weapon))
        {
            return "You need to wield a weapon to make it a success.";
        }

        if (weapon.Definition.Details?.Weapon?.DamageType != Piercing)
        {
            return "Only piercing weapons can be used for backstabbing.";
        }

        return backstab.CanUse(attacker) ? null : backstab.GetCannotUseMessage(attacker);
    }

    /// <summary>
    /// Rolls hit and damage; the shared damage path handles combat, death and experience.
    /// </summary>
    public SkillResult Execute(Attack attack)
    {
        var attacker = attack.Attacker;
        var victim = attack.Victim;

        if (_backstabSkill is not { } backstabSkill)
        {
            return SkillResult.Failed("The backstab skill isn't available right now.");
        }

        if (WhyNot(attacker) is { } reason)
        {
            return SkillResult.Failed(reason);
        }

        if (victim.Fighting != null)
        {
            return SkillResult.Failed("You can't backstab a fighting person, too alert!");
        }

        // Hit or miss, it takes 3 rounds
        attacker.Wait(CombatConstants.WaitStates.Backstab);

        // Someone asleep is always hit
        var hit = victim.Position < Position.Resting || backstabSkill.RollHit(attacker);
        if (!hit)
        {
            // Legacy: damage(ch, victim, 0, SKILL_BACKSTAB) - a miss still starts the fight
            var miss = _combatDamage.Apply(attack, 0); // a miss can still make them wimp out or bleed

            return SkillResult.Succeeded(attack.Messages(
                toAttacker: "you try to backstab $N, but miss!",
                toVictim: "$n tries to backstab you, but misses!",
                toOthers: "$n tries to backstab $N, but misses!").Concat(miss.Messages).ToArray());
        }

        // Legacy: the melee damage roll (strength, damroll, weapon dice and effects), times the backstab multiplier
        var damage = _meleeRoll.Damage(attacker, victim) * backstabSkill.CalculateDamageMultiplier(attacker);
        var outcome = _combatDamage.Apply(attack, damage);

        var messages = attack.Messages(
            toAttacker: $"you backstab $N! [{outcome.Damage}]",
            toVictim: $"$n backstabs you! [{outcome.Damage}]",
            toOthers: "$n backstabs $N!").ToList();
        messages.AddRange(outcome.Messages);

        // Improve skill on successful hit
        if (attacker.TryImproveSkill(backstabSkill.SkillId))
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Actor, "Your skill - backstab - just improved!"));
        }

        return SkillResult.Succeeded(messages.ToArray());
    }
}
