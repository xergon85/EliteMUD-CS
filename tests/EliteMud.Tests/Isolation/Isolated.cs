using System.Diagnostics;
using System.Reflection;

namespace EliteMud.Tests.Isolation;

/// <summary>
/// Runs a test's body in a process of its own, for one that could hang or bring its process down if what it tests
/// is broken: a formula that loops or recurses without end. The test fails if the body fails, if the process ends any
/// other way, or if it hasn't ended by the deadline, when it is killed.
/// </summary>
internal static class Isolated
{
    private const string Verb = "isolated";
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Run <paramref name="method"/> of a new <typeparamref name="TTest"/> (disposed after, if it is disposable) with
    /// these arguments, in a process of its own, and wait for it.
    /// </summary>
    public static async Task Run<TTest>(string method, params string[] arguments) where TTest : new()
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        foreach (var argument in new[] { typeof(Isolated).Assembly.Location, Verb, typeof(TTest).FullName!, method }
                     .Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(Deadline);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            Assert.Fail($"{method} didn't end within {Deadline.TotalSeconds} seconds.\n{await output}{await errors}");
        }

        Assert.True(process.ExitCode == 0,
            $"{method} ended with exit code {process.ExitCode}.\n{await output}{await errors}");
    }

    /// <summary>The test assembly's entry point: "isolated Type Method arguments..." runs that body; nothing else does.</summary>
    public static async Task<int> Main(string[] arguments)
    {
        if (arguments is not [Verb, var typeName, var methodName, .. var rest])
        {
            return 0;
        }

        try
        {
            var type = typeof(Isolated).Assembly.GetType(typeName, throwOnError: true)!;
            var method = type.GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                         ?? throw new MissingMethodException(typeName, methodName);
            var test = Activator.CreateInstance(type)!;
            try
            {
                if (method.Invoke(test, rest.Cast<object>().ToArray()) is Task task)
                {
                    await task;
                }
            }
            finally
            {
                (test as IDisposable)?.Dispose();
            }

            return 0;
        }
        catch (Exception error)
        {
            await Console.Error.WriteLineAsync(
                (error is TargetInvocationException { InnerException: { } inner } ? inner : error).ToString());
            return 1;
        }
    }
}
