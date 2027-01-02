using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Remove;

public sealed class RemoveHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;
    private readonly CarryLimits _limits;

    public RemoveHandler(IWorldState worldState, Things things, CarryLimits limits)
    {
        _worldState = worldState;
        _things = things;
        _limits = limits;
    }

    public MovedThings Handle(PlayerState player, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return Refused("Remove what?");
        }

        if (ThingName.Parse(target) is not { } name)
        {
            return Refused("Invalid target: $t", target);
        }

        var found = name.In(_things.Meant(player, name).Worn);
        if (found.Count == 0)
        {
            return name switch
            {
                { Everything: true } => Refused("You're not wearing anything."),
                { Several: true } => Refused("You're not wearing any $t.", name.Keyword),
                _ => Refused("You're not wearing that.")
            };
        }

        var removed = MovedThings.All(found.Select(thing => TakeOff(player, thing)).ToList());
        if (removed.Answers.Count == 0)
        {
            return name switch
            {
                { Everything: true } => Refused("You can't seem to remove anything."),
                { Several: true } => Refused("You can't remove any $t.", name.Keyword),
                _ => Refused("You can't remove that.")
            };
        }

        return removed;
    }

    /// <summary>One thing, which needs room in their hands. Legacy: perform_remove() in act.obj2.c:928</summary>
    private MovedThings TakeOff(PlayerState player, ObjectInstance thing)
    {
        if (_limits.HandsAreFull(player))
        {
            return MovedThings.Refused(new Answer("$p: you can't carry that many items!", thing.Definition));
        }

        var slot = player.Equipment.First(worn => worn.Value == thing).Key;
        return _worldState.UnequipObject(player, slot)
            ? new MovedThings(
                true, [new Answer("You stop using $p.", thing.Definition, RoomSees: "$n stops using $p.")])
            : new MovedThings(false, []);
    }

    /// <param name="typed">$t in the text</param>
    private static MovedThings Refused(string text, string? typed = null) =>
        MovedThings.Refused(new Answer(text, Typed: typed));
}
