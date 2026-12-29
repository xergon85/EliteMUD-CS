using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Characters;

/// <summary>
/// What someone who gets up from stunned or worse reads, and what the room reads, whatever gave them the hit points.
/// Legacy says nothing (docs/intents/46-regain-consciousness.md).
/// </summary>
public static class RegainConsciousness
{
    private const string Own = "You regain consciousness.";

    /// <summary>They came round by themselves, so they are the actor.</summary>
    public static IReadOnlyList<SkillMessage> Messages(ICombatant who) => Messages(who, who);

    /// <summary>
    /// Someone's help brought them round. The helper sends the messages, so whoever gets up is the victim, unless they
    /// helped themselves.
    /// </summary>
    public static IReadOnlyList<SkillMessage> Messages(ICombatant helper, ICombatant who) => helper == who
        ?
        [
            new(SkillMessageTarget.Actor, Own),
            new(SkillMessageTarget.Others, ForTheRoom("$n"), OnlySeen: true)
        ]
        :
        [
            new(SkillMessageTarget.Actor, ForTheRoom("$N"), who, OnlySeen: true),
            new(SkillMessageTarget.Victim, Own, who),
            new(SkillMessageTarget.Others, ForTheRoom("$N"), who, OnlySeen: true)
        ];

    private static string ForTheRoom(string name) => $"{name} regains consciousness.";
}
