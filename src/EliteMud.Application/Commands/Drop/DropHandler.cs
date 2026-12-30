using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Drop;

/// <param name="Objects">What was dropped, one or more; null when it is refused, and the message says why</param>
public sealed record DropResult(bool Success, string Message, IReadOnlyList<ObjectDefinition>? Objects = null);

public sealed class DropHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;

    public DropHandler(IWorldState worldState, Things things)
    {
        _worldState = worldState;
        _things = things;
    }

    public DropResult Handle(PlayerState player, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return new DropResult(false, "Drop what?");
        }

        if (ThingName.Parse(target) is not { } name)
        {
            return new DropResult(false, $"Invalid target: {target}");
        }

        var found = name.In(_things.Meant(player, name).Carried);
        if (found.Count == 0)
        {
            return new DropResult(false, name switch
            {
                { Everything: true } => "You aren't carrying anything.",
                { Several: true } => $"You don't have any {name.Keyword}.",
                _ => "You don't have that."
            });
        }

        var dropped = new List<ObjectDefinition>();
        foreach (var thing in found)
        {
            if (_worldState.DropObject(player, thing.InstanceId))
            {
                dropped.Add(thing.Definition);
            }
        }

        if (dropped.Count == 0)
        {
            return new DropResult(false, name switch
            {
                { Everything: true } => "You can't seem to drop anything.",
                { Several: true } => $"You can't drop any {name.Keyword}.",
                _ => "You can't drop that."
            });
        }

        return new DropResult(true, string.Empty, dropped);
    }
}
