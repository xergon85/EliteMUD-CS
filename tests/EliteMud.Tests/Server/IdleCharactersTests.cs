using System.Diagnostics;
using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Spells;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Server;

/// <summary>
/// A character nobody plays goes to Limbo, and later leaves the game from The Void (docs/intents/45-idle-and-leaving.md),
/// saved to a real database. How the connection closes, over sockets, is in <see cref="OneSessionTests"/>.
/// </summary>
public sealed class IdleCharactersTests : IDisposable
{
    private const int TheVoid = 0;
    private const int Limbo = 1;
    private const int Yard = 10;
    private const int GodRoom = 11;
    private const int Temple = CharacterStart.StartRoom;

    private const string Disappears = "Thor disappears into the void.";
    private const string Pulled = "You have been idle, and are pulled into a void.";
    private const string Returned = "Thor has returned.";

    /// <summary>Only a failing test waits this long.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-idle-");
    private readonly List<TestConnection> _connections = [];
    private readonly FullDisk _disk = new();
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly int _thorId;
    private readonly TestConnection _thor;
    private readonly TestConnection _freja;
    private int _trolls;

    public IdleCharactersTests()
    {
        int frejaId;
        using (var database = Database())
        {
            database.Database.EnsureCreated();
            var account = new Account { Username = "owner", PasswordHash = "x" };
            var (thor, freja) = (NewCharacter(account, "Thor", 10), NewCharacter(account, "Freja", 115));
            database.Characters.AddRange(thor, freja);
            database.SaveChanges();
            (_thorId, frejaId) = (thor.CharacterId, freja.CharacterId);
        }

        var up = new[] { new ExitDefinition(Direction.Up, Temple) };
        var rooms = new[]
        {
            new RoomDefinition(TheVoid, "The Void", "Nothing.", up),
            new RoomDefinition(Limbo, "Limbo", "Formless.", up, RoomFlags.Lawful | RoomFlags.NoMob),
            new RoomDefinition(Yard, "Yard", "Gravel.", []),
            new RoomDefinition(GodRoom, "Olympus", "Clouds.", [], RoomFlags.GodRoom),
            new RoomDefinition(Temple, "Temple", "Marble.", [])
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());

        // Dice of 20: every blow hits, and no mob wanders
        _game = new TestGame(_world, new FixedRandom(20), configure: services => services
            .AddDbContext<EliteMudDbContext>(options => options.UseSqlite(Source).AddInterceptors(_disk))
            .AddScoped<ICharacterRepository>(provider =>
                new CharacterRepository(provider.GetRequiredService<EliteMudDbContext>())));

        // Freja is of a level that is never moved, so she sees what happens to Thor
        _thor = LogIn(_thorId);
        _freja = LogIn(frejaId);
    }

    private PlayerState Thor => _thor.Context.Player;

    private ConnectionRegistry Online => _game.Service<ConnectionRegistry>();

    private Departures Leaving => _game.Service<Departures>();

    public void Dispose()
    {
        _connections.ForEach(connection => connection.Dispose());
        _game.Dispose();
        _folder.Delete(recursive: true);
    }

    // ===== Scenario 1: into the void =====

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PastEight_HeGoesToLimboOutOfTheFight_AndIsSavedThere(bool linkless)
    {
        var troll = Troll();
        Hit(troll, Thor, 1);
        Thor.Purse.Hold(500);
        if (linkless)
        {
            _game.LoseLink(_thor);
        }

        await HoursAsync(8);
        Assert.Equal(Yard, Thor.RoomId);
        Assert.Same(troll, Thor.Fighting);
        Assert.DoesNotContain(Disappears, _freja.Lines());

        await HoursAsync(1);
        Assert.Equal(Limbo, Thor.RoomId);
        Assert.Null(Thor.Fighting);
        Assert.Null(troll.Fighting);
        Assert.Contains(Disappears, _freja.Lines());
        if (!linkless)
        {
            Assert.Contains(Pulled, _thor.Lines());
        }

        // A save that fails is tried again, as any other
        _disk.IsFull = true;
        await SaveRequestedAsync();
        await EventuallyAsync(() => Thor.SaveRequested);
        Assert.Equal(0, Stored().Gold);
        _disk.IsFull = false;
        await SaveRequestedAsync();
        await EventuallyAsync(() => Stored().Gold == 500);
        Assert.Equal(Limbo, Stored().RoomId);
    }

