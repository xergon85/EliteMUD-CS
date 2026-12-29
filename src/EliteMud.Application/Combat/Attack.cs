using EliteMud.Application.Characters;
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

    /// <summary>Whether the victim saw the attacker when it began: by the time it is told, it may have blinded them.</summary>
    private readonly bool _victimSawAttacker;

    private bool _noticed;

    private Attack(ICombatant attacker, ICombatant victim, Sight sight)
    {
        Attacker = attacker;
        Victim = victim;
        _weapon = attacker.Wielded()?.Definition;
        _victimsWeapon = victim.Wielded()?.Definition;
        _victimSawAttacker = sight.Of(victim).See(attacker);
    }

    public ICombatant Attacker { get; }

    public ICombatant Victim { get; }

    public static AttackAttempt Start(ICombatant attacker, ICombatant victim, AttackRules rules, Sight sight) =>
        rules.WhyNot(attacker, victim) is { } why
            ? new AttackAttempt.Refused(why)
            : new AttackAttempt.Allowed(new Attack(attacker, victim, sight));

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
        new(SkillMessageTarget.Victim, toVictim, Victim, text, SawActor: _victimSawAttacker),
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
        return WithNumber(texts.Attacker, number).Select(line => Line(SkillMessageTarget.Actor, line))
            .Concat(WithNumber(texts.Victim, number)
                .Select(line => Line(SkillMessageTarget.Victim, line) with { SawActor = _victimSawAttacker }))
            .Concat(texts.Room.Select(line =>
                Line(SkillMessageTarget.Others, line.Text) with { OnlySeen = line.OnlySeen }));
    }

    private static IEnumerable<string> WithNumber(IReadOnlyList<string> lines, string afterTheLast) =>
        lines.Select((line, index) => index == lines.Count - 1 ? line + afterTheLast : line);

    private SkillMessage Line(SkillMessageTarget reader, string line) =>
        new(reader, line, Victim, Object: _weapon, VictimObject: _victimsWeapon);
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
