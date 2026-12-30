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

    /// <summary>
    /// Why it can't be used on this victim right now, or null if it can. It is an act() template, where $N is the victim.
    /// Nothing happens by asking.
    /// </summary>
    /// <param name="wielded">
    /// What the user sees the victim wield, from <see cref="Commands.Shared.Things.WieldedBy"/>; null for nothing
    /// </param>
    string? WhyNotOn(ICombatant victim, ObjectInstance? wielded) => null;

    /// <summary>
    /// Whether typing it uses it on the one the user fights, whatever comes after the word; otherwise it can be used on
    /// whoever is named.
    /// </summary>
    bool OnlyOpponent => false;

    /// <summary>What whoever types it at themselves is told; null for what the attack rules say.</summary>
    string? OnYourself => null;

    /// <summary>What whoever types it without anyone to use it on is told; null for a question made of its word.</summary>
    string? OnNobody => null;

    /// <summary>Uses it, with its own messages, damage and waits.</summary>
    SkillResult Use(Attack attack);

    /// <summary>
    /// Works out one use of it, with nothing changed yet. Whether it can be used, and the wait, are no part of it.
    /// </summary>
    /// <exception cref="EliteMud.Scripting.FormulaEvaluationException">If a formula fails for this use</exception>
    /// <exception cref="NotSupportedException">If the skill has a class of its own that doesn't say how</exception>
    PreparedUse Prepare(Attack attack) =>
        throw new NotSupportedException($"{GetType().Name} can only be used, not worked out ahead.");
}