    // ===== Scenario 2: back again =====

    [Fact]
    public async Task TypingInLimbo_BringsHimBackFirst_AndTheLineRunsThere()
    {
        await HoursAsync(9);
        _thor.Lines();

        await _game.Type(_thor, "look");

        Assert.Equal(Yard, Thor.RoomId);
        Assert.Contains(Returned, _freja.Lines());
        var seen = _thor.Lines();
        Assert.Contains("Yard", seen);
        Assert.DoesNotContain("Limbo", seen);

        await HoursAsync(8);
        Assert.Equal(Yard, Thor.RoomId);
        await HoursAsync(1);
        Assert.Equal(Limbo, Thor.RoomId);
    }

    [Fact]
    public async Task ANewConnection_FindsHimInLimbo_UntilTheFirstLine()
    {
        _game.LoseLink(_thor);
        await HoursAsync(12);

        var back = Track(new TestConnection(50, Thor));
        _game.Reconnect(back);
        Assert.Equal(0, Thor.IdleHours);
        Assert.Equal(Limbo, Thor.RoomId);

        await _game.Type(back, "");
        Assert.Equal(Yard, Thor.RoomId);
        Assert.Contains(Returned, _freja.Lines());
    }

    [Fact]
    public async Task IfHeDiesInLimbo_AndIsBackBeforeHeIsSaved_HeStaysInTheTemple()
    {
        await HoursAsync(9);
        _disk.IsFull = true;
        using (await _game.Service<GameStateGate>().EnterAsync(CancellationToken.None))
        {
            _game.Service<CombatDamage>().HurtSelf(Thor, 500);
        }

        await EventuallyAsync(() => Leaving.All.SingleOrDefault()?.HasFailed == true);
        Assert.DoesNotContain(Thor, _world.Population.Players);
        Assert.Equal(Temple, Thor.RoomId);

        // As TelnetServer does for a login
        Leaving.CallOff(Thor);
        _world.Population.Enter(Thor, Thor.RoomId);
        var back = Track(new TestConnection(50, Thor));
        _game.Reconnect(back);
        await _game.Type(back, "look");

        Assert.Contains("Temple", back.Lines());
        Assert.Equal(Temple, Thor.RoomId);
        Assert.DoesNotContain(Returned, _freja.Lines());
    }

    // ===== Scenario 3: what starts the count again =====

    [Theory]
    [InlineData("look")]
    [InlineData("nosuchcommand")]
    [InlineData("")]
    public async Task TypingAnything_StartsTheCountAgain(string line)
    {
        await HoursAsync(5);
        await _game.Type(_thor, line);
        Assert.Equal(0, Thor.IdleHours);
    }

