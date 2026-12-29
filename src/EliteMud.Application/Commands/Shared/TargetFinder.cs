using EliteMud.Application.Characters;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>A kind of target a command accepts, and where to look for it.</summary>
public enum Scope
{
    /// <summary>Players and mobs in the actor's room.</summary>
    Characters,

    /// <summary>Exits of the actor's room.</summary>
    Exits
}

/// <summary>Finds who or what a typed name means, by legacy's rules (handler.c, and find_door in act.movement.c).</summary>
public sealed class TargetFinder(IWorldState worldState, Visible visible)
{
    /// <summary>
    /// The first match, trying the kinds in the order given. If there is none, the reason is that of the last kind.
    /// </summary>
    public Target Find(ICombatant actor, string argument, params Scope[] scopes)
    {
        var (name, direction) = ArgumentReader.TwoWords(argument);

        Target? target = null;
        foreach (var scope in scopes)
        {
            target = scope switch
            {
                Scope.Characters => FindCharacter(actor, name),
                Scope.Exits => FindExit(actor, name, direction),
                _ => throw new ArgumentOutOfRangeException(nameof(scopes), scope, null)
            };
            if (target is not Target.NotFound)
            {
                return target;
            }
        }

        return target ?? throw new ArgumentException("Say what to look for.", nameof(scopes));
    }

    /// <summary>
    /// The character in the room by that name whom the actor can see, e.g. "guard" or "2.guard": a whole word of their
    /// name, or the start of a player's. It can be one of the actor's aliases. Legacy: get_char_room_vis() in
    /// handler.c:1481
    /// </summary>
    private Target FindCharacter(ICombatant actor, string typed)
    {
        var nobody = new Target.NotFound("No-one by that name here.");
        var (number, name) = TargetParser.ParseTarget(actor.Aliases?.Expand(typed) ?? typed);
        if (number < 1 || name.Length == 0)
        {
            return nobody;
        }

        // Legacy lists the players in a room before the mobs
        var here = visible.InRoom(actor).All.OrderBy(other => other is MobInstance).ToList();
        var found = here
            .Where(other => NameRule.IsName(name, other is MobInstance mob ? mob.Definition.Name : other.Name))
            .ElementAtOrDefault(number - 1);
        if (found == null && number == 1 && name.Length > 1)
        {
            found = here.FirstOrDefault(other =>
                other is not MobInstance && other.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
        }

        return found != null ? new Target.Character(found) : nobody;
    }

    /// <summary>
    /// The exit by that name, in any direction or the one given. A direction is no name: "north" only finds a door that
    /// is called that. Legacy: find_door() in act.movement.c:372
    /// </summary>
    private Target FindExit(ICombatant actor, string name, string typedDirection)
    {
        var exits = worldState.World.GetRoom(actor.RoomId).Exits;
        if (typedDirection.Length == 0)
        {
            var named = exits.OrderBy(exit => exit.Direction)
                .FirstOrDefault(exit => NameRule.IsName(name, exit.KeywordLine));
            return named != null ? new Target.Exit(named) : new Target.NotFound($"I see no {name} here.");
        }

        var directions = Enum.GetValues<Direction>()
            .Where(direction => direction.ToString().StartsWith(typedDirection, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (directions.Count == 0)
        {
            return new Target.NotFound("That's not a direction.");
        }

        var found = exits.FirstOrDefault(exit => exit.Direction == directions[0]);
        if (found == null)
        {
            return new Target.NotFound("I really don't see how you can close anything there.");
        }

        // An exit without a name answers to any
        return found.KeywordLine.Length == 0 || NameRule.IsName(name, found.KeywordLine)
            ? new Target.Exit(found)
            : new Target.NotFound($"I see no {name} there.");
    }
}
