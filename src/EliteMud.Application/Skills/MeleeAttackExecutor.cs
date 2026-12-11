using EliteMud.Application.Ai;
using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>
/// Starting a fight with a first melee hit (legacy do_hit, act.offensive.c:152). Not a skill: anyone can. It doesn't
/// know how the victim was chosen; a player does that with <see cref="EliteMud.Application.Commands.KillCommand"/>.
/// </summary>
public sealed class MeleeAttackExecutor(
    CombatCalculator combatCalculator,
    IWorldState worldState,
    MobAiService mobAi,
    CombatDamage combatDamage,
    MeleeRoll meleeRoll,
    EffectiveStats stats)
{
    /// <summary>
    /// Resolves the first hit (legacy hit()); the shared damage path starts the fight and handles death.
    /// </summary>
    public SkillResult Execute(Attack attack)
    {
        var attacker = attack.Attacker;
        var victim = attack.Victim;

        if (attacker.Position < Position.Fighting)
        {
            return SkillResult.Failed("You can't attack while sitting down!");
        }

        // In a fight the combat rounds do the hitting
        if (attacker.Fighting != null)
        {
            return SkillResult.Failed("You do the best you can!");
        }

        attacker.Wait(CombatConstants.WaitStates.Kill);

        // Out of movement, there's no attack at all, so no fight starts either (legacy hit())
        if (meleeRoll.Winded(attacker) is { } panting)
        {
            return SkillResult.Succeeded(panting.ToArray());
        }

        // Hit roll, damage and the victim's dodge or parry, before the fight starts (legacy hit(), then damage())
        var defended = meleeRoll.Hits(attacker, victim)
            ? combatCalculator.DefendAgainstMelee(victim, meleeRoll.Damage(attacker, victim))
            : null;

        // Before the hit: a death moves the victim's gear, and its bonuses, into the corpse
        var victimMaxHp = stats.Get(victim, AffectLocation.MaxHit);
        var outcome = combatDamage.Apply(attack, defended?.Damage ?? 0);

        // Other mobs help the one attacked, after the hit (legacy autoassist(), fight.c:1725); a mob that just died has
        // no fight left to join
        if (victim is MobInstance mob && !outcome.VictimDied)
        {
            mobAi.ProcessAssist(mob, attacker.RoomId, worldState);
        }

        var messages = attack.Messages(
            toAttacker: "You attack $N!",
            toVictim: "$n attacks you!",
            toOthers: "$n attacks $N!").ToList();
        if (defended?.Message is { } defense)
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Victim, defense, victim));
        }

        messages.AddRange(attack.Messages(
            toAttacker: HitLine(MessagePerspective.ToChar),
            toVictim: HitLine(MessagePerspective.ToVict),
            toOthers: HitLine(MessagePerspective.ToRoom)));
        messages.AddRange(outcome.Messages);
        return SkillResult.Succeeded(messages.ToArray());

        string HitLine(MessagePerspective perspective) => CombatMessageFormatter.FormatCombatMessage(
            attacker.Name, victim.Name, outcome.Damage, victimMaxHp, perspective);
    }
}