    [Fact]
    public async Task TwoAliasesThatCallEachOther_DontKeepHimFromBeingIdle()
    {
        Assert.Null(Thor.Aliases.Set("one", "look;two"));
        Assert.Null(Thor.Aliases.Set("two", "look;one"));
        await _game.Type(_thor, "one");
        await HoursAsync(3);
        _thor.Lines();

        for (var pulse = 0; pulse < 5; pulse++)
        {
            await _game.Pulse();
        }

        Assert.Contains("Yard", _thor.Lines()); // it still runs
        Assert.Equal(3, Thor.IdleHours);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewFight_StartsTheCountAgain_ButItsRoundsDont(bool heStartsIt)
    {
        _game.LoseLink(_thor);
        var troll = Troll();
        await HoursAsync(5);

        Hit(heStartsIt ? Thor : troll, heStartsIt ? troll : Thor, 1);
        Assert.Equal(0, Thor.IdleHours);

        await HoursAsync(3);
        var before = Thor.HitPoints;
        await _game.Tick();
        await _game.Tick();
        Assert.True(Thor.HitPoints < before);
        Assert.Equal(3, Thor.IdleHours);
    }

    [Fact]
    public async Task ASecondAttacker_DoesntStartTheCountAgain_ButTurningToThemOnceTheFirstIsDeadDoes()
    {
        var (first, second) = (Troll(), Troll());
        Hit(first, Thor, 1);
        await HoursAsync(3);
        Hit(second, Thor, 1);
        Assert.Same(first, Thor.Fighting);
        Assert.Same(Thor, second.Fighting);
        Assert.Equal(3, Thor.IdleHours);

        first.HitPoints = 1;
        Hit(Thor, first, 500);
        Assert.Null(Thor.Fighting);
        Assert.Equal(3, Thor.IdleHours);
        Hit(second, Thor, 1);
        Assert.Same(second, Thor.Fighting);
        Assert.Equal(0, Thor.IdleHours);
    }

    /// <summary>He keeps the opponent he has when another mob attacks him by itself, so it is no new fight either.</summary>
    [Fact]
    public async Task AMobThatJoinsByItself_DoesntStartTheCountAgain()
    {
        var first = Troll();
        Hit(first, Thor, 1);
        await HoursAsync(3);
        _world.Population.Move(_freja.Context.Player, Temple);
        var second = Troll(MobFlags.Aggressive | MobFlags.Sentinel);

        await _game.Tick();

        Assert.Same(Thor, second.Fighting);
        Assert.Same(first, Thor.Fighting);
        Assert.Equal(3, Thor.IdleHours);
    }

    [Fact]
    public async Task AMobThatAttacksByItself_StartsTheCountAgain()
    {
        await HoursAsync(5);
        _world.Population.Move(_freja.Context.Player, Temple);
        var troll = Troll(MobFlags.Aggressive | MobFlags.Sentinel);

        await _game.Tick();

        Assert.Same(Thor, troll.Fighting);
        Assert.Equal(0, Thor.IdleHours);
    }

    // ===== Scenario 4: out of the game =====

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PastTwentyFour_HeLeavesFromTheVoid_AndLogsInThere(bool linkless)
    {
        if (linkless)
        {
            _game.LoseLink(_thor);
        }

        await HoursAsync(24);
        Assert.Contains(Thor, _world.Population.Players);
        await HoursAsync(1);

        Assert.DoesNotContain(Thor, _world.Population.Players);
        Assert.True(_thor.Context.Ended.IsCancellationRequested);
        await EventuallyAsync(() => Online.FindOnline(_thorId) is null);
        Assert.Null(Online.Find(Thor));
        Assert.Equal(TheVoid, Stored().RoomId);
        _freja.Lines();

        var back = LogIn(_thorId);
        await _game.Type(back, "look");
        Assert.Contains("The Void", back.Lines());
        Assert.Equal(TheVoid, back.Context.Player.RoomId);
        Assert.DoesNotContain(Returned, _freja.Lines());

        await _game.Type(back, "up");
        Assert.Equal(Temple, back.Context.Player.RoomId);
    }

    [Fact]
    public async Task FromLevel115_NobodyIsMoved()
    {
        await HoursAsync(30);

        Assert.Equal(Yard, _freja.Context.Player.RoomId);
        Assert.Contains(_freja.Context.Player, _world.Population.Players);
        Assert.DoesNotContain(Pulled, _freja.Lines());
    }

    [Fact]
    public async Task InAGodRoom_HeIsntMoved_ButStillLeaves()
    {
        _world.Population.Move(Thor, GodRoom);

        await HoursAsync(24);
        Assert.Equal(GodRoom, Thor.RoomId);
        Assert.DoesNotContain(Pulled, _thor.Lines());

        await HoursAsync(1);
        await EventuallyAsync(() => Online.FindOnline(_thorId) is null);
        Assert.Equal(GodRoom, Stored().RoomId);
    }

    // ===== Scenarios 5 and 6: a save that fails =====

    [Fact]
    public async Task WhileSavingFails_HeIsOutOfTheWorldAndOnline_AndTheTickSavesHimOnceItWorks()
    {
        Thor.Purse.Hold(500);
        await LeaveWhileSavingFailsAsync();
        Assert.DoesNotContain(Thor, _world.Population.Players);
        Assert.Same(Thor, Online.FindOnline(_thorId));

        await TryAgainAsync();
        await EventuallyAsync(() => Leaving.All.Single().HasFailed);
        Assert.Equal(0, Stored().Gold);

        _disk.IsFull = false;
        await TryAgainAsync();
        await EventuallyAsync(() => Online.FindOnline(_thorId) is null);
        Assert.Equal((500, TheVoid), (Stored().Gold, Stored().RoomId));
        Assert.Empty(Leaving.All);
    }

    [Fact]
    public async Task BackBeforeTheSaveHasWorked_TypingLeavesHimInTheVoid()
    {
        await LeaveWhileSavingFailsAsync();

        // As TelnetServer does for a login
        Leaving.CallOff(Thor);
        _world.Population.Enter(Thor, Thor.RoomId);
        var back = Track(new TestConnection(50, Thor));
        _game.Reconnect(back);
        Assert.True(Thor.SaveRequested);
        await _game.Type(back, "look");

        Assert.Contains("The Void", back.Lines());
        Assert.Equal(TheVoid, Thor.RoomId);
        Assert.DoesNotContain(Returned, _freja.Lines());
    }

    // ===== Helpers =====

    private async Task LeaveWhileSavingFailsAsync()
    {
        _disk.IsFull = true;
        await HoursAsync(25);
        await EventuallyAsync(() => Leaving.All.SingleOrDefault()?.HasFailed == true);
    }

    private async Task HoursAsync(int hours)
    {
        using (await _game.Service<GameStateGate>().EnterAsync(CancellationToken.None))
        {
            _game.PassIdleHours(hours);
        }
    }

    private async Task SaveRequestedAsync()
    {
        using (await _game.Service<GameStateGate>().EnterAsync(CancellationToken.None))
        {
            _game.Service<GameTickService>().ProcessRequestedSaves(CancellationToken.None);
        }
    }

    private async Task TryAgainAsync()
    {
        using (await _game.Service<GameStateGate>().EnterAsync(CancellationToken.None))
        {
            _game.Service<GameTickService>().ProcessLeaving();
        }
    }

    /// <summary>Enters the game as at login: a new player from what is saved.</summary>
    private TestConnection LogIn(int character) => Track(_game.Connect(
        CharacterMapper.ToPlayerState(Stored(character), _world, TestAffects.Definitions, NullLogger.Instance)));

    private TestConnection Track(TestConnection connection)
    {
        _connections.Add(connection);
        return connection;
    }

    private void Hit(ICombatant attacker, ICombatant victim, int damage)
    {
        var attempt = Attack.Start(attacker, victim, AttackRules.Standard(_world), Sight.Standard);
        _game.Service<CombatDamage>().Apply(Assert.IsType<AttackAttempt.Allowed>(attempt).Attack, damage);
    }

    private MobInstance Troll(MobFlags flags = MobFlags.None)
    {
        var troll = new MobInstance(++_trolls, new MobDefinition(
            100, "troll", "a troll", "A troll is here.", "Desc", 5, "Troll", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, [new MobAttack.Blow(100, DamageType.Bite, new Dice(2, 4, 1))], null)
            with { ParsedFlags = flags });
        _world.Population.Enter(troll, Yard);
        return troll;
    }

    private static Character NewCharacter(Account account, string name, int level) => new()
    {
        Account = account, Name = name, Race = "human", CharacterClass = "cleric", Sex = "Male", Level = level,
        RoomId = Yard, HitPoints = 100, MaxHitPoints = 100, Mana = 100, MaxMana = 100, Movement = 100, MaxMovement = 100,
        CreatedAt = DateTime.UtcNow
    };

    private Character Stored() => Stored(_thorId);

    private Character Stored(int id)
    {
        using var database = Database();
        return database.Characters.AsNoTracking().Include(character => character.Abilities)
            .Include(character => character.Equipment).Single(character => character.CharacterId == id);
    }

    private string Source => $"Data Source={Path.Combine(_folder.FullName, "elitemud.db")};Pooling=False";

    private EliteMudDbContext Database() =>
        new(new DbContextOptionsBuilder<EliteMudDbContext>().UseSqlite(Source).Options);

    private static async Task EventuallyAsync(Func<bool> condition)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(waited.Elapsed < Timeout, "It didn't happen in time");
            await Task.Delay(10);
        }
    }

    /// <summary>Lets the game's saves fail while it is full.</summary>
    private sealed class FullDisk : SaveChangesInterceptor
    {
        private volatile bool _isFull;

        public bool IsFull
        {
            set => _isFull = value;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            _isFull ? throw new IOException("The disk is full") : ValueTask.FromResult(result);
    }
}
