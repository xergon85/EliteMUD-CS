using EliteMud.Application.Commands.Shared;

namespace EliteMud.Application.Commands.Gossip;

public sealed class GossipHandler
{
    public GossipResult Handle(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return GossipResult.ShowHistory();
        }

        var trimmedMessage = message.Trim();
        var senderMessage = $"#YYou gossip, '{trimmedMessage}#Y'#N";

        return GossipResult.Succeeded(senderMessage, "#Y$n gossips, '$t#Y'#N", trimmedMessage);
    }
}
