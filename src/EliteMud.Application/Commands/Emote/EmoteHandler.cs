using EliteMud.Application.Commands.Shared;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Emote;

public sealed class EmoteHandler
{
    public EmoteResult Handle(ICombatant actor, string? action)
    {
        if (string.IsNullOrWhiteSpace(action))
        {
            return EmoteResult.Failed("Yes.. But what?");
        }

        var trimmedAction = action.Trim();
        return EmoteResult.Succeeded($"{actor.Name} {trimmedAction} #N", "$n $t #N", trimmedAction);
    }
}
