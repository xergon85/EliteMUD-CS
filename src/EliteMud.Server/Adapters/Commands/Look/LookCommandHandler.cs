using EliteMud.Application.Commands.Look;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Look;

[Command("look", Aliases = new[] { "l" }, DuringWait = true)]
internal sealed class LookCommandHandler : ICommandHandler
{
    private readonly IWorldState _worldState;
    private readonly IScriptEngine _scriptEngine;
    private readonly LookHandler _lookHandler;

    public LookCommandHandler(
        IWorldState worldState,
        Things things,
        IScriptEngine scriptEngine,
        RulesContent rules,
        ICharacterOutput output)
    {
        _worldState = worldState;
        _scriptEngine = scriptEngine;
        _lookHandler = new LookHandler(worldState, things, rules, output);
    }
    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        // Position checks (legacy: act.informative.c:661-667)
        // Must be at least Resting to look around
        if (context.Player.Position < Position.Sleeping)
        {
            await context.Session.SendLineAsync("You can't see anything but stars!", cancellationToken);
            return CommandOutcome.Continue;
        }
        else if (context.Player.Position == Position.Sleeping)
        {
            await context.Session.SendLineAsync("You can't see anything, you're sleeping!", cancellationToken);
            return CommandOutcome.Continue;
        }
        else if (Blindness.Is(context.Player))
        {
            await context.Session.SendLineAsync(LookHandler.Blinded, cancellationToken);
            return CommandOutcome.Continue;
        }

        // If a target is specified
        if (!string.IsNullOrWhiteSpace(command.Argument))
        {
            // Check for "look in <container>" syntax (legacy: act.informative.c:749-783)
            var parts = command.Argument.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0].Equals("in", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var line in _lookHandler.LookIn(context.Player, parts[1]))
                {
                    await context.Session.SendLineAsync(line, cancellationToken);
                }

                return CommandOutcome.Continue;
            }

            // Otherwise, examine the object/mob/player (look <target>)
            await context.Session.SendLineAsync(
                _lookHandler.HandleLookAt(context.Player, command.Argument), cancellationToken);
            return CommandOutcome.Continue;
        }

        // Otherwise, show the room
        var view = _lookHandler.Handle(context.Player);
        
        // Room name with color
        await context.Session.SendLineAsync($"#C{view.Name}#N", cancellationToken);
        
        // Room description - trim leading newline/whitespace and send as-is
        // (it already contains embedded newlines, so we use SendAsync to avoid adding extra)
        var description = view.Description.TrimStart('\n', '\r').TrimStart();
        await context.Session.SendAsync(description, cancellationToken);
        
        // Ensure description ends with newline before showing objects/mobs/exits
        if (!description.EndsWith('\n'))
        {
            await context.Session.SendAsync("\r\n", cancellationToken);
        }
        
        // Objects (green color)
        foreach (var line in view.ObjectLines)
        {
            await context.Session.SendLineAsync(line, cancellationToken);
        }
        
        // NPCs (yellow color)
        foreach (var line in view.MobLines)
        {
            await context.Session.SendLineAsync(line, cancellationToken);
        }

        // Other players (cyan color)
        foreach (var line in view.PlayerLines)
        {
            await context.Session.SendLineAsync(line, cancellationToken);
        }

        // Exits line
        await context.Session.SendLineAsync(view.ExitLine, cancellationToken);
        
        var room = _worldState.World.GetRoom(context.Player.RoomId);
        await context.ExecuteScriptHookAsync(_scriptEngine, ScriptHook.OnLook, room, null, cancellationToken);
        
        return CommandOutcome.Continue;
    }
}
