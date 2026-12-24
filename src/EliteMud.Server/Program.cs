using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        // Check the world content and exit; the exit code is the number of errors (0 = clean)
        var validate = args.Contains("--validate");
        if (validate)
        {
            ServerLogging.StartForValidate();
        }
        else
        {
            ServerLogging.Start(ServerBootstrap.LogFolder);
        }

        try
        {
            return validate ? Math.Min(ServerBootstrap.ValidateContent(), 125) : await RunAsync(args);
        }
        finally
        {
            ServerLogging.Stop();
        }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        var log = ServerLogging.Factory.CreateLogger(typeof(Program));
        var port = ServerBootstrap.TryParsePort(args) ?? ServerBootstrap.DefaultPort;
        using var cancellationTokenSource = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellationTokenSource.Cancel();
        };

        TelnetServer server;
        GameTickService tickService;
        InputPulse inputPulse;
        try
        {
            (server, tickService, inputPulse) = ServerBootstrap.CreateServer(port);
        }
        catch (Exception ex) when (ex is ContentConfigurationException or OldDatabaseException)
        {
            // Fail fast with a clear message instead of a stack trace
            log.LogCritical("Server not started: {Reason}", ex.Message);
            return 1;
        }

        log.LogInformation("EliteMUD Telnet server listening on {Port}.", port);

        // Start the game tick service in background
        var tickTask = Task.Run(() => tickService.RunAsync(cancellationTokenSource.Token), cancellationTokenSource.Token);
        var inputTask = Task.Run(() => inputPulse.RunAsync(cancellationTokenSource.Token), cancellationTokenSource.Token);

        // Run the server (blocks until cancellation)
        await server.RunAsync(cancellationTokenSource.Token);

        // Wait for the tick service and the input pulse to complete
        await tickTask;
        await inputTask;
        return 0;
    }
}
