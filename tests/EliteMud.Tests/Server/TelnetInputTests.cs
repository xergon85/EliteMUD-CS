using System.Net;
using System.Net.Sockets;
using System.Text;
using EliteMud.Application.Session;
using EliteMud.Application.Session.Authentication;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Server;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Server;

/// <summary>
/// What a client sends is read into lines as legacy's process_input (comm.c:1144) reads it: several lines in one
/// write all arrive, only printable ASCII is kept, a line is at most 255 characters, and 512 bytes without a newline
/// end the connection.
/// </summary>
public sealed class TelnetInputTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly TcpClient _client = new();
    private readonly FakeLogger<TelnetSession> _log = new();
    private TcpClient? _server;
    private TelnetSession _session = null!;
    private NetworkStream _clientStream = null!;

    [Fact]
    public async Task PastedLines_AllArrive_InOrder()
    {
        await ConnectAsync();

        await SendAsync("north\r\nlook\r\nscore\r\n");

        Assert.Equal("north", await ReadLineAsync());
        Assert.Equal("look", await ReadLineAsync());
        Assert.Equal("score", await ReadLineAsync());
    }

    [Fact]
    public async Task ALineSplitOverTwoWrites_ArrivesWhole()
    {
        await ConnectAsync();

        await SendAsync("nor");
        var reading = ReadLineAsync();
        await Task.Delay(50);
        await SendAsync("th\r\n");

        Assert.Equal("north", await reading);
    }

    [Theory]
    [InlineData("tester")]
    [InlineData("TESTER")] // the same account, known by its stored spelling
    public async Task AccountNameAndPassword_InOneWrite_LogIn(string typed)
    {
        await ConnectAsync();
        await using var login = new Login();

        await SendAsync($"{typed}\r\nsecret\r\n");

        // As TelnetServer's login loop does: one line per call, each to the authentication handler
        var session = new SessionData { State = ConnectionState.GetAccountName };
        foreach (var _ in new[] { "account name", "password" })
        {
            var (state, _, updated) = await login.Handler.ProcessInputAsync((await ReadLineAsync())!, session);
            session = updated;
            session.State = state;
        }

        Assert.Equal(ConnectionState.CharacterSelection, session.State);
        Assert.Equal("tester", session.AccountUsername);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData("\r")]
    [InlineData("\n\r")]
    public async Task EveryNewline_EndsALine(string newline)
    {
        await ConnectAsync();

        await SendAsync($"north{newline}south{newline}");

        Assert.Equal("north", await ReadLineAsync());
        Assert.Equal("south", await ReadLineAsync());
    }

    [Fact]
    public async Task BlankLinesBetweenPastedLines_AreNotReturned()
    {
        await ConnectAsync();

        await SendAsync("a\r\n\r\nb\r\n");

        Assert.Equal("a", await ReadLineAsync());
        Assert.Equal("b", await ReadLineAsync());
    }

    [Fact]
    public async Task EnterAlone_GivesAnEmptyLine()
    {
        await ConnectAsync();

        await SendAsync("\r\n");

        Assert.Equal(string.Empty, await ReadLineAsync());
    }

    [Theory]
    [InlineData("ab\bc", "ac")]
    [InlineData("\bnorth", "north")]
    [InlineData("say \u001b[31mhi", "say [31mhi")]
    [InlineData("say \u0007hi\tthere", "say hithere")]
    [InlineData("say #<ae>", "say #<ae>")]
    public async Task OnlyPrintableAscii_IsKept(string typed, string expected)
    {
        await ConnectAsync();

        await SendAsync(typed + "\r\n");

        Assert.Equal(expected, await ReadLineAsync());
    }

    [Fact]
    public async Task BytesOver127_AreDropped()
    {
        await ConnectAsync();

        await _clientStream.WriteAsync(new byte[] { (byte)'s', 0xC3, 0xA5, (byte)'a', 0xE4, (byte)'y', 13, 10 });

        Assert.Equal("say", await ReadLineAsync());
    }

    [Fact]
    public async Task ALongLine_IsCut_AndThePlayerIsTold()
    {
        await ConnectAsync();
        var typed = string.Concat(Enumerable.Repeat("0123456789", 30));

        await SendAsync(typed + "\r\n");

        var kept = typed[..255];
        Assert.Equal(kept, await ReadLineAsync());
        Assert.Equal($"Line too long.  Truncated to:\r\n{kept}\r\n", await ReceiveAsync());
    }

    [Fact]
    public async Task ALongPassword_IsCut_WithoutShowingIt()
    {
        await ConnectAsync();
        await _session.SetEchoAsync(enabled: false, CancellationToken.None);
        var typed = new string('p', 300);

        await SendAsync(typed + "\r\n");

        Assert.Equal(typed[..255], await ReadLineAsync());
        Assert.Equal("\u00ff\u00fb\u0001", await ReceiveLatin1Async());
    }

    [Fact]
    public async Task AFloodWithoutANewline_EndsTheConnection()
    {
        await ConnectAsync();

        await SendAsync(new string('x', 512));

        Assert.Null(await ReadLineAsync());
        Assert.True(_session.IsClosed);
        Assert.Contains(_log.Collector.GetSnapshot(), entry => entry.Message.Contains("input overflow"));
    }

    [Fact]
    public async Task ManyPastedLines_LongerThanTheBuffer_AllArrive()
    {
        await ConnectAsync();
        var lines = Enumerable.Range(1, 100).Select(i => $"say line {i}").ToList();

        await SendAsync(string.Concat(lines.Select(line => line + "\r\n")));

        foreach (var line in lines)
        {
            Assert.Equal(line, await ReadLineAsync());
        }
    }

    /// <summary>As when a player quits: the next read, for the menu, goes on where the cancelled one was.</summary>
    [Fact]
    public async Task ACancelledRead_LosesNothing()
    {
        await ConnectAsync();
        using var quit = new CancellationTokenSource();
        await SendAsync("nor");
        var reading = _session.ReadLineAsync(quit.Token).AsTask();

        quit.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
        await SendAsync("th\r\nlook\r\n");

        Assert.Equal("north", await ReadLineAsync());
        Assert.Equal("look", await ReadLineAsync());
    }

    [Fact]
    public async Task LinesGivenBack_ComeFirst_InTheOrderTheyWereRead()
    {
        await ConnectAsync();
        await SendAsync("a\r\nb\r\nc\r\n");
        var lines = new[] { (await ReadLineAsync())!, (await ReadLineAsync())! };

        _session.GiveBack(lines);
        Assert.Equal("a", await ReadLineAsync());
        _session.GiveBack(["a"]);

        Assert.Equal("a", await ReadLineAsync());
        Assert.Equal("b", await ReadLineAsync());
        Assert.Equal("c", await ReadLineAsync());
    }

    [Fact]
    public async Task ATelnetCommand_SplitOverTwoWrites_IsSkipped()
    {
        await ConnectAsync();

        await _clientStream.WriteAsync("se"u8.ToArray());
        await _clientStream.WriteAsync(new byte[] { 255 });
        var reading = ReadLineAsync();
        await Task.Delay(50);
        await _clientStream.WriteAsync(new byte[] { 252, 1 });
        await _clientStream.WriteAsync("cret\r\n"u8.ToArray());

        Assert.Equal("secret", await reading);
    }

    private async Task ConnectAsync()
    {
        _listener.Start();
        await _client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)_listener.LocalEndpoint).Port);
        _server = await _listener.AcceptTcpClientAsync();
        _session = new TelnetSession(_server.GetStream(), _log);
        _clientStream = _client.GetStream();
    }

    private async Task SendAsync(string text) => await _clientStream.WriteAsync(Encoding.ASCII.GetBytes(text));

    private async Task<string?> ReadLineAsync()
    {
        using var timeout = new CancellationTokenSource(Timeout);
        return await _session.ReadLineAsync(timeout.Token);
    }

    /// <summary>Everything the session has sent the client so far.</summary>
    private Task<string> ReceiveAsync() => ReceiveAsync(Encoding.ASCII);

    /// <summary>Everything sent so far, telnet commands included, one character per byte.</summary>
    private Task<string> ReceiveLatin1Async() => ReceiveAsync(Encoding.Latin1);

    private async Task<string> ReceiveAsync(Encoding encoding)
    {
        await _session.WaitUntilSentAsync();
        var received = new StringBuilder();
        var buffer = new byte[1024];
        while (_client.Client.Poll(TimeSpan.FromMilliseconds(50), SelectMode.SelectRead) && _clientStream.DataAvailable)
        {
            var read = await _clientStream.ReadAsync(buffer);
            received.Append(encoding.GetString(buffer, 0, read));
        }

        return received.ToString();
    }

    public void Dispose()
    {
        _server?.Dispose();
        _client.Dispose();
        _listener.Stop();
    }

    /// <summary>An account "tester" with password "secret", and the login's authentication handler.</summary>
    private sealed class Login : IAsyncDisposable
    {
        private static readonly RulesContent Rules =
            RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;

        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly EliteMudDbContext _db;

        public Login()
        {
            _connection.Open();
            _db = new EliteMudDbContext(new DbContextOptionsBuilder<EliteMudDbContext>().UseSqlite(_connection).Options);
            _db.Database.EnsureCreated();
            _db.Accounts.Add(new Account { Username = "tester", PasswordHash = "secret" });
            _db.SaveChanges();

            Handler = new AuthenticationHandler(
                new AccountRepository(_db),
                new CharacterRepository(_db),
                new CharacterDeletion(
                    new CharacterRepository(_db), new ConnectionRegistry(), new CharacterLocks(), new GameStateGate()),
                new PlainPasswords(),
                new IpBanService(),
                new PromptCatalog(Rules),
                Rules,
                NullLogger<AuthenticationHandler>.Instance);
        }

        public AuthenticationHandler Handler { get; }

        public async ValueTask DisposeAsync()
        {
            await _db.DisposeAsync();
            await _connection.DisposeAsync();
        }

        private sealed class PlainPasswords : IPasswordService
        {
            public string HashPassword(string password) => password;

            public bool VerifyPassword(string password, string passwordHash) => password == passwordHash;
        }
    }
}
