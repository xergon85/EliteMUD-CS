using System.Text.RegularExpressions;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Run into someone, or a door, with your shield (legacy do_bash, act.offensive.c:484-583). Whoever you're fighting
/// comes first, then a character by that name, then a door. Attacking is <see cref="BashSkillExecutor"/>; breaking the door
/// down is here.
/// </summary>
[Command("bash")]
public sealed class BashCommand(
    IWorldState worldState, BashSkillExecutor attack, EffectiveStats stats, Random? random = null) : ICommand
{
    private const int TooWeakForDoors = 25;

    /// <summary>Words that don't count, as in "bash the gate" (legacy fill, interpreter.c:643).</summary>
    private static readonly string[] FillWords = ["in", "from", "with", "the", "on", "at", "to"];

    private readonly Random _random = random ?? Random.Shared;

    public void Run(CommandContext context)
    {
        var actor = context.Actor;

        // Mobs have no skills yet (#72)
        if (actor is MobInstance)
        {
            context.Reply("You don't know how to bash!");
            return;
        }

        // Legacy asks for the shield before it looks for anyone
        if (attack.WhyNot(actor) is { } reason)
        {
            context.Reply(reason);
            return;
        }

        var words = context.Argument.ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !FillWords.Contains(word))
            .ToArray();
        var target = words.ElementAtOrDefault(0) ?? string.Empty;
        var direction = words.ElementAtOrDefault(1) ?? string.Empty;

        if ((actor.Fighting ?? FindCharacter(actor, target)) is { } victim)
        {
            context.Show(attack.Execute(actor, victim).Messages);
            return;
        }

        BashDoor(context, target, direction);
    }

    /// <summary>
    /// The character in the room by that name, e.g. "guard" or "2.guard": a whole word of their name, or the start of a
    /// player's. Legacy: get_char_room_vis() in handler.c:1481
    /// </summary>
    private ICombatant? FindCharacter(ICombatant actor, string target)
    {
        var (number, name) = TargetParser.ParseTarget(target);
        if (number < 1 || name.Length == 0)
        {
            return null;
        }

        // Legacy lists the players in a room before the mobs
        var here = worldState.Population.CharactersIn(actor.RoomId).OrderBy(other => other is MobInstance).ToList();
        var named = here
            .Where(other => IsName(name, other is MobInstance mob ? mob.Definition.Name : other.Name))
            .ElementAtOrDefault(number - 1);
        if (named != null || number > 1 || name.Length < 2)
        {
            return named;
        }

        return here.FirstOrDefault(other =>
            other is not MobInstance && other.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The exit by that name, in any direction or the one given. Without an exit, the actor is told why. A direction is
    /// no name: "north" only finds a door that is called that. Legacy: find_door() in act.movement.c:372
    /// </summary>
    private ExitDefinition? FindExit(CommandContext context, string target, string typedDirection)
    {
        var exits = worldState.World.GetRoom(context.Actor.RoomId).Exits;
        if (typedDirection.Length == 0)
        {
            var named = exits.OrderBy(exit => exit.Direction).FirstOrDefault(exit => IsName(target, KeywordsOf(exit)));
            if (named == null)
            {
                context.Reply($"I see no {target} here.");
            }

            return named;
        }

        var directions = Enum.GetValues<Direction>()
            .Where(direction => direction.ToString().StartsWith(typedDirection, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (directions.Count == 0)
        {
            context.Reply("That's not a direction.");
            return null;
        }

        var found = exits.FirstOrDefault(exit => exit.Direction == directions[0]);
        if (found == null)
        {
            context.Reply("I really don't see how you can close anything there.");
            return null;
        }

        // An exit without a name answers to any
        var keywords = KeywordsOf(found);
        if (keywords.Length > 0 && !IsName(target, keywords))
        {
            context.Reply($"I see no {target} there.");
            return null;
        }

        return found;
    }

    /// <summary>Whole words only, so "door" isn't a doorman. Legacy: isname() in handler.c:69</summary>
    private static bool IsName(string name, string keywords) =>
        name.Length > 0 && Regex.IsMatch(
            keywords, $"(?<![a-z_]){Regex.Escape(name)}(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string KeywordsOf(ExitDefinition exit) => string.Join(' ', exit.Keywords ?? []);

    /// <summary>Legacy: act.offensive.c:505-547</summary>
    private void BashDoor(CommandContext context, string target, string direction)
    {
        var actor = context.Actor;
        if (FindExit(context, target, direction) is not { } exit)
        {
            return;
        }

        if (actor.HitPoints <= TooWeakForDoors)
        {
            context.Reply("You feel too weak to bash the door down");
            return;
        }

        var door = worldState.GetDoorState(actor.RoomId, exit.Direction);
        if (!exit.IsDoor || door == null)
        {
            context.Reply("That's absurd.");
            return;
        }

        if (door.IsBroken)
        {
            context.Reply("Heck.. it's already broken!");
            return;
        }

        if (!door.IsClosed)
        {
            context.Reply("Heck.. it ain't even closed!");
            return;
        }

        var chance = actor.GetSkill(SkillType.Bash) + StrengthApply.BashDoor(
            stats.Get(actor, AffectLocation.Strength), stats.StrengthAdd(actor));
        if (_random.Next(1, 1001) > chance || exit.Bashproof)
        {
            // It hurts, but never kills
            context.Reply("You bounce off the door.");
            actor.HitPoints = (short)Math.Max(1, actor.HitPoints - _random.Next(1, 26));
            return;
        }

        worldState.BreakDoor(actor.RoomId, exit.Direction);
        context.Act.ToNotChar(actor, $"$n bashes down the {NameOf(exit) ?? "door"}.");
        context.Reply("*smash*");

        // The other side breaks too, if there is one that leads back here
        var otherSide = worldState.World.Rooms.GetValueOrDefault(exit.TargetRoomId)?.Exits.FirstOrDefault(
            back => back.Direction == WorldState.GetReverseDirection(exit.Direction) && back.TargetRoomId == actor.RoomId);
        if (otherSide != null)
        {
            context.Act.BroadcastToRoom(exit.TargetRoomId, NameOf(otherSide) is { } name
                ? $"The {name} is bashed down from the other side."
                : "A door is bashed down.");
        }
    }

    /// <summary>The letters the keywords start with, or null without keywords (legacy fname(), handler.c:55).</summary>
    private static string? NameOf(ExitDefinition exit) =>
        KeywordsOf(exit) is { Length: > 0 } keywords
            ? string.Concat(keywords.TakeWhile(char.IsAsciiLetter))
            : null;
}
