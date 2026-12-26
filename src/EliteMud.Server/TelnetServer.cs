using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using EliteMud.Application.Affects;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session;
using EliteMud.Application.Session.Authentication;
using EliteMud.Application.Session.Login;
using EliteMud.Application.World;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

internal sealed class TelnetServer
{
    /// <summary>What a room sees when one of its players is taken over by another connection, as in legacy.</summary>
    private const string TakenOverInRoom =
        "$n suddenly keels over in pain, surrounded by a white aura...\r\n" +
        "$n's body has been taken over by a new spirit!";

    /// <summary>How long a shutdown waits for the connections to save their characters and close.</summary>
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    /// <summary>When a shutdown tells a player that saving didn't work: just before it stops waiting.</summary>
    private static readonly TimeSpan LastWordsAfter = TimeSpan.FromSeconds(4.5);

    /// <summary>How long a shutdown waits before it tries a failed save again. The tick, as often, has stopped.</summary>
    private static readonly TimeSpan TryAgainAfter = TimeSpan.FromSeconds(2);

    private readonly TcpListener _listener;
    private readonly ConcurrentDictionary<Task, bool> _openConnections = new();
    private readonly CharacterLocks _characterLocks;
    private readonly ActMessenger _act;
    private readonly PromptCatalog _promptCatalog;
    private readonly CommandRouter _commandRouter;
    private readonly GameStateGate _gate;
    private int _nextConnectionId;
    private readonly ConnectionRegistry _connectionRegistry;
    private readonly IServiceProvider _serviceProvider;
    private readonly IpBanService _ipBanService;
    private readonly IWorldState _worldState;
    private readonly AffectDefinitions _affects;
    private readonly CharacterSaveQueue _saveQueue;
    private readonly Departures _departures;
    private readonly ILogger<TelnetServer> _log;
    private readonly ILogger<TelnetSession> _sessionLog;

    public TelnetServer(
        IPAddress address,
        int port,
        PromptCatalog promptCatalog,
        CommandRouter commandRouter,
        ConnectionRegistry connectionRegistry,
        IServiceProvider serviceProvider,
        IpBanService ipBanService,
        IWorldState worldState,
        AffectDefinitions affects,
        CharacterSaveQueue saveQueue,
        GameStateGate gate,
        CharacterLocks characterLocks,
        ActMessenger act,
        Departures departures,
        ILogger<TelnetServer> log,
        ILogger<TelnetSession> sessionLog)
    {
        _departures = departures;
        _characterLocks = characterLocks;
        _act = act;
        _log = log;
        _sessionLog = sessionLog;
        _gate = gate;
        _listener = new TcpListener(address, port);
        _promptCatalog = promptCatalog;
        _commandRouter = commandRouter;
        _connectionRegistry = connectionRegistry;
        _serviceProvider = serviceProvider;
        _ipBanService = ipBanService;
        _worldState = worldState;
        _affects = affects;
        _saveQueue = saveQueue;
    }

    /// <summary>The port it listens on once running, also when it was given port 0 (tests).</summary>
    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        _listener.Start();

