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
        ILogger<TelnetServer> log,
        ILogger<TelnetSession> sessionLog)
    {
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

        // The shutdown ends every connection's reading, and a player's leaving tells them and saves them, once. Those
        // without a connection have nobody to do that for them
        var closing = Task.WhenAll(_openConnections.Keys.Append(LeaveLinklessAsync()));
        if (await Task.WhenAny(closing, Task.Delay(ShutdownTimeout)) != closing)
        {
            _log.LogWarning("Shutdown timeout reached, some players may not have been saved");
        }

        _log.LogInformation("Server shutdown complete");
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        // Get client IP address
        var clientEndPoint = client.Client.RemoteEndPoint as System.Net.IPEndPoint;
        var clientIp = clientEndPoint?.Address.ToString() ?? "unknown";

        await using var networkStream = client.GetStream();
        var session = new TelnetSession(networkStream, _sessionLog);
        var connectionId = Interlocked.Increment(ref _nextConnectionId);

        ConnectionContext? context = null;
        var sessionData = new SessionData { IpAddress = clientIp };

        // Create a scope for this client connection to get scoped services: its own database context, which the login
        // and the character repository use
        await using var scope = _serviceProvider.CreateAsyncScope();
        var authHandler = scope.ServiceProvider.GetRequiredService<AuthenticationHandler>();
        var characterRepository = scope.ServiceProvider.GetRequiredService<ICharacterRepository>();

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

            // Authentication and character selection loop
            var echoOff = false;
            while (!cancellationToken.IsCancellationRequested && sessionData.State != ConnectionState.Playing)
            {
                var line = await session.ReadLineAsync(cancellationToken);
                if (line is null)
                {
                    return; // Client disconnected
                }

                // With echo off the client doesn't echo the Enter either, so end the line for it
                if (echoOff)
                {
                    await session.SendAsync("\r\n", cancellationToken);
                }

                var (nextState, message, updatedSession) = await authHandler.ProcessInputAsync(
                    line, 
                    sessionData, 
                    cancellationToken);

                sessionData = updatedSession;
                sessionData.State = nextState;

                // Don't show passwords while they're typed (security issue #2)
                var wantEchoOff = IsPasswordState(nextState);
                if (wantEchoOff != echoOff)
                {
                    await session.SetEchoAsync(enabled: !wantEchoOff, cancellationToken);
                    echoOff = wantEchoOff;
                }

                if (!string.IsNullOrEmpty(message))
                {
                    await session.SendLineAsync(message, cancellationToken);
                }

                // Handle close state
                if (nextState == ConnectionState.Close)
                {
                    return;
                }

                // If we've reached Playing state, break out of auth loop
                if (nextState == ConnectionState.Playing)
                {
                    break;
                }
            }

            if (sessionData.SelectedCharacterId == null)
            {
                await session.SendLineAsync("Error: No character selected.", cancellationToken);
                return;
            }

            // From here until they are in the world, nobody else can enter with the character or delete them
            var characterId = sessionData.SelectedCharacterId.Value;
            using (await _characterLocks.EnterAsync(characterId, cancellationToken))
            {
                // Entering the game changes game state: one thing at a time (#61)
                using (await _gate.EnterAsync(cancellationToken))
                {
                    if (_connectionRegistry.FindOnline(characterId) is { } live)
                    {
                        context = new ConnectionContext(connectionId, session, live, sessionData.AccountUsername!);
                        TakeOver(context);
                        await LookAroundAsync(context, cancellationToken);
                    }
                }

                if (context is null)
                {
                    var character = await characterRepository.GetByIdAsync(characterId, cancellationToken);
                    if (character == null)
                    {
                        await session.SendLineAsync("Error: Character not found.", cancellationToken);
                        return;
                    }

                    using (await _gate.EnterAsync(cancellationToken))
                    {
                        var player = CharacterMapper.ToPlayerState(character, _worldState, _affects, _log);
                        _worldState.Population.Enter(player, player.RoomId);

                        context = new ConnectionContext(connectionId, session, player, sessionData.AccountUsername!);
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
            // The quit, a command that failed or a takeover ended the connection, and has been logged
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "[Session {ConnectionId}] Error", connectionId);
        }
        finally
        {
            if (context is not null)
            {
                // Whatever stopped the reading, nothing more the player typed may run
                context.End();
                await EndInGameAsync(context, shutdown: cancellationToken);
                context.Dispose();
            }

            // Last words (goodbye, ban message) are still queued; send them before the socket closes
            await session.CloseAsync();
            client.Close();
        }
    }

    /// <summary>
    /// Gives the live character of this connection to it: whoever played them is told and disconnected, and the
    /// character stays as they are. One who was leaving, and so in no room, comes back to theirs. One who is linkless is
    /// reconnected. Under the gate. Legacy: interpreter.c:1460-1552
    /// </summary>
    private void TakeOver(ConnectionContext context)
    {
        var player = context.Player;
        var old = _connectionRegistry.Find(player);
        _connectionRegistry.Add(context);
        if (old is null)
        {
            _log.LogInformation("[Session {ConnectionId}] {Player} has reconnected", context.Id, player.Name);
            context.Session.SendLine("Reconnecting.");
            _act.ToNotChar(player, "$n has reconnected.");
            return;
        }

        // One who quit has said goodbye already
        if (!old.Ended.IsCancellationRequested)
        {
            old.Session.SendLine("This body has been usurped!");
            old.Session.SendLine("Multiple login detected -- disconnecting.");
        }

        old.EndTakenOver();

        if (!_worldState.Population.IsInGame(player))
        {
            _worldState.Population.Enter(player, player.RoomId);
        }

        _log.LogInformation(
            "[Session {ConnectionId}] {Player} taken over from session {OldConnectionId}",
            context.Id, player.Name, old.Id);
        context.Session.SendLine("You take over your own body, already in use!");
        _act.ToNotChar(player, TakenOverInRoom);
    }

    private async Task LookAroundAsync(ConnectionContext context, CancellationToken cancellationToken) =>
        await _commandRouter.HandleAsync(new CommandRequest("look", null, null), context, cancellationToken);

    /// <summary>
    /// A connection in the game ends. The character leaves only if the player quit or the server shuts down; whatever
    /// else ended it, they only lose the link. Decided under the gate, since a quit may still have been running when the
    /// reading stopped.
    /// </summary>
    private async Task EndInGameAsync(ConnectionContext context, CancellationToken shutdown)
    {
        bool shuttingDown;
        using (await _gate.EnterAsync(CancellationToken.None))
        {
            shuttingDown = shutdown.IsCancellationRequested;
            if (!context.HasQuit && !shuttingDown)
            {
                LoseLink(context);
                return;
            }
        }

        await LeaveAsync(context, shuttingDown);
    }

    /// <summary>
    /// The connection's character stays in the world, and in any fight, without a connection, and is saved. A connection
    /// that was taken over leaves the character alone. Under the gate, so nobody waits for the save here; one that fails
    /// is tried again by the tick. Legacy: comm.c:1378-1384
    /// </summary>
    private void LoseLink(ConnectionContext context)
    {
        var player = context.Player;
        if (_connectionRegistry.Find(player) != context)
        {
            return;
        }

        _log.LogInformation("[Session {ConnectionId}] {Player} lost link", context.Id, player.Name);
        _connectionRegistry.LoseLink(context);
        var saving = _saveQueue.QueueSaveAndWaitAsync(player, CancellationToken.None);
        _ = GameTickService.RetryIfFailedAsync(saving, player, _gate, _log);
        _act.ToNotChar(player, "$n has lost $s link.");
    }

    /// <summary>
    /// At a shutdown, everyone in the world without a connection leaves and is saved. After the shutdown has begun nobody
    /// becomes linkless any more, so whoever does before this gets the gate is found here.
    /// </summary>
    private async Task LeaveLinklessAsync()
    {
        try
        {
            var saving = new List<Task<bool>>();
            using (await _gate.EnterAsync(CancellationToken.None))
            {
                var population = _worldState.Population;
                var linkless = population.Players.Where(player => _connectionRegistry.Find(player) is null).ToList();
                foreach (var player in linkless)
                {
                    population.Leave(player);
                    saving.Add(_saveQueue.QueueSaveAndWaitAsync(player, CancellationToken.None));
                }
            }

            // Outside the gate, which the saves need. The queue logs a save that fails
            await Task.WhenAll(saving);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Error while saving the players without a connection");
        }
    }

    /// <summary>
    /// The connection's character leaves: out of the room and any fight at once, then saved, and only then offline. A
    /// connection that was taken over, before this or during the save, leaves the character alone. Not cancellable, so a
    /// shutdown still saves (#61).
    /// </summary>
    private async Task LeaveAsync(ConnectionContext context, bool shuttingDown)
    {
        try
        {
            Task<bool> saving;
            using (await _gate.EnterAsync(CancellationToken.None))
            {
                if (_connectionRegistry.Find(context.Player) != context)
                {
                    return;
                }

                if (shuttingDown)
                {
                    context.Session.SendLine("\n\n*** SERVER SHUTTING DOWN ***");
                }

                _worldState.Population.Leave(context.Player);
                saving = _saveQueue.QueueSaveAndWaitAsync(context.Player, CancellationToken.None);
            }

            // Outside the gate, which the save needs. The queue logs a save that fails. Once taken over, the character is
            // the new connection's to save, and this one closes without waiting for the storage
            if (await Task.WhenAny(saving, context.TakenOver) != saving)
            {
                return;
            }

            var saved = await saving;
            if (shuttingDown)
            {
                context.Session.SendLine(saved
                    ? "Your character has been saved. Goodbye!"
                    : "Your character could not be saved. Goodbye!");
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "[Session {ConnectionId}] Error while {Player} left", context.Id, context.Player.Name);
        }
        finally
        {
            // Whatever became of the save, the character must not stay online for good
            using (await _gate.EnterAsync(CancellationToken.None))
            {
                _connectionRegistry.Remove(context);
            }
        }
    }

    /// <summary>States whose prompt asks for a password, so the client must not echo the input.</summary>
    internal static bool IsPasswordState(ConnectionState state) =>
        state is ConnectionState.GetPassword or ConnectionState.GetNewPassword or ConnectionState.ConfirmNewPassword;
}
