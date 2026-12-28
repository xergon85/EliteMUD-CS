using EliteMud.Application.Combat;
using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>
/// A skill that can be used as an attack: its rules, damage, messages and waiting, the same whether someone typed it or
/// it triggered. A skill that is made by its file is one (<see cref="ContentSkillAttack"/>), and so is a service that
/// implements this (<see cref="AttackSkills"/>).
/// </summary>
public interface IAttackSkill
{
    SkillId Id { get; }

    /// <summary>
    /// How many combat rounds the attacker waits after using it, hit or miss; 0 for one that costs no waiting.
    /// <see cref="Use"/> makes them wait.
    /// </summary>
    int WaitRounds { get; }

    /// <summary>Its own chance to take the place of a blow, for whoever knows it; null when it has none.</summary>
    Trigger? Trigger => null;

    /// <summary>
    /// Why this character can't use it at all right now, or null if they can. Nothing happens by asking. Whether they
    /// already wait is no part of it.
    /// </summary>
    string? WhyNot(ICombatant attacker);

    /// <summary>The part of <see cref="WhyNot"/> that is their position and their movement; null when those will do.</summary>
    string? WhyNotReady(ICombatant attacker) => null;

    /// <summary>Why it can't be used on this victim right now, or null if it can. Nothing happens by asking.</summary>
    string? WhyNotOn(ICombatant victim) => null;

    /// <summary>What whoever types it at themselves is told; null for what the attack rules say.</summary>
    string? OnYourself => null;

    /// <summary>Uses it, with its own messages, damage and waits.</summary>
    SkillResult Use(Attack attack);
}
