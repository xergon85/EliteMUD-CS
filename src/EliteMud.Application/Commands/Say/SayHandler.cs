using EliteMud.Application.Commands.Shared;

namespace EliteMud.Application.Commands.Say;

public sealed class SayHandler
{
    public SayResult Handle(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return SayResult.Failed("Say what?");
        }

        var trimmed = message.Trim();
        return SayResult.Succeeded($"You say, '{trimmed}'.", "$n says, '$t'.", trimmed);
    }
}
