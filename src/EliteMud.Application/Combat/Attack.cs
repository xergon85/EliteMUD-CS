using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// The rules let one character do something hostile to another. Having one starts no fight: that happens in
/// <see cref="CombatDamage"/>, when damage is dealt, even 0, or before it (<see cref="CombatDamage.StartFight"/>). <see cref="Start"/> is the only way to get one, so code
/// that is given an attack needn't check the rules. It is only valid right now: use it at once and never keep it in a
/// field, since either of them may have left the room a moment later.
/// </summary>
/// <remarks>A class and not a record: a copy made with <c>with</c> would get around the rules.</remarks>
public sealed class Attack
{
    /// <summary>What the attacker wielded when it began: by the time it is told, they may have died and lost it.</summary>
    private readonly ObjectDefinition? _weapon;

    /// <summary>What the victim wielded when it began: by the time it is told, it may be out of their hand.</summary>
    private readonly ObjectDefinition? _victimsWeapon;

    private bool _noticed;

    private Attack(ICombatant attacker, ICombatant victim)
    {
        Attacker = attacker;
        Victim = victim;
        _weapon = attacker.Wielded()?.Definition;
        _victimsWeapon = victim.Wielded()?.Definition;
    }

    public ICombatant Attacker { get; }

    public ICombatant Victim { get; }

    public static AttackAttempt Start(ICombatant attacker, ICombatant victim, AttackRules rules) =>
        rules.WhyNot(attacker, victim) is { } why
            ? new AttackAttempt.Refused(why)
            : new AttackAttempt.Allowed(new Attack(attacker, victim));

    /// <summary>
    /// Whether nobody has noticed it before, which they have from then on: it is one attack, however many things it does.
    /// </summary>
    internal bool Notice() => !_noticed && (_noticed = true);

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

    /// <summary>
    /// The same with a skill's own texts, where each of them may read several lines, $p is the attacker's weapon and $P the
    /// victim's.
    /// </summary>
    /// <param name="damage">Shown after the attacker's and the victim's last line, if given</param>
    public IEnumerable<SkillMessage> Messages(SeenTexts texts, int? damage = null)
    {
        var number = damage is null ? "" : $" [{damage}]";
        return Lines(SkillMessageTarget.Actor, texts.Attacker, number)
            .Concat(Lines(SkillMessageTarget.Victim, texts.Victim, number))
            .Concat(Lines(SkillMessageTarget.Others, texts.Room, ""));
    }

    private IEnumerable<SkillMessage> Lines(SkillMessageTarget reader, IReadOnlyList<string> lines, string afterTheLast) =>
        lines.Select((line, index) =>
            new SkillMessage(reader, index == lines.Count - 1 ? line + afterTheLast : line, Victim,
                Object: _weapon, VictimObject: _victimsWeapon));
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
