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
    private readonly TcpListener _listener;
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
        ILogger<TelnetServer> log,
        ILogger<TelnetSession> sessionLog)
    {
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
            while (!cancellationToken.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(cancellationToken);
                _ = HandleClientAsync(client, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Graceful shutdown initiated
            await ShutdownGracefullyAsync();
        }
        finally
        {
            _listener.Stop();
        }
    }
    
    private async Task ShutdownGracefullyAsync()
    {
        _log.LogInformation("=== Server shutdown initiated ===");
        _log.LogInformation("Saving {Count} connected players...", _connectionRegistry.Count);
        
        // Notify all connected players
        var disconnectTasks = new List<Task>();
        foreach (var context in _connectionRegistry.GetConnections())
        {
            disconnectTasks.Add(NotifyAndDisconnectAsync(context.Id, context));
        }
        
        // Wait for all players to be notified and saved (with timeout)
        var timeoutTask = Task.Delay(5000); // 5 second timeout
        var completedTask = await Task.WhenAny(Task.WhenAll(disconnectTasks), timeoutTask);
        
        if (completedTask == timeoutTask)
        {
            _log.LogWarning("Shutdown timeout reached, some players may not have been saved");
        }
        else
        {
            _log.LogInformation("All {Count} players saved successfully", _connectionRegistry.Count);
        }
        
        _log.LogInformation("Server shutdown complete");
    }
    
    private async Task NotifyAndDisconnectAsync(int connectionId, ConnectionContext context)
    {
        try
        {
            // Notify player of shutdown
            await context.Session.SendLineAsync("\n\n*** SERVER SHUTTING DOWN ***", CancellationToken.None);
            await context.Session.SendLineAsync("Your character has been saved. Goodbye!", CancellationToken.None);
            
            // Save player state using the save queue
            await _saveQueue.QueueSaveAndWaitAsync(context.CharacterId, context.Player, CancellationToken.None);
            _log.LogInformation("[Session {ConnectionId}] Saved character: {Player}", connectionId, context.Player.Name);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "[Session {ConnectionId}] Error during graceful disconnect", connectionId);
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

            // Load the selected character from database and create player state
            if (sessionData.SelectedCharacterId == null)
            {
                await session.SendLineAsync("Error: No character selected.", cancellationToken);
                return;
            }

            var character = await characterRepository.GetByIdAsync(sessionData.SelectedCharacterId.Value, cancellationToken);
            if (character == null)
            {
                await session.SendLineAsync("Error: Character not found.", cancellationToken);
                return;
            }

            // Entering the game changes game state: one thing at a time (#61)
            using (await _gate.EnterAsync(cancellationToken))
            {
                var player = CharacterMapper.ToPlayerState(character, connectionId, _worldState, _affects, _log);
                _worldState.Population.Enter(player, player.RoomId);

                context = new ConnectionContext(
                    connectionId, session, player, sessionData.SelectedCharacterId.Value, sessionData.AccountUsername!);
                _connectionRegistry.Add(context);

                // Auto-execute look command on entry
                var entryCommand = new CommandRequest("look", null, null);
                await _commandRouter.HandleAsync(entryCommand, context, cancellationToken);
            }

            // What the player types is run by the InputPulse, until they quit or disconnect
            using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, context.Ended);
            while (!reading.IsCancellationRequested)
            {
                var gameLine = await context.Session.ReadLineAsync(reading.Token);
                if (gameLine is null)
                {
                    _log.LogInformation(
                        "[Session {ConnectionId}] {Player} lost link", connectionId, context.Player.Name);
                    break;
                }

                context.Typed(gameLine);
            }
        }
        catch (OperationCanceledException) when (context?.Ended.IsCancellationRequested == true)
        {
            // The quit, or a command that failed, ended the connection; the pulse has logged which
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "[Session {ConnectionId}] Error", connectionId);
        }
        finally
        {
            if (context is not null)
            {
                // Whatever stopped the reading, nothing more the player typed may run while they leave
                context.End();

                // Leaving changes game state too; not cancellable, so a shutdown still saves and removes (#61)
                using (await _gate.EnterAsync(CancellationToken.None))
                {
                    // Save character state to database using the save queue (fire-and-forget, don't wait);
                    // the queue deduplicates saves
                    if (sessionData.SelectedCharacterId.HasValue)
                    {
                        await _saveQueue.QueueSaveAsync(
                            sessionData.SelectedCharacterId.Value, context.Player, CancellationToken.None);
                    }

                    _worldState.Population.Leave(context.Player);
                    _connectionRegistry.Remove(context);
                }

                context.Dispose();
            }

            // Last words (goodbye, ban message) are still queued; send them before the socket closes
            await session.CloseAsync();
            client.Close();
        }
    }

    /// <summary>States whose prompt asks for a password, so the client must not echo the input.</summary>
    internal static bool IsPasswordState(ConnectionState state) =>
        state is ConnectionState.GetPassword or ConnectionState.GetNewPassword or ConnectionState.ConfirmNewPassword;
}
