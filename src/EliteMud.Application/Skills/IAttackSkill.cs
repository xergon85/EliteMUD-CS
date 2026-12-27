using EliteMud.Application.Combat;
using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>
/// A skill that can be used as an attack. A class that implements it is found by itself (<see cref="AttackSkills"/>), and
/// a mob that knows the skill uses it when its zone file says so and it is drawn (<see cref="AttackTurn"/>). A player's
/// command can use the same class, as kick and bash do.
/// </summary>
public interface IAttackSkill
{
    SkillId Id { get; }

    /// <summary>Why this character can't use it at all right now, or null if they can. Nothing happens by asking.</summary>
    string? WhyNot(ICombatant attacker);

    /// <summary>Uses it, with its own messages, damage and waits.</summary>
    SkillResult Use(Attack attack);
}
