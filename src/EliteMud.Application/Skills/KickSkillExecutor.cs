using EliteMud.Application.Combat;
using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>
/// Attacking someone with your foot (legacy do_kick, act.offensive.c:669-689). It doesn't know how the victim was chosen;
/// a player does that with <see cref="EliteMud.Application.Commands.KickCommand"/>.
/// </summary>
public sealed class KickSkillExecutor
{
    private readonly KickSkill? _kickSkill;
    private readonly CombatDamage _combatDamage;

    public KickSkillExecutor(SkillRegistry skillRegistry, CombatDamage combatDamage)
    {
        _kickSkill = skillRegistry.TryGetActiveSkill(new SkillId(323), out var skill) ? (KickSkill)skill! : null;
        _combatDamage = combatDamage;
    }

    public bool IsAvailable => _kickSkill is not null;

    /// <summary>
    /// Rolls hit and damage; the shared damage path handles combat, death and experience.
    /// </summary>
    public SkillResult Execute(Attack attack)
    {
        var attacker = attack.Attacker;

        if (_kickSkill is not { } kickSkill)
        {
            return SkillResult.Failed("The kick skill isn't available right now.");
        }

        if (!kickSkill.CanUse(attacker))
        {
            return SkillResult.Failed(_kickSkill.GetCannotUseMessage(attacker));
        }

        // Roll hit/miss
        var hit = kickSkill.RollHit(attacker, attack.Victim);
        if (!hit)
        {
            // Legacy: damage(ch, victim, 0, SKILL_KICK) - a miss still starts the fight
            var miss = _combatDamage.Apply(attack, 0); // a miss can still make them wimp out or bleed

            // Apply combat lag even on miss (legacy: WAIT_STATE applied after damage())
            attacker.Wait(CombatConstants.WaitStates.Kick);

            return SkillResult.Succeeded(attack.Messages(
                toAttacker: "you try to kick $N, but miss!",
                toVictim: "$n tries to kick you, but misses!",
                toOthers: "$n tries to kick $N, but misses!").Concat(miss.Messages).ToArray());
        }

        var outcome = _combatDamage.Apply(attack, kickSkill.CalculateDamage(attacker));

        var messages = attack.Messages(
            toAttacker: $"your kick hits $N [{outcome.Damage}]",
            toVictim: $"$n kicks you! [{outcome.Damage}]",
            toOthers: "$n kicks $N!").ToList();
        messages.AddRange(outcome.Messages);

        // Improve skill on successful hit
        if (attacker.TryImproveSkill(kickSkill.SkillId))
        {
            // Legacy: "Your skill - kick - just improved."
            messages.Add(new SkillMessage(SkillMessageTarget.Actor, "Your skill - kick - just improved!"));
        }
        
        // Apply combat lag (WAIT_STATE) - kick takes 3 rounds
        // Legacy: WAIT_STATE(ch, PULSE_VIOLENCE * 3) in act.offensive.c:689
        attacker.Wait(CombatConstants.WaitStates.Kick);

        return new SkillResult(Success: true, Messages: messages.ToArray());
    }
}
