using EliteMud.Application.Session;
using EliteMud.Application.Session.Authentication;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EliteMud.Tests.Session;

/// <summary>
/// One name, one account or character, whatever its case (#46), and a deleted character's name held for its account.
/// Each connection has its own scope and so its own database context, as in TelnetServer, on one database file.
/// </summary>
public sealed class UniqueNamesTests : IDisposable
{
    private const string Taken = "That name is already taken.";
    private const string Password = "secret";

    private static readonly RulesContent Rules =
        RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-names-");
    private readonly ManualClock _clock = new();
    private readonly ServiceProvider _services;

    public UniqueNamesTests()
    {
        var database = $"Data Source={Path.Combine(_folder.FullName, "elitemud.db")};Pooling=False";
        _services = new ServiceCollection()
            .AddLogging()
            .AddDbContext<EliteMudDbContext>(options => options.UseSqlite(database))
            .AddSingleton<TimeProvider>(_clock)
            .AddScoped<IAccountRepository, AccountRepository>()
            .AddScoped<ICharacterRepository, CharacterRepository>()
            .AddSingleton<IPasswordService, PlainPasswords>()
            .AddSingleton(new IpBanService())
            .AddSingleton(Rules)
            .AddSingleton<PromptCatalog>()
            .AddScoped<AuthenticationHandler>()
            .AddScoped<ICharacterDeletion, CharacterDeletion>()
            .AddSingleton<ConnectionRegistry>()
            .AddSingleton<CharacterLocks>()
            .AddSingleton<GameStateGate>()
            .BuildServiceProvider(validateScopes: true);

        using var scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<EliteMudDbContext>().Database.Migrate();
    }

    public void Dispose()
    {
        _services.Dispose();
        _folder.Delete(recursive: true);
    }

    [Fact]
    public async Task ACharacterName_IsTakenInEveryCase_AndKeepsItsSpelling()
    {
        await CreateAsync("owner", "McGregor");

        foreach (var account in new[] { "owner", "stranger" })
        {
            using var other = await LogInAsync(account);
            await other.TypeAsync("n");
            Assert.Contains(Taken, await other.TypeAsync("mcgregor"));
            Assert.Equal(ConnectionState.GetCharacterName, other.State);
        }

        using var again = await LogInAsync("owner");
        Assert.Equal("McGregor", Assert.Single(again.Session.Characters!).Name);
        Assert.Equal("McGregor", (await again.Characters.GetByNameAsync("MCGREGOR"))!.Name);
    }

    [Fact]
    public async Task AnAccount_IsFoundInEveryCase_AndKnownByItsStoredSpelling()
    {
        using (await LogInAsync("xergon"))
        {
        }

        using var again = Connect();
        await again.TypeAsync("Xergon");
        Assert.Equal(ConnectionState.GetPassword, again.State);
        await again.TypeAsync(Password);

        Assert.Equal(ConnectionState.CharacterSelection, again.State);
        Assert.Equal("xergon", again.Session.AccountUsername);
    }

    [Fact]
    public async Task ADeletedCharactersName_IsFreeForItsAccountAtOnce_AndTheOldOneStaysAsItWas()
    {
        var old = await CreateAsync("owner", "Thor");
        await DeleteOnlyCharacterAsync("owner");
        var deletedAt = Stored(old).DeletedAt;
        Assert.Equal(_clock.Now.UtcDateTime, deletedAt);

        _clock.Now += TimeSpan.FromDays(1);
        using (var reroll = await LogInAsync("owner"))
        {
            await reroll.CreateCharacterAsync("THOR");
            Assert.Equal(ConnectionState.ShowMotd, reroll.State);
            await reroll.TypeAsync("");
            await reroll.TypeAsync("1");
            Assert.Equal(ConnectionState.Playing, reroll.State);
            Assert.NotEqual(old, reroll.Session.SelectedCharacterId);
            Assert.Equal("THOR", (await reroll.Characters.GetByNameAsync("thor"))!.Name);
        }

        Assert.Equal("Thor", Stored(old).Name);
        Assert.Equal(deletedAt, Stored(old).DeletedAt);

        // Deleting THOR starts a new 90 days, though the first Thor's are over
        await DeleteOnlyCharacterAsync("owner");
        _clock.Now += CharacterNameRule.HeldAfterDeletion - TimeSpan.FromHours(1);
        Assert.False(await IsFreeAsync("Thor", "stranger"));
        _clock.Now += TimeSpan.FromHours(1);
        Assert.True(await IsFreeAsync("Thor", "stranger"));
    }

