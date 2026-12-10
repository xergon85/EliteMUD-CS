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

        if ((actor.Fighting ?? FindCharacter(actor, context.Argument)) is { } victim)
        {
            context.Show(attack.Execute(actor, victim).Messages);
            return;
        }

        BashDoor(context);
    }

    /// <summary>
    /// The character in the room by the first word typed, e.g. "guard" or "2.guard": a whole word of their name, or
    /// the start of a player's. Legacy: get_char_room_vis() in handler.c:1481
    /// </summary>
    private ICombatant? FindCharacter(ICombatant actor, string argument)
    {
        var typed = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (typed == null)
        {
            return null;
        }

        var (number, name) = TargetParser.ParseTarget(typed);
        if (number < 1 || name.Length == 0)
        {
            return null;
        }

        // Legacy lists the players in a room before the mobs
        var here = worldState.Population.CharactersIn(actor.RoomId).OrderBy(other => other is MobInstance).ToList();
        var named = here.Where(other => IsName(name, other)).ElementAtOrDefault(number - 1);
        if (named != null || number > 1 || name.Length < 2)
        {
            return named;
        }

        return here.FirstOrDefault(other =>
            other is not MobInstance && other.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whole words only, so "door" isn't a doorman. Legacy: isname() in handler.c:69</summary>
    private static bool IsName(string name, ICombatant character) =>
        (character is MobInstance mob ? mob.Definition.Name : character.Name)
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Legacy: act.offensive.c:505-547</summary>
    private void BashDoor(CommandContext context)
    {
        var actor = context.Actor;
        if (string.IsNullOrWhiteSpace(context.Argument))
        {
            context.Reply("Bash what?");
            return;
        }

        var found = DoorFinder.FindDoor(worldState, actor, context.Argument);
        if (found is not { Exit: { } exit })
        {
            context.Reply(found.ErrorMessage ?? "You don't see that here.");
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

    /// <summary>The first keyword, as legacy's fname().</summary>
    private static string? NameOf(ExitDefinition exit) => exit.Keywords?.FirstOrDefault()?.Split(' ')[0];
}
