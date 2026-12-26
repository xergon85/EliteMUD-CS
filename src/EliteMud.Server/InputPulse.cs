using EliteMud.Application.Commands.Shared;
using EliteMud.Scripting;
using EliteMud.Server.Adapters.Commands.Shared;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>
/// Runs what players typed, ten times a second (legacy PULSE, comm.c:405). A player who waits gets nothing run but
/// what doesn't wait (<see cref="CommandAttribute.DuringWait"/>), ahead of the rest; one who doesn't gets the next line,
/// one per pulse, or else the rest of a line of several commands (<see cref="CommandChain"/>).
/// </summary>
internal sealed class InputPulse(
    ConnectionRegistry connections,
    CommandRouter router,
    CommandCatalog catalog,
    GameStateGate gate,
    IdleCharacters idle,
    ILogger<InputPulse> log)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    /// <summary>What a player is told when what they typed stopped at a content formula that failed.</summary>
    public const string BrokenFormula = "Something is wrong with that, and it stops here.";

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
        // Still there while a player who quit or died is saved. What they typed after a quit is for the main menu
        if (connection.Ended.IsCancellationRequested)
        {
            return null;
        }

        connection.Chain.Pulse();
        IReadOnlyList<(string Line, bool Typed)> lines = connection.Player.CanAct()
            ? NextLine(connection) is { } next ? [next] : []
            : connection.Input.TakeAll(line => !router.Waits(line, connection)).ConvertAll(line => (line, true));

        CommandOutcome? outcome = null;
        foreach (var (line, typed) in lines)
        {
            if (connection.Ended.IsCancellationRequested)
            {
                break;
            }

            try
            {
                // Not for the rest of a chain, which two aliases that call each other keep going with nobody there
                if (typed)
                {
                    idle.Typed(connection.Player);
                }

                outcome = await router.HandleLineAsync(line, connection, cancellationToken);
            }
            catch (FormulaEvaluationException ex)
            {
                // A content formula failed: the builder's to fix, so the player goes on (docs/intents/29-formula-limit.md)
                log.LogError(ex, "[Session {ConnectionId}] {Player} typed '{Line}', which stopped at a broken formula",
                    connection.Id, connection.Player.Name, line);
                await connection.Session.SendLineAsync(BrokenFormula, cancellationToken);
                outcome = CommandOutcome.Continue;
                continue;
            }
            catch (Exception ex)
            {
                // A command that fails ends the connection. The player didn't choose to leave, so the character only
                // loses the link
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
                connection.Quit();
                break;
            }
        }

        return outcome;
    }

    /// <summary>
    /// A newly typed line, which throws away the rest of a chain, as in legacy; else the rest of the chain, if due.
    /// </summary>
    private static (string Line, bool Typed)? NextLine(ConnectionContext connection)
    {
        if (connection.Input.TakeFirst() is { } typed)
        {
            connection.Chain.Typed();
            return (typed, true);
        }

        return connection.Chain.TakeDue() is { } rest ? (rest, false) : null;
    }
}