        try
        {
            await AcceptAsync(cancellationToken);
            await ShutdownGracefullyAsync();
        }
        finally
        {
            _listener.Stop();
        }
    }

    /// <summary>
    /// Takes connections until the shutdown, whether it comes during the wait for one or just after one arrived.
    /// </summary>
    private async Task AcceptAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(cancellationToken);
                var connection = HandleClientAsync(client, cancellationToken);
                _openConnections[connection] = true;
                _ = connection.ContinueWith(
                    closed => _openConnections.TryRemove(closed, out _), TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown
        }
    }
    
    private async Task ShutdownGracefullyAsync()
    {
        _log.LogInformation("=== Server shutdown initiated ===");
        _log.LogInformation("Saving {Count} connected players...", _connectionRegistry.Count);

        var stop = new CancellationTokenSource();
        var leaving = LeaveEveryoneAsync(stop.Token);
        if (await Task.WhenAny(leaving, Task.Delay(ShutdownTimeout)) != leaving)
        {
            _log.LogWarning("Shutdown timeout reached, some players may not have been saved");
        }

        stop.Cancel();
        _log.LogInformation("Server shutdown complete");
    }

    /// <summary>
    /// Everyone leaves and is saved, and every connection closes. The shutdown ends each connection's reading, and its
    /// player leaves from there; those without a connection leave here. After the shutdown has begun nobody becomes
    /// linkless any more, so whoever does before this gets the gate is found. Goes on until all is done or it is stopped,
    /// trying failed saves again.
    /// </summary>
    private async Task LeaveEveryoneAsync(CancellationToken stop)
    {
        try
        {
            using (await _gate.EnterAsync(stop))
            {
                foreach (var player in _worldState.Population.Players
                             .Where(player => _connectionRegistry.Find(player) is null).ToList())
                {
                    _departures.Leave(player);
                }
            }

            while (true)
            {
                Task everyone;
                using (await _gate.EnterAsync(stop))
                {
                    var connections = _openConnections.Keys.ToList();
                    if (_departures.All.Count == 0 && connections.All(connection => connection.IsCompleted))
                    {
                        return;
                    }

                    _departures.TryAgain();
                    everyone = Task.WhenAll(connections.Concat(_departures.All.Select(departure => departure.Saved)));
                }

                await Task.WhenAny(everyone, Task.Delay(TryAgainAfter, stop));
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Out of time
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Error while everyone left at the shutdown");
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        // Get client IP address
        var clientEndPoint = client.Client.RemoteEndPoint as System.Net.IPEndPoint;
        var clientIp = clientEndPoint?.Address.ToString() ?? "unknown";

        await using var networkStream = client.GetStream();
        var session = new TelnetSession(networkStream, _sessionLog);
        var connectionId = Interlocked.Increment(ref _nextConnectionId);

        var sessionData = new SessionData { IpAddress = clientIp };

        // Create a scope for this client connection to get scoped services: its own database context, which the login
        // and the menus use
        await using var scope = _serviceProvider.CreateAsyncScope();
        var authHandler = scope.ServiceProvider.GetRequiredService<AuthenticationHandler>();

        try
        {
            _log.LogInformation("[Session {ConnectionId}] Client connected from {ClientIp}", connectionId, clientIp);
            
            // Check if IP is banned before allowing connection
            if (_ipBanService.IsBanned(clientIp))
            {
                var banTime = _ipBanService.GetRemainingBanTime(clientIp);
                var banMessage = banTime.HasValue 
                    ? $"Your IP address is banned. Please try again in {banTime.Value.TotalMinutes:F0} minutes.\n"
                    : "Your IP address is banned.\n";
                
                await session.SendLineAsync(banMessage, cancellationToken);
                return;
            }

            // Send welcome message
            await session.SendLineAsync(_promptCatalog.GetWelcomeMessage(), cancellationToken);
            await session.SendLineAsync(_promptCatalog.GetAccountNamePrompt(), cancellationToken);

            // The login and the menus, then the game, and after a quit or a death the menus again
            while (await ChooseCharacterAsync(session, sessionData, authHandler, cancellationToken) is { } characterId)
            {
                sessionData.State = await PlayAsync(
                    connectionId, session, characterId, sessionData.AccountUsername!, cancellationToken);
                if (sessionData.State == ConnectionState.Close)
                {
                    break;
                }

                if (sessionData.State == ConnectionState.Dead)
                {
                    // What they typed until now was for the fight, and an empty line among it would lead to the menu
                    session.DiscardInput();
                    session.SendLine(_promptCatalog.GetDeadPrompt());
                }
                else
                {
                    session.SendLine(_promptCatalog.GetMainMenu());
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "[Session {ConnectionId}] Error", connectionId);
        }
        finally
        {
            // Last words (goodbye, ban message) are still queued; send them before the socket closes
            await session.CloseAsync();
            client.Close();
        }
    }

    /// <summary>
    /// The login and the menus, from the state the login is in. Returns the character to play, or null when the player
    /// is done or gone, or the server shuts down.
    /// </summary>
    private static async Task<int?> ChooseCharacterAsync(
        TelnetSession session, SessionData login, AuthenticationHandler authHandler, CancellationToken cancellationToken)
    {
        var echoOff = false;
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await session.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                return null; // Client disconnected
            }

            // With echo off the client doesn't echo the Enter either, so end the line for it
            if (echoOff)
            {
                await session.SendAsync("\r\n", cancellationToken);
            }

            (login.State, var message, _) = await authHandler.ProcessInputAsync(line, login, cancellationToken);

            // Don't show passwords while they're typed (security issue #2)
            var wantEchoOff = IsPasswordState(login.State);
            if (wantEchoOff != echoOff)
            {
                await session.SetEchoAsync(enabled: !wantEchoOff, cancellationToken);
                echoOff = wantEchoOff;
            }

            if (!string.IsNullOrEmpty(message))
            {
                await session.SendLineAsync(message, cancellationToken);
            }

            switch (login.State)
            {
                case ConnectionState.Close:
                    return null;
                case ConnectionState.Playing:
                    return login.SelectedCharacterId
                        ?? throw new InvalidOperationException("Entering the game without a character");
            }
        }

        return null;
    }

    /// <summary>
    /// One time in the game, from entering it until the connection and the character part. Returns where the player goes
    /// from there (<see cref="EndInGameAsync"/>).
    /// </summary>
    private async Task<ConnectionState> PlayAsync(
        int connectionId, TelnetSession session, int characterId, string accountName, CancellationToken cancellationToken)
    {
        ConnectionContext? context = null;
        var next = ConnectionState.Close;
        try
        {
            // From here until they are in the world, nobody else can enter with the character or delete them
            using (await _characterLocks.EnterAsync(characterId, cancellationToken))
            {
                // Entering the game changes game state: one thing at a time (#61)
                using (await _gate.EnterAsync(cancellationToken))
                {
                    if (_connectionRegistry.FindOnline(characterId) is { } live)
                    {
                        context = new ConnectionContext(connectionId, session, live, accountName);
                        TakeOver(context);
                        await LookAroundAsync(context, cancellationToken);
                    }
                }

                if (context is null)
                {
                    var character = await ReadSavedAsync(characterId, cancellationToken);
                    if (character == null)
                    {
                        await session.SendLineAsync("Error: Character not found.", cancellationToken);
                        return ConnectionState.Close;
                    }

                    using (await _gate.EnterAsync(cancellationToken))
                    {
                        var player = CharacterMapper.ToPlayerState(character, _worldState, _affects, _log);
                        _worldState.Population.Enter(player, player.RoomId);

                        context = new ConnectionContext(connectionId, session, player, accountName);
                        _connectionRegistry.Add(context);
                        await LookAroundAsync(context, cancellationToken);
                    }
                }
            }

            // What the player types is run by the InputPulse, until they quit or disconnect
            using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, context.Ended);
            while (!reading.IsCancellationRequested)
            {
                var gameLine = await context.Session.ReadLineAsync(reading.Token);
                if (gameLine is null)
                {
                    break; // Client disconnected
                }

                context.Typed(gameLine);
            }
        }
        catch (OperationCanceledException) when (context?.Ended.IsCancellationRequested == true)
        {
            // The quit, a death, a command that failed or a takeover ended their time in the game, and has been logged
        }
        finally
        {
            if (context is not null)
            {
                // Whatever stopped the reading, nothing more the player typed may run in the game
                context.End();
                next = await EndInGameAsync(context, shutdown: cancellationToken);

                // What they typed after the quit is for the menu, as in legacy, where the lines are the connection's
                session.GiveBack(context.Input.TakeAll(_ => true));
                context.Dispose();
            }
        }

        return next;
    }

    /// <summary>
    /// The character as saved now. In a database context of its own: one that has read the character before, for an
    /// earlier time in the game, would give them as they were then.
    /// </summary>
    private async Task<Character?> ReadSavedAsync(int characterId, CancellationToken cancellationToken)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ICharacterRepository>()
            .GetByIdAsync(characterId, cancellationToken);
    }

    /// <summary>
    /// Gives the live character of this connection to it: whoever played them is told and disconnected, and the
    /// character stays as they are. One who was leaving, and so in no room, comes back to theirs, and the leaving is off.
    /// One without a connection is reconnected. Under the gate. Legacy: interpreter.c:1460-1552
    /// </summary>
    private void TakeOver(ConnectionContext context)
    {
        var player = context.Player;
        var old = _connectionRegistry.Find(player);
        _connectionRegistry.Add(context);
        _departures.CallOff(player);
        if (!_worldState.Population.IsInGame(player))
        {
            _worldState.Population.Enter(player, player.RoomId);
        }

        if (old is null)
        {
            _log.LogInformation("[Session {ConnectionId}] {Player} has reconnected", context.Id, player.Name);
            context.Session.SendLine("Reconnecting.");
            _act.ToNotChar(player, "$n has reconnected.");
            return;
        }

        // One who quit has read "Goodbye!" already, but one who died doesn't know why the window closes
        if (!old.Ended.IsCancellationRequested || old.LeadsTo == ConnectionState.Dead)
        {
            old.Session.SendLine("This body has been usurped!");
            old.Session.SendLine("Multiple login detected -- disconnecting.");
        }

        old.EndTakenOver();
        _log.LogInformation(
            "[Session {ConnectionId}] {Player} taken over from session {OldConnectionId}",
            context.Id, player.Name, old.Id);
        context.Session.SendLine("You take over your own body, already in use!");
        _act.ToNotChar(player, TakenOverInRoom);
    }

    private async Task LookAroundAsync(ConnectionContext context, CancellationToken cancellationToken) =>
        await _commandRouter.HandleAsync(new CommandRequest("look", null, null), context, cancellationToken);

    /// <summary>
    /// A connection in the game ends. The character leaves only if the player quit, the server shuts down or they died or
    /// were idle for too long and are leaving already; whatever else ended it, they only lose the link. Decided under the
    /// gate, since a quit may still have been running when the reading stopped. A connection that was taken over, before
    /// this or during the save, leaves the character alone. Not cancellable, so a shutdown still saves (#61). Returns
    /// where the player goes: where their quit or death leads, unless somebody took the character over or the server is
    /// shutting down, which closes the connection. The character has left the world by then.
    /// </summary>
    private async Task<ConnectionState> EndInGameAsync(ConnectionContext context, CancellationToken shutdown)
    {
        ConnectionState Next() => context.TakenOver.IsCompleted || shutdown.IsCancellationRequested
            ? ConnectionState.Close
            : context.LeadsTo;

        var player = context.Player;
        bool shuttingDown;
        Departure departure;
        Task firstTry;
        using (await _gate.EnterAsync(CancellationToken.None))
        {
            // Taken over, or offline already
            if (_connectionRegistry.Find(player) != context)
            {
                return Next();
            }

            shuttingDown = shutdown.IsCancellationRequested;
            if (context.LeadsTo == ConnectionState.Close && !shuttingDown && !_departures.IsLeaving(player))
            {
                LoseLink(context);
                return ConnectionState.Close;
            }

            if (shuttingDown)
            {
                context.Session.SendLine("\n\n*** SERVER SHUTTING DOWN ***");
            }

            departure = _departures.Leave(player);
            firstTry = departure.Attempt;
        }

        // Outside the gate, which the save needs. A player who quit or died goes on after the first try, whatever
        // came of it: the character is online until a save works. At a shutdown nobody is left to try later, so the
        // window waits for one that works. Once taken over, the character is the new connection's, and this one closes
        // without waiting for the storage
        var done = shuttingDown ? Task.WhenAny(departure.Saved, Task.Delay(LastWordsAfter)) : firstTry;
        await Task.WhenAny(done, context.TakenOver);
        if (shuttingDown && !context.TakenOver.IsCompleted)
        {
            context.Session.SendLine(departure.Saved.IsCompleted
                ? "Your character has been saved. Goodbye!"
                : "Your character could not be saved. Goodbye!");
        }

        using (await _gate.EnterAsync(CancellationToken.None))
        {
            _connectionRegistry.LoseLink(context);
            return Next();
        }
    }

    /// <summary>
    /// The connection's character stays in the world, and in any fight, without a connection, and is saved. Under the
    /// gate, so nobody waits for the save here; one that fails is tried again by the tick. Legacy: comm.c:1378-1384
    /// </summary>
    private void LoseLink(ConnectionContext context)
    {
        var player = context.Player;
        _log.LogInformation("[Session {ConnectionId}] {Player} lost link", context.Id, player.Name);
        _connectionRegistry.LoseLink(context);
        var saving = _saveQueue.QueueSaveAndWaitAsync(player, CancellationToken.None);
        _ = GameTickService.RetryIfFailedAsync(saving, player, _gate, _log);
        _act.ToNotChar(player, "$n has lost $s link.");
    }

    /// <summary>States whose prompt asks for a password, so the client must not echo the input.</summary>
    internal static bool IsPasswordState(ConnectionState state) =>
        state is ConnectionState.GetPassword or ConnectionState.GetNewPassword or ConnectionState.ConfirmNewPassword;
}
