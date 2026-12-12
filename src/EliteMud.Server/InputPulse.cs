using EliteMud.Application.Commands.Shared;
using EliteMud.Server.Adapters.Commands.Shared;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>
/// Runs what players typed, ten times a second (legacy PULSE, comm.c:405). A player who waits gets nothing run but
/// what doesn't wait (<see cref="CommandAttribute.DuringWait"/>), ahead of the rest; one who doesn't gets the next line,
/// one per pulse.
/// </summary>
internal sealed class InputPulse(
    ConnectionRegistry connections,
    CommandRouter router,
    CommandCatalog catalog,
    GameStateGate gate,
    ILogger<InputPulse> log)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    public async Task RunAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                // One pulse at a time with the tick, other commands, joins and saves (#61)
                using (await gate.EnterAsync(stoppingToken))
                {
                    await PulseAsync(stoppingToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Server shutdown
        }
    }

    public async Task PulseAsync(CancellationToken cancellationToken)
    {
        foreach (var connection in connections.GetConnections().ToList())
        {
            await RunInputAsync(connection, cancellationToken);
        }
    }

    /// <summary>Runs what is due of one player's typed lines; returns the outcome of the last, or null if none ran.</summary>
    public async Task<CommandOutcome?> RunInputAsync(ConnectionContext connection, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = connection.Player.CanAct()
            ? connection.Input.TakeFirst() is { } next ? [next] : []
            : connection.Input.TakeAll(line => !router.Waits(line, connection));

        CommandOutcome? outcome = null;
        foreach (var line in lines)
        {
            if (connection.Ended.IsCancellationRequested)
            {
                break;
            }

            try
            {
                outcome = await router.HandleLineAsync(line, connection, cancellationToken);
            }
            catch (Exception ex)
            {
                // A command that fails ends the player's session
                log.LogError(ex, "[Session {ConnectionId}] Error", connection.Id);
                connection.End();
                return null;
            }

            if (outcome == CommandOutcome.Unknown)
            {
                await connection.Session.SendLineAsync(catalog.GetUnknownCommandMessage(), cancellationToken);
            }
            else if (outcome == CommandOutcome.Disconnect)
            {
                log.LogInformation("[Session {ConnectionId}] {Player} quit", connection.Id, connection.Player.Name);
                connection.End();
                break;
            }
        }

        return outcome;
    }
}