    [Fact]
    public async Task AHeldName_IsRefusedToOthers_UntilExactly90Days()
    {
        Assert.Equal(TimeSpan.FromDays(90), CharacterNameRule.HeldAfterDeletion);
        await CreateAsync("owner", "Thor");
        await DeleteOnlyCharacterAsync("owner");
        using var stranger = await LogInAsync("stranger");
        await stranger.TypeAsync("n");

        _clock.Now += CharacterNameRule.HeldAfterDeletion - TimeSpan.FromTicks(1);
        Assert.Contains(Taken, await stranger.TypeAsync("thor"));

        _clock.Now += TimeSpan.FromTicks(1);
        await stranger.NameAndFinishAsync("Thor");
        Assert.Equal(ConnectionState.ShowMotd, stranger.State);

        using var owner = await LogInAsync("owner");
        await owner.TypeAsync("n");
        Assert.Contains(Taken, await owner.TypeAsync("Thor"));
    }

    [Fact]
    public async Task ALivingCharactersName_NeverExpires()
    {
        await CreateAsync("owner", "Thor");

        _clock.Now += TimeSpan.FromDays(3650);

        Assert.False(await IsFreeAsync("thor", "stranger"));
        Assert.False(await IsFreeAsync("thor", "owner"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // the first has also deleted him again: the hold refuses the second
    public async Task ANameTakenWhileThePlayerChooses_IsRefusedAtTheEnd_AndTheyGoOn(bool deletedAgain)
    {
        using var first = await LogInAsync("first");
        using var second = await LogInAsync("second");
        foreach (var player in new[] { first, second })
        {
            await player.TypeAsync("n");
            await player.ChooseUpToClassAsync("Thor");
        }

        await first.TypeAsync(Connection.Class);
        Assert.Equal(ConnectionState.ShowMotd, first.State);
        if (deletedAgain)
        {
            await DeleteOnlyCharacterAsync("first");
        }

        var refusal = await second.TypeAsync(Connection.Class);

        Assert.Contains(Taken, refusal);
        Assert.Contains("Character name:", refusal);
        Assert.Equal(ConnectionState.GetCharacterName, second.State);
        Assert.Null(second.Session.SelectedCharacterId);
        Assert.Empty(second.Database.ChangeTracker.Entries());

        await CreateAsync("third", "Freya");

        await second.NameAndFinishAsync("Odin");
        Assert.Equal(ConnectionState.ShowMotd, second.State);
        Assert.Equal("Odin", Stored(second.Session.SelectedCharacterId!.Value).Name);
        Assert.Equal(3, StoredCharacterCount());
    }

    [Fact]
    public async Task AnAccountNameTakenWhileThePlayerChoosesAPassword_IsRefused_AndTheyGoOn()
    {
        using var first = Connect();
        using var second = Connect();
        await first.RegisterUpToConfirmationAsync("thunder");
        await second.RegisterUpToConfirmationAsync("Thunder");
        await first.TypeAsync(Password);
        Assert.Equal(ConnectionState.CharacterSelection, first.State);

        var refusal = await second.TypeAsync(Password);

        Assert.Contains(Taken, refusal);
        Assert.Contains("Account name:", refusal);
        Assert.Equal(ConnectionState.GetAccountName, second.State);
        Assert.Null(second.Session.AccountId);
        Assert.Null(second.Session.AccountUsername);
        Assert.Null(second.Session.PendingPassword);
        Assert.Empty(second.Database.ChangeTracker.Entries());

        await CreateAsync("third", "Freya");

        await second.RegisterUpToConfirmationAsync("lightning");
        await second.TypeAsync(Password);
        Assert.Equal(ConnectionState.CharacterSelection, second.State);
        Assert.Equal("lightning", second.Session.AccountUsername);
    }

    [Fact]
    public async Task ManyFinishingAtTheSameMoment_GiveTheNameToOne()
    {
        var accounts = new[] { "one", "two", "three", "four", "five", "six" };
        var players = new List<Connection>();
        foreach (var account in accounts)
        {
            var player = await LogInAsync(account);
            await player.TypeAsync("n");
            await player.ChooseUpToClassAsync("Thor");
            players.Add(player);
        }

        await Task.WhenAll(players.Select(player => Task.Run(() => player.TypeAsync(Connection.Class))));

        Assert.Single(players, player => player.State == ConnectionState.ShowMotd);
        Assert.Equal(accounts.Length - 1, players.Count(player => player.State == ConnectionState.GetCharacterName));
        Assert.Equal(1, StoredCharacterCount());
        players.ForEach(player => player.Dispose());
    }

    /// <summary>A save that fails for another reason isn't tried again by the connection's next one.</summary>
    [Fact]
    public async Task AFailedSave_LeavesNothingInTheConnectionsContext()
    {
        using var player = await LogInAsync("owner");
        await Assert.ThrowsAsync<DbUpdateException>(() => player.Characters.CreateAsync(NewCharacter(9999, "Loki")));

        Assert.Empty(player.Database.ChangeTracker.Entries());
        await player.CreateCharacterAsync("Thor");

        Assert.Equal(ConnectionState.ShowMotd, player.State);
        Assert.Equal(1, StoredCharacterCount());
    }

    /// <summary>The login and the game share the connection's context, so the list must not hold on to what it read.</summary>
    [Fact]
    public async Task ACharacterSavedElsewhereAfterItWasListed_IsPlayedAsSaved()
    {
        var id = await CreateAsync("owner", "Thor");
        using var waiting = await LogInAsync("owner");
        using (var other = Connect())
        {
            var saved = (await other.Characters.GetByIdAsync(id))!;
            saved.Level = 7;
            await other.Characters.UpdateAsync(saved);
        }

        Assert.Equal(7, (await waiting.Characters.GetByIdAsync(id))!.Level);
    }

    [Fact]
    public async Task ASaveThatReadTheCharacterBeforeItWasDeleted_DoesNotReviveIt()
    {
        var id = await CreateAsync("owner", "Thor");
        using var saving = Connect();
        var thor = (await saving.Characters.GetByIdAsync(id))!;
        await DeleteOnlyCharacterAsync("owner");
        var reroll = await CreateAsync("owner", "Thor");

        await saving.Characters.UpdateAsync(thor);

        Assert.NotNull(Stored(id).DeletedAt);
        Assert.Null(Stored(reroll).DeletedAt);
    }

    [Fact]
    public async Task DeletingTwice_KeepsTheFirstTime()
    {
        var id = await CreateAsync("owner", "Thor");
        await DeleteOnlyCharacterAsync("owner");
        var deletedAt = Stored(id).DeletedAt;
        _clock.Now += TimeSpan.FromDays(10);

        using var late = Connect();
        await late.Characters.DeleteAsync(id);

        Assert.Equal(deletedAt, Stored(id).DeletedAt);
    }

    [Fact]
    public async Task TheCharacterLimit_CountsLivingCharactersOnly()
    {
        using var player = await LogInAsync("owner");
        var accountId = player.Session.AccountId!.Value;
        for (var i = 0; i < 10; i++)
        {
            Assert.IsType<CharacterCreation.Created>(
                await player.Characters.CreateAsync(NewCharacter(accountId, "Thor" + (char)('a' + i))));
        }

        Assert.Contains("maximum number of characters", await player.TypeAsync("n"));

        await player.Characters.DeleteAsync((await player.Characters.GetByNameAsync("thora"))!.CharacterId);
        await player.TypeAsync("n");
        Assert.Equal(ConnectionState.GetCharacterName, player.State);
    }

    [Theory]
    [InlineData("Al", false)]
    [InlineData("Ali", true)]
    [InlineData("Abcdefghijklmnop", true)]
    [InlineData("Abcdefghijklmnopq", false)]
    [InlineData("Thor2", false)]
    [InlineData("Håkan", false)]
    public async Task Names_Are3To16LettersFromAToZ(string name, bool allowed)
    {
        using var account = Connect();
        var reply = await account.TypeAsync(name);
        Assert.Equal(allowed ? ConnectionState.ConfirmAccountName : ConnectionState.GetAccountName, account.State);
        Assert.Equal(!allowed, reply.Contains("3-16 letters only"));

        using var player = await LogInAsync("owner");
        await player.TypeAsync("n");
        reply = await player.TypeAsync(name);
        Assert.Equal(allowed ? ConnectionState.ConfirmCharacterName : ConnectionState.GetCharacterName, player.State);
        Assert.Equal(!allowed, reply.Contains("3-16 letters only"));
    }

    private Connection Connect() => new(_services.CreateScope());

    /// <summary>Logs in to that account, registering it the first time.</summary>
    private async Task<Connection> LogInAsync(string account)
    {
        var connection = Connect();
        await connection.TypeAsync(account);
        if (connection.State == ConnectionState.ConfirmAccountName)
        {
            await connection.TypeAsync("y");
            await connection.TypeAsync(Password);
        }

        await connection.TypeAsync(Password);
        Assert.Equal(ConnectionState.CharacterSelection, connection.State);
        return connection;
    }

    private async Task<int> CreateAsync(string account, string name)
    {
        using var connection = await LogInAsync(account);
        await connection.CreateCharacterAsync(name);
        Assert.Equal(ConnectionState.ShowMotd, connection.State);
        return connection.Session.SelectedCharacterId!.Value;
    }

    private async Task DeleteOnlyCharacterAsync(string account)
    {
        using var connection = await LogInAsync(account);
        Assert.Single(connection.Session.Characters!);
        await connection.TypeAsync("d");
        Assert.Contains("deleted", await connection.TypeAsync("1"));
        Assert.Empty(connection.Session.Characters!);
    }

    private async Task<bool> IsFreeAsync(string name, string account)
    {
        using var connection = await LogInAsync(account);
        return await connection.Characters.IsNameFreeAsync(name, connection.Session.AccountId!.Value);
    }

    private Character Stored(int id)
    {
        using var scope = _services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<EliteMudDbContext>().Characters.Single(c => c.CharacterId == id);
    }

    private int StoredCharacterCount()
    {
        using var scope = _services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<EliteMudDbContext>().Characters.Count();
    }

    private static Character NewCharacter(int accountId, string name) =>
        new() { AccountId = accountId, Name = name, Race = "human", CharacterClass = "ranger" };

    /// <summary>One player's connection: its scope, and its login from the first prompt.</summary>
    private sealed class Connection(IServiceScope scope) : IDisposable
    {
        /// <summary>Ranger, in the human's class menu.</summary>
        public const string Class = "l";

        private readonly AuthenticationHandler _login = scope.ServiceProvider.GetRequiredService<AuthenticationHandler>();

        public SessionData Session { get; private set; } = new();

        public ConnectionState State => Session.State;

        public ICharacterRepository Characters => scope.ServiceProvider.GetRequiredService<ICharacterRepository>();

        public EliteMudDbContext Database => scope.ServiceProvider.GetRequiredService<EliteMudDbContext>();

        /// <summary>One line, as TelnetServer's login loop handles it. Returns the reply.</summary>
        public async Task<string> TypeAsync(string line)
        {
            var (state, message, session) = await _login.ProcessInputAsync(line, Session);
            Session = session;
            Session.State = state;
            return message;
        }

        public async Task RegisterUpToConfirmationAsync(string account)
        {
            await TypeAsync(account);
            await TypeAsync("y");
            await TypeAsync(Password);
            Assert.Equal(ConnectionState.ConfirmNewPassword, State);
        }

        public async Task CreateCharacterAsync(string name)
        {
            await TypeAsync("n");
            await NameAndFinishAsync(name);
        }

        /// <summary>From the name prompt to a created character.</summary>
        public async Task NameAndFinishAsync(string name)
        {
            await ChooseUpToClassAsync(name);
            await TypeAsync(Class);
        }

        /// <summary>From the name prompt to the last choice before the character is created.</summary>
        public async Task ChooseUpToClassAsync(string name)
        {
            foreach (var line in new[] { name, "y", "m", "a" })
            {
                await TypeAsync(line);
            }

            Assert.Equal(ConnectionState.SelectClass, State);
        }

        public void Dispose() => scope.Dispose();
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class PlainPasswords : IPasswordService
    {
        public string HashPassword(string password) => password;

        public bool VerifyPassword(string password, string passwordHash) => password == passwordHash;
    }
}
