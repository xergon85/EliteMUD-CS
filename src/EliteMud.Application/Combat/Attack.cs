using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// The rules let one character do something hostile to another. Having one starts no fight: that happens in
/// <see cref="CombatDamage"/>, when damage is dealt, even 0. <see cref="Start"/> is the only way to get one, so code
/// that is given an attack needn't check the rules. It is only valid right now: use it at once and never keep it in a
/// field, since either of them may have left the room a moment later.
/// </summary>
/// <remarks>A class and not a record: a copy made with <c>with</c> would get around the rules.</remarks>
public sealed class Attack
{
    private Attack(ICombatant attacker, ICombatant victim)
    {
        Attacker = attacker;
        Victim = victim;
    }

    public ICombatant Attacker { get; }

    public ICombatant Victim { get; }

    public static AttackAttempt Start(ICombatant attacker, ICombatant victim, AttackRules rules) =>
        rules.WhyNot(attacker, victim) is { } why
            ? new AttackAttempt.Refused(why)
            : new AttackAttempt.Allowed(new Attack(attacker, victim));

    /// <summary>
    /// What each of them sees of it, as act() templates: $n is the attacker, $N the victim, $t the
    /// <paramref name="text"/>.
    /// </summary>
    public SkillMessage[] Messages(string toAttacker, string toVictim, string toOthers, string? text = null) =>
    [
        new(SkillMessageTarget.Actor, toAttacker, Victim, text),
        new(SkillMessageTarget.Victim, toVictim, Victim, text),
        new(SkillMessageTarget.Others, toOthers, Victim, text)
    ];
}

/// <summary>What came of trying to attack. These are all the cases there are, so a command can switch on it.</summary>
public abstract record AttackAttempt
{
    private AttackAttempt()
    {
    }

    public sealed record Allowed(Attack Attack) : AttackAttempt;

    /// <summary>The rules are against it, and what to tell the attacker.</summary>
    public sealed record Refused(string Why) : AttackAttempt;
}
