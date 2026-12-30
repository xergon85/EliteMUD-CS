using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Remove;

/// <param name="Objects">What was taken off, one or more; null when it is refused, and the message says why</param>
public sealed record RemoveResult(bool Success, string Message, IReadOnlyList<ObjectDefinition>? Objects = null);

public sealed class RemoveHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;

    public RemoveHandler(IWorldState worldState, Things things)
    {
        _worldState = worldState;
        _things = things;
    }

    public RemoveResult Handle(PlayerState player, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return new RemoveResult(false, "Remove what?");
        }

        if (ThingName.Parse(target) is not { } name)
        {
            return new RemoveResult(false, $"Invalid target: {target}");
        }

        var found = name.In(_things.Meant(player, name).Worn);
        if (found.Count == 0)
        {
            return new RemoveResult(false, name switch
            {
                { Everything: true } => "You're not wearing anything.",
                { Several: true } => $"You're not wearing any {name.Keyword}.",
                _ => "You're not wearing that."
            });
        }

        var removed = new List<ObjectDefinition>();
        foreach (var thing in found)
        {
            var slot = player.Equipment.First(worn => worn.Value == thing).Key;
            if (_worldState.UnequipObject(player, slot))
            {
                removed.Add(thing.Definition);
            }
        }

        if (removed.Count == 0)
        {
            return new RemoveResult(false, name switch
            {
                { Everything: true } => "You can't seem to remove anything.",
                { Several: true } => $"You can't remove any {name.Keyword}.",
                _ => "You can't remove that."
            });
        }

        return new RemoveResult(true, string.Empty, removed);
    }
}
