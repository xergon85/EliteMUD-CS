using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>
/// The one way to leave the game, for a quit, a death, the idle count and a shutdown, with or without a connection: out of the
/// world at once, and offline once a save has worked. Until then the character is online, so a login gets the live one
/// back (<see cref="CallOff"/>) and they can't be deleted, and every tick tries a save that failed again
/// (<see cref="TryAgain"/>). Everything here is called under the <see cref="GameStateGate"/>.
/// </summary>
internal sealed class Departures(
    IWorldState world,
    ConnectionRegistry connections,
    CharacterSaveQueue saves,
    GameStateGate gate,
    ILogger<Departures> log) : IWayOut
{
    private readonly Dictionary<PlayerState, Departure> _leaving = new(ReferenceEqualityComparer.Instance);

    /// <summary>Everyone who has left the world and isn't saved yet.</summary>
    public IReadOnlyCollection<Departure> All => _leaving.Values;

    public bool IsLeaving(PlayerState player) => _leaving.ContainsKey(player);

    /// <summary>
    /// The player leaves the world and any fight, and the save is queued. Nothing more they typed runs, and a connection
    /// they have parts from them after the first try (<see cref="TelnetServer"/>). One who is leaving already goes on doing so.
    /// </summary>
    public Departure Leave(PlayerState player)
    {
        if (_leaving.TryGetValue(player, out var already))
        {
            return already;
        }

        var departure = new Departure(player);
        _leaving.Add(player, departure);
        connections.Find(player)?.End();
        world.Population.Leave(player);
        Try(departure);
        return departure;
    }

    /// <summary>
    /// The same for one who died, and their connection knows why. It still finds them until they are offline, which takes
    /// the gate, so what killed them can be sent after this.
    /// </summary>
    public void LeaveDead(PlayerState player)
    {
        connections.Find(player)?.Die();
        Leave(player);
    }

    /// <summary>
    /// The player is back before the save has worked: whatever becomes of it, it doesn't take them offline any more. The
    /// caller puts them back in the world. A new save is asked for, since the last one has failed or still can, and nobody
    /// here tries it again.
    /// </summary>
    public void CallOff(PlayerState player)
    {
        if (_leaving.Remove(player))
        {
            player.SaveRequested = true;
        }
    }

    /// <summary>Saves those again whose last try failed. Once per tick.</summary>
    public void TryAgain()
    {
        foreach (var departure in _leaving.Values.Where(departure => departure.HasFailed).ToList())
        {
            Try(departure);
        }
    }

    private void Try(Departure departure)
    {
        departure.HasFailed = false;
        departure.Attempt = SaveAsync(departure);
    }

    private async Task SaveAsync(Departure departure)
    {
        var player = departure.Player;
        var saved = false;
        try
        {
            // The queue logs a save that fails
            saved = await saves.QueueSaveAndWaitAsync(player, CancellationToken.None);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "[Leaving] The save of {Player} couldn't be queued", player.Name);
        }

        using (await gate.EnterAsync(CancellationToken.None))
        {
            // Back in the game, and perhaps leaving anew: then only the new departure's save counts
            if (_leaving.GetValueOrDefault(player) != departure)
            {
                return;
            }

            if (!saved)
            {
                departure.HasFailed = true;
                return;
            }

            _leaving.Remove(player);
            connections.GoOffline(player);
            departure.IsSaved();
        }
    }
}

/// <summary>One time a player leaves, until it is saved or called off.</summary>
internal sealed class Departure(PlayerState player)
{
    private readonly TaskCompletionSource _saved = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public PlayerState Player { get; } = player;

    /// <summary>The latest try to save them. Done when it has worked or failed; it never throws.</summary>
    public Task Attempt { get; set; } = Task.CompletedTask;

    /// <summary>Whether the latest try failed, so that the next tick tries again.</summary>
    public bool HasFailed { get; set; }

    /// <summary>Done when they are saved and offline; never, if they come back first.</summary>
    public Task Saved => _saved.Task;

    public void IsSaved() => _saved.TrySetResult();
}
