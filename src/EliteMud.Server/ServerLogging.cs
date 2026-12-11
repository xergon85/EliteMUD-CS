using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Serilog.Sinks.SystemConsole.Themes;

namespace EliteMud.Server;

/// <summary>
/// The one place the server's logging is set up. Game code asks for an <see cref="ILogger{T}"/>; behind it Serilog
/// writes every line, with its time and level, to the console and to log/elitemud-YYYYMMDD.log: one file a day, a
/// restart appends to it, and the last <see cref="DaysKept"/> are kept. Debug is off.
/// </summary>
internal static class ServerLogging
{
    public const int DaysKept = 14;

    private const string Template = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}";

    /// <summary>
    /// For what is built outside the service container, such as static classes. Logs nothing until
    /// <see cref="Start"/>.
    /// </summary>
    public static ILoggerFactory Factory { get; private set; } = NullLoggerFactory.Instance;

    public static void Start(string logFolder) => Factory = CreateFactory(logFolder);

    /// <summary>
    /// For "--validate": the lines of loading the content are printed as they were, among the report, and not kept.
    /// </summary>
    public static void StartForValidate() =>
        Factory = new SerilogLoggerFactory(
            new LoggerConfiguration()
                .WriteTo.Console(outputTemplate: "{Message:lj}{NewLine}", theme: ConsoleTheme.None)
                .CreateLogger(),
            dispose: true);

    /// <summary>Write out what is still buffered and close the file.</summary>
    public static void Stop()
    {
        Factory.Dispose();
        Factory = NullLoggerFactory.Instance;
    }

    internal static ILoggerFactory CreateFactory(string logFolder) =>
        new SerilogLoggerFactory(
            new LoggerConfiguration()
                .MinimumLevel.Information()
                // Every SQL statement EF Core runs
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
                .WriteTo.Console(outputTemplate: Template)
                .WriteTo.File(
                    Path.Combine(logFolder, "elitemud-.log"),
                    outputTemplate: Template,
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: DaysKept)
                .CreateLogger(),
            dispose: true);
}
