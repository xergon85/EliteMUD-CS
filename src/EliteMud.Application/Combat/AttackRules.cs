using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>One reason an attack can be refused, whatever kind of attack it is.</summary>
public interface IAttackRule
{
    /// <summary>What to tell the attacker, or null if this rule has nothing against it.</summary>
    string? WhyNot(ICombatant attacker, ICombatant victim);
}

/// <summary>
/// What every attack must pass (legacy pkok_check, act.offensive.c:90, and the checks around it). A new rule is one
/// class and one line in <see cref="Standard"/>. What only one skill asks for, such as a shield, stays with that skill.
/// </summary>
public sealed class AttackRules(IReadOnlyList<IAttackRule> inOrder)
{
    /// <summary>The game's rules. The first one that refuses gives the answer.</summary>
    public static AttackRules Standard(IWorldState world) => new(
    [
        new NotYourself(),
        new StillHere(world),
        new LawfulRoom(world),
        new PlayerKilling(world)
    ]);

    public IReadOnlyList<IAttackRule> InOrder { get; } = inOrder;

    public string? WhyNot(ICombatant attacker, ICombatant victim) =>
        InOrder.Select(rule => rule.WhyNot(attacker, victim)).FirstOrDefault(why => why != null);
}

public sealed class NotYourself : IAttackRule
{
    public string? WhyNot(ICombatant attacker, ICombatant victim) =>
        attacker == victim ? "Aren't we funny today..." : null;
}

/// <summary>
/// An opponent who walks off is still your opponent until the next combat round. Legacy doesn't check, and would hit
/// them in their new room.
/// </summary>
public sealed class StillHere(IWorldState world) : IAttackRule
{
    public string? WhyNot(ICombatant attacker, ICombatant victim) =>
        world.Population.CharactersIn(attacker.RoomId).Contains(victim) ? null : "They aren't here.";
}

public sealed class LawfulRoom(IWorldState world) : IAttackRule
{
    public string? WhyNot(ICombatant attacker, ICombatant victim) =>
        world.World.GetRoom(attacker.RoomId).Flags.HasFlag(RoomFlags.Lawful)
            ? "No.  You can't bring yourself to hurt someone here, in this place."
            : null;
}

/// <summary>
/// Players can't sign up for player killing yet (legacy PLR_PKOK), so it takes a room for it, or a fight that has already
/// started.
/// </summary>
public sealed class PlayerKilling(IWorldState world) : IAttackRule
{
    public string? WhyNot(ICombatant attacker, ICombatant victim)
    {
        var betweenPlayers = attacker is not MobInstance && victim is not MobInstance;
        return betweenPlayers && !world.World.GetRoom(attacker.RoomId).Flags.HasFlag(RoomFlags.PkOk)
                              && attacker.Fighting != victim && victim.Fighting != attacker
            ? "Player killing is not allowed."
            : null;
    }
}
