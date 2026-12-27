using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// One melee hit (legacy hit(), then damage()): the attacker's roll, the victim's dodge or parry, then the shared
/// damage path. The first hit of a fight and every hit of the combat rounds are the same.
/// </summary>
public sealed class MeleeHit(
    MeleeRoll roll,
    CombatCalculator combatCalculator,
    CombatDamage combatDamage,
    EffectiveStats stats)
{
    /// <summary>
    /// The failure when the attacker is too winded to attack at all, or null when they can. May roll a die, so ask once
    /// for each attack, before anything else about it.
    /// </summary>
    public SkillResult? Winded(ICombatant attacker) =>
        roll.Winded(attacker) is { } panting ? new SkillResult(Success: false, panting.ToArray()) : null;

    /// <summary>
    /// Everyone in the room sees the hit, then whatever followed it (position, wimpy, death). A miss is a success too.
    /// Doesn't ask whether the attacker is winded (<see cref="Winded"/>).
    /// </summary>
    /// <param name="offHand">The dual-wield attack, which swings the held weapon</param>
    public SkillResult Strike(Attack attack, bool offHand = false)
    {
        var attacker = attack.Attacker;
        var victim = attack.Victim;
        var mobsBlow = roll.DrawBlow(attacker);

        var defended = roll.Hits(attacker, victim, offHand)
            ? combatCalculator.DefendAgainstMelee(victim, roll.Damage(attacker, victim, offHand, mobsBlow))
            : null;

        // Before the hit: a death moves the victim's gear, and its bonuses, into the corpse, and leaves them 1 hit point
        var hitPointsBefore = victim.HitPoints;
        var maxHitPoints = stats.Read<MaxHit>(victim).Value;
        var blow = MeleeRoll.BlowType(attacker, offHand, mobsBlow);
        var outcome = combatDamage.Apply(attack, defended?.Damage ?? 0);

        var messages = new List<SkillMessage>();
        if (defended?.Messages is { } defense)
        {
            messages.AddRange(attack.Messages(
                toAttacker: defense.ToAttacker, toVictim: defense.ToDefender, toOthers: defense.ToOthers));
        }

        messages.AddRange(attack.Messages(
            toAttacker: HitLine(MessagePerspective.ToChar),
            toVictim: $"{HitLine(MessagePerspective.ToVict)} [{hitPointsBefore - outcome.Damage}/{maxHitPoints} HP]",
            toOthers: HitLine(MessagePerspective.ToRoom)));
        messages.AddRange(outcome.Messages);
        return SkillResult.Succeeded(messages.ToArray());

        string HitLine(MessagePerspective perspective) => CombatMessageFormatter.FormatCombatMessage(
            attacker.Name, victim.Name, outcome.Damage, maxHitPoints, blow, perspective);
    }
}
