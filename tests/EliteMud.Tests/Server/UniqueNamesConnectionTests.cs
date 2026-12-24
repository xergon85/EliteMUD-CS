using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using EliteMud.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EliteMud.Tests.Server;

/// <summary>
/// On the real server, as startup builds it, each connection logs in through its own database context. A shared one
/// would try one player's refused save again with the next player's.
/// </summary>
public sealed class UniqueNamesConnectionTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-connections-");
    private readonly string _contentRoot;

    public UniqueNamesConnectionTests()
    {
        _contentRoot = Directory.CreateDirectory(Path.Combine(_folder.FullName, "content")).FullName;
        foreach (var folder in new[] { "rules", "classes", "races", "progression" })
        {
            Directory.CreateSymbolicLink(
                Path.Combine(_contentRoot, folder), Path.Combine(RealWorld.RepositoryRoot, "content", folder));
        }
    }

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public async Task TwoConnections_NeverShareADatabaseContext()
    {
        using var used = new UsedContexts(_folder.Name);
        var (server, _, _) = ServerBootstrap.CreateServer(0, _contentRoot);
        using var shutdown = new CancellationTokenSource();
        var running = server.RunAsync(shutdown.Token);
        try
        {
            using var first = await Client.ConnectAsync(server.Port);
            using var second = await Client.ConnectAsync(server.Port);
            used.Take();

            await first.TypeAsync("alpha", "Did I get that right");
            var firsts = Assert.Single(used.Take());
            await second.TypeAsync("beta", "Did I get that right");
            var seconds = Assert.Single(used.Take());
            Assert.NotSame(firsts, seconds);

            // The whole login stays in the connection's own
            await RegisterAsync(first);
            Assert.Same(firsts, Assert.Single(used.Take()));
            await RegisterAsync(second);
            Assert.Same(seconds, Assert.Single(used.Take()));

            await first.TypeAsync("n", "Character name:");
            await first.TypeAsync("Thor", "correct?");
            Assert.Same(firsts, Assert.Single(used.Take()));
        }
        finally
        {
            shutdown.Cancel();
            await running;
        }
    }

    private static async Task RegisterAsync(Client client)
    {
        await client.TypeAsync("y", "Choose a password:");
        await client.TypeAsync("secret", "Confirm password:");
        await client.TypeAsync("secret", "Your choice:");
    }

    /// <summary>A telnet client that types a line and waits for the reply.</summary>
    private sealed class Client : IDisposable
    {
        private readonly TcpClient _client = new();

        public static async Task<Client> ConnectAsync(int port)
        {
            var client = new Client();
            await client._client.ConnectAsync(IPAddress.Loopback, port);
            await client.WaitForAsync("Account name:");
            return client;
        }

        public async Task TypeAsync(string line, string reply)
        {
            await _client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(line + "\r\n"));
            await WaitForAsync(reply);
        }

        private async Task WaitForAsync(string text)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var received = new StringBuilder();
            var buffer = new byte[4096];
            while (!received.ToString().Contains(text))
            {
                var read = await _client.GetStream().ReadAsync(buffer, timeout.Token);
                Assert.True(read > 0, $"Disconnected before '{text}'. Received: {received}");
                received.Append(Encoding.Latin1.GetString(buffer, 0, read));
            }
        }

        public void Dispose() => _client.Dispose();
    }

    /// <summary>The contexts that ran a command on the database in that folder, from EF Core's own diagnostics.</summary>
    private sealed class UsedContexts : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly string _folder;
        private readonly ConcurrentQueue<DbContext> _contexts = new();
        private readonly ConcurrentBag<IDisposable> _subscriptions = new();

        public UsedContexts(string folder)
        {
            _folder = folder;
            _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        /// <summary>The contexts used since the last call, each once.</summary>
        public IReadOnlyList<DbContext> Take()
        {
            var taken = new List<DbContext>();
            while (_contexts.TryDequeue(out var context))
            {
                if (!taken.Contains(context))
                {
                    taken.Add(context);
                }
            }

            return taken;
        }

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == DbLoggerCategory.Name)
            {
                _subscriptions.Add(listener.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> entry)
        {
            if (entry.Value is CommandEventData { Context: { } context } command
                && command.Command.Connection?.DataSource.Contains(_folder) == true)
            {
                _contexts.Enqueue(context);
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void Dispose()
        {
            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }
        }
    }
}
