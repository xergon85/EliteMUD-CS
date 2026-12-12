using EliteMud.Game;

namespace EliteMud.Server;

internal sealed class ConnectionContext : IDisposable
{
    private readonly CancellationTokenSource _ended = new();

    public ConnectionContext(int id, TelnetSession session, PlayerState player, int characterId, string accountName)
    {
        Id = id;
        Session = session;
        Player = player;
        CharacterId = characterId;
        AccountName = accountName;
    }

    public int Id { get; }

    public TelnetSession Session { get; }

    public PlayerState Player { get; }
    
    public int CharacterId { get; }

    /// <summary>The account the player logged in with; admin rights are per account (<see cref="AdminPolicy"/>).</summary>
    public string AccountName { get; }

    /// <summary>What the player typed that hasn't run yet; the <see cref="InputPulse"/> runs it.</summary>
    public TypedLines Input { get; } = new();

    /// <summary>The rest of a line of several commands, cut at ';'; the <see cref="InputPulse"/> runs it.</summary>
    public CommandChain Chain { get; } = new();

    /// <summary>Cancelled when the player quits or the session stops: nothing more they typed runs.</summary>
    public CancellationToken Ended => _ended.Token;

    public void End() => _ended.Cancel();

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
