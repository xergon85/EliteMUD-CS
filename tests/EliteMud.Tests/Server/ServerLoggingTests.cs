using EliteMud.Server;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Server;

/// <summary>
/// The server logs to the console and to log/elitemud-YYYYMMDD.log, one file a day, the last 14 kept
/// (docs/intents/09-one-logger.md).
/// </summary>
[Collection(ConsoleOutput.Name)]
public sealed class ServerLoggingTests : IDisposable
{
    private const string TimeAndLevel = @"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} \[INF\] ";

    private readonly string _folder = Directory.CreateTempSubdirectory("elitemud-log-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string TodaysFile => Path.Combine(_folder, $"elitemud-{DateTime.Now:yyyyMMdd}.log");

    [Fact]
    public void ALine_ShowsOnTheConsole_AndIsInTheDaysFile_WithTimeAndLevel()
    {
        var console = Capture(() => Log(log => log.LogInformation("Database initialized at {Path}", "elitemud.db")));

        Assert.Matches(TimeAndLevel + "Database initialized at elitemud.db$", Assert.Single(Lines(console)));
        Assert.Matches(TimeAndLevel + "Database initialized at elitemud.db$", Assert.Single(File.ReadAllLines(TodaysFile)));
    }

    [Fact]
    public void AnError_KeepsItsStackTrace()
    {
        var console = Capture(() => Log(log => log.LogError(Thrown(), "Saving character {CharacterId} failed", 7)));

        Assert.Contains("[ERR] Saving character 7 failed", console);
        Assert.Contains($"at {typeof(ServerLoggingTests).FullName}.{nameof(Thrown)}", console);
        Assert.Contains($"at {typeof(ServerLoggingTests).FullName}.{nameof(Thrown)}", File.ReadAllText(TodaysFile));
    }

    [Fact]
    public void Debug_IsOff()
    {
        var console = Capture(() => Log(log =>
        {
            log.LogDebug("[Regen] Tick #{Tick}", 1);
            log.LogInformation("Shown");
        }));

        Assert.DoesNotContain("[Regen]", console);
        Assert.DoesNotContain("[Regen]", File.ReadAllText(TodaysFile));
    }

    [Fact]
    public void ARestart_AppendsToTheSameDaysFile()
    {
        Capture(() =>
        {
            Log(log => log.LogInformation("First run"));
            Log(log => log.LogInformation("Second run"));
        });

        var lines = File.ReadAllLines(TodaysFile);
        Assert.Equal(2, lines.Length);
        Assert.EndsWith("First run", lines[0]);
        Assert.EndsWith("Second run", lines[1]);
    }

    [Fact]
    public void EachDayHasItsOwnFile_AndOnlyTheLast14AreKept()
    {
        for (var daysAgo = 1; daysAgo <= 20; daysAgo++)
        {
            File.WriteAllText(Path.Combine(_folder, $"elitemud-{DateTime.Now.AddDays(-daysAgo):yyyyMMdd}.log"), "old");
        }

        Capture(() => Log(log => log.LogInformation("Today")));

        var expected = Enumerable.Range(0, 14)
            .Select(daysAgo => $"elitemud-{DateTime.Now.AddDays(-daysAgo):yyyyMMdd}.log")
            .Order();
        Assert.Equal(expected, Directory.GetFiles(_folder).Select(Path.GetFileName).Order());
    }

    private void Log(Action<ILogger> write)
    {
        using var factory = ServerLogging.CreateFactory(_folder);
        write(factory.CreateLogger<ServerLoggingTests>());
    }

    private static string Capture(Action action)
    {
        var console = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);
        try
        {
            action();
            return output.ToString();
        }
        finally
        {
            Console.SetOut(console);
        }
    }

    private static string[] Lines(string text) => text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private static Exception Thrown()
    {
        try
        {
            throw new InvalidOperationException("the database is gone");
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}

/// <summary>Tests that replace the console's output run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ConsoleOutput
{
    public const string Name = "Console output";
}
