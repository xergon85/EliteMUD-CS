using EliteMud.Application.Session;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>
/// One time in the game: a connection and the character it plays, from entering until they part. A player who leaves and
/// enters again from the main menu gets a new one, with the same <see cref="Session"/>.
/// </summary>
internal sealed class ConnectionContext : IDisposable
{
    private readonly CancellationTokenSource _ended = new();
    private readonly TaskCompletionSource _takenOver = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ConnectionContext(int id, TelnetSession session, PlayerState player, string accountName)
    {
        Id = id;
        Session = session;
        Player = player;
        AccountName = accountName;
    }

    /// <summary>The connection's number, new at every login. Who the player is, is <see cref="PlayerState.Id"/>.</summary>
    public int Id { get; }

    public TelnetSession Session { get; }

    public PlayerState Player { get; }

    /// <summary>The account the player logged in with; admin rights are per account (<see cref="AdminPolicy"/>).</summary>
    public string AccountName { get; }

    /// <summary>What the player typed that hasn't run yet; the <see cref="InputPulse"/> runs it.</summary>
    public TypedLines Input { get; } = new();

    /// <summary>The rest of a line of several commands, cut at ';'; the <see cref="InputPulse"/> runs it.</summary>
    public CommandChain Chain { get; } = new();

    /// <summary>
    /// Cancelled when the player quits or dies, the session stops or another connection takes the character over: nothing more
    /// they typed runs.
    /// </summary>
    public CancellationToken Ended => _ended.Token;

    public void End() => _ended.Cancel();

    /// <summary>
    /// Where the player goes when this has ended: to the main menu after quitting, and there by way of
    /// <see cref="ConnectionState.Dead"/> after dying. Whatever else ends it closes the connection.
    /// </summary>
    public ConnectionState LeadsTo { get; private set; } = ConnectionState.Close;

    /// <summary>Ends this because the player leaves the game. Under the <see cref="GameStateGate"/>.</summary>
    public void Quit()
    {
        LeadsTo = ConnectionState.MainMenu;
        End();
    }

    /// <summary>Ends this because the character died. Under the <see cref="GameStateGate"/>.</summary>
    public void Die()
    {
        LeadsTo = ConnectionState.Dead;
        End();
    }

    /// <summary>Done when another connection has taken the character over.</summary>
    public Task TakenOver => _takenOver.Task;

    /// <summary>Ends the connection because another one has the character now.</summary>
    public void EndTakenOver()
    {
        End();
        _takenOver.TrySetResult();
    }

    /// <summary>Once the connection has left the game.</summary>
    public void Dispose() => _ended.Dispose();

    /// <summary>Queues a typed line for the <see cref="InputPulse"/>; past <see cref="TypedLines.Max"/> it is dropped.</summary>
    public void Typed(string line)
    {
        if (!Input.TryAdd(line))
        {
            Session.SendLine("You have typed too much; that line was dropped.");
        }
    }
}
