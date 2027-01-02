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
/// A player is the saved character, whatever connection they have, or none (docs/intents/43-character-id.md). Every
/// login loads a new <see cref="PlayerState"/> from the database, on a connection whose number is never the character's.
/// </summary>
public sealed class CharacterIdTests : IDisposable
{
    private const int Yard = 1;
    private const int Cave = 2;
    private const int Temple = CharacterStart.StartRoom;

    /// <summary>Only a failing test waits this long.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-character-id-");
    private readonly List<TestConnection> _connections = [];
    private readonly FullDisk _disk = new();
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly int _thor;
    private readonly int _freja;
    private int _lastConnection = 100;

    public CharacterIdTests()
    {
        using (var database = Database())
        {
            database.Database.EnsureCreated();
            var account = new Account { Username = "owner", PasswordHash = "x" };
            var (thor, freja) = (NewCharacter(account, "Thor"), NewCharacter(account, "Freja"));
            database.Characters.AddRange(thor, freja);
            database.SaveChanges();
            (_thor, _freja) = (thor.CharacterId, freja.CharacterId);
        }

        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", [new ExitDefinition(Direction.North, Cave)]),
            new RoomDefinition(Cave, "Cave", "Dark.", [new ExitDefinition(Direction.South, Yard)]),
            new RoomDefinition(Temple, "Temple", "Marble.", [])
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());

        // Dice of 20: no mob wanders
        _game = new TestGame(_world, new FixedRandom(20), configure: services => services
            .AddDbContext<EliteMudDbContext>(options => options.UseSqlite(Source).AddInterceptors(_disk))
            .AddScoped<ICharacterRepository>(provider =>
                new CharacterRepository(provider.GetRequiredService<EliteMudDbContext>())));
    }

    public void Dispose()
    {
        _connections.ForEach(connection => connection.Dispose());
        _game.Dispose();
        _folder.Delete(recursive: true);
    }

    // ===== Scenarios 1 to 3: whom a mob remembers =====

    [Fact]
    public async Task AMobHeHurt_AttacksThorAfterANewLogin_AndNotFrejaWhateverHerConnection()
    {
        var troll = Troll(Yard);
        var first = LogIn(_thor);
        Hit(first.Context.Player, troll, 1);
        await QuitAsync(first);

        var freja = LogIn(_freja, number: _thor);
        await _game.Tick();
        Assert.Null(troll.Fighting);
        Assert.Null(freja.Context.Player.Fighting);

        var back = LogIn(_thor, number: _freja).Context.Player;
        Assert.NotSame(first.Context.Player, back);
        await _game.Tick();
        Assert.Same(back, troll.Fighting);
    }

    [Fact]
    public async Task AMobHeHurt_ComesAfterThorFromAnotherRoom_AfterANewLogin()
    {
        var troll = Troll(Yard);
        var first = LogIn(_thor);
        Hit(first.Context.Player, troll, 1);
        await QuitAsync(first);
        _world.Population.Move(troll, Cave);

        var back = LogIn(_thor).Context.Player;
        for (var tick = 0; tick < 3; tick++) // it finds the way, goes there and attacks
        {
            await _game.Tick();
        }

        Assert.Equal(Yard, troll.RoomId);
        Assert.Same(back, troll.Fighting);
    }

    [Fact]
    public async Task AMobThatKilledThor_LeavesHimAlone_AfterANewLogin()
    {
        var troll = Troll(Yard);
        var first = LogIn(_thor);
        Hit(first.Context.Player, troll, 1);
        Assert.Equal(_thor, Assert.Single(troll.Memory));
        Hit(troll, first.Context.Player, 500);
        Assert.Equal(Temple, first.Context.Player.RoomId);
        await EventuallyAsync(() => _game.Service<ConnectionRegistry>().FindOnline(_thor) is null);

        var back = LogIn(_thor).Context.Player;
        _world.Population.Move(back, Yard);
        await _game.Tick();

        Assert.Null(troll.Fighting);
        Assert.Null(back.Fighting);
    }

    [Fact]
    public async Task NeitherTheMobThatRespawns_NorAnotherOfItsKind_KnowsThor()
    {
        var troll = Troll(Yard);
        var another = Troll(Yard);
        var first = LogIn(_thor);
        Hit(first.Context.Player, troll, 1);
        troll.HitPoints = 1;
        Hit(first.Context.Player, troll, 500);
        Assert.False(_world.Population.IsInWorld(troll));
        await QuitAsync(first);

        var respawned = Troll(Yard);
        var back = LogIn(_thor).Context.Player;
        await _game.Tick();

        Assert.Null(respawned.Fighting);
        Assert.Null(another.Fighting);
        Assert.Null(back.Fighting);
    }

    // ===== Scenarios 4 and 5: saving =====

    [Fact]
    public async Task WithoutAConnection_AnAutosaveStoresThor()
    {
        var thor = InTheWorldWithoutAConnection();
        thor.Purse.Hold(500);

        await AutosaveAsync();

        await EventuallyAsync(() => Stored(_thor).Gold == 500);
    }

    [Fact]
    public async Task WithoutAConnection_ALevelUpIsStoredAtTheNextTick_AndADeathWithoutOne()
    {
        var thor = InTheWorldWithoutAConnection();
        var progression = _game.Service<PlayerProgression>();
        thor.Experience = progression.ExpNeeded(thor);
        Assert.True(progression.GainExperience(thor, 1).LeveledUp);

        await SaveRequestedAsync();
        await EventuallyAsync(() => Stored(_thor).Level == 11);

        Hit(Troll(Yard), thor, 500);
        await EventuallyAsync(() => Stored(_thor).RoomId == Temple);
    }

    [Fact]
    public async Task WithoutAConnection_ARequestedSaveThatFails_IsTriedAgainAtTheNextTick()
    {
        var thor = InTheWorldWithoutAConnection();
        thor.Purse.Hold(500);
        thor.SaveRequested = true;
        _disk.IsFull = true;

        await SaveRequestedAsync();
        await EventuallyAsync(() => thor.SaveRequested);
        Assert.Equal(0, Stored(_thor).Gold);

        _disk.IsFull = false;
        await SaveRequestedAsync();
        await EventuallyAsync(() => Stored(_thor).Gold == 500);
        Assert.False(thor.SaveRequested);
    }

    /// <summary>Dying linkless costs the gold and the experience for good: the next login doesn't bring them back.</summary>
    [Fact]
    public async Task WithoutAConnection_ADeathTakesTheGoldAndTheExperience_AndIsSavedSo()
    {
        var thor = InTheWorldWithoutAConnection();
        thor.Purse.Hold(500);
        thor.Experience = 5000;
        var ring = new ObjectInstance(900, new ObjectDefinition(
            900, "ring", "a ring", "A ring is here.", "Desc", "Treasure", new List<string> { "take" }, new List<string>(),
            null, new List<int>(), 1, 10, new List<IStatModifier>()));
        thor.AddToInventory(ring);
        await AutosaveAsync();
        await EventuallyAsync(() => Stored(_thor) is { Gold: 500, Experience: 5000 });

        Hit(Troll(Yard), thor, 500);

        var corpse = Assert.Single(_world.GetObjectsInRoom(Yard));
        Assert.Contains(ring, corpse.Contents);
        Assert.Contains(corpse.Contents, item => item.Definition.ShortDescription == "a pile of gold coins" && Coins.In(item) == 500);
        Assert.Equal((Temple, 0), (thor.RoomId, thor.Purse.Coins));
        Assert.True(thor.Experience < 5000);
        Assert.DoesNotContain(thor, _world.Population.Players);

        await EventuallyAsync(() => Stored(_thor).RoomId == Temple);
        var loaded = Load(_thor);
        Assert.Equal((0, thor.Experience, 1), (loaded.Purse.Coins, loaded.Experience, loaded.HitPoints));
        Assert.Null(Stored(_thor).InventoryJson);
    }

    [Fact]
    public async Task CoinsThorTook_AreHisGoldAfterANewLogin()
    {
        _world.CreatePlayerCorpse(new PlayerState(99, "Runa", Yard) { Purse = new Purse(500) }, Yard);
        var first = LogIn(_thor);

        await _game.Type(first, "get coins corpse");
        Assert.Equal(["You get 500 gold coins from the corpse of Runa."], first.Lines());
        await QuitAsync(first);

        var back = LogIn(_thor).Context.Player;
        Assert.NotSame(first.Context.Player, back);
        Assert.Equal(500, back.Purse.Coins);
        Assert.Empty(back.Inventory);
    }

    /// <summary>Each one's connection has the number that is the other's ID.</summary>
    [Fact]
    public async Task TwoPlayers_AreEachStoredAsThemselves_AlsoAfterANewLogin()
    {
        var first = LogIn(_thor, number: _freja);
        var freja = LogIn(_freja, number: _thor).Context.Player;
        first.Context.Player.Purse.Hold(100);
        freja.Purse.Hold(200);

        await AutosaveAsync();
        await EventuallyAsync(() => (Stored(_thor).Gold, Stored(_freja).Gold) == (100, 200));

        await QuitAsync(first);
        var back = LogIn(_thor, number: _freja).Context.Player;
        Assert.Equal((_thor, 100), (back.Id, back.Purse.Coins));
        back.Purse.Hold(101);
        freja.Purse.Hold(201);
        (back.SaveRequested, freja.SaveRequested) = (true, true);

        await SaveRequestedAsync();
        await EventuallyAsync(() => (Stored(_thor).Gold, Stored(_freja).Gold) == (101, 201));
        Assert.Equal(("Thor", "Freja"), (Stored(_thor).Name, Stored(_freja).Name));
    }

    // ===== Scenario 6: room messages =====

    [Fact]
    public void ARoomMessage_SaysYouToThor_AndHisNameToFreja()
    {
        var thor = LogIn(_thor, number: _freja);
        var freja = LogIn(_freja, number: _thor);

        _game.Act.ToChar(thor.Context.Player, "$N shine.", thor.Context.Player);
        _game.Act.RoomIsTold(thor.Context.Player, "$n shines.");

        Assert.Equal(["You shine."], thor.Lines());
        Assert.Equal(["Thor shines."], freja.Lines());
    }

    // ===== Helpers =====

    /// <summary>Enters the game as at login: a new player from what is saved, on a new connection.</summary>
    private TestConnection LogIn(int character, int? number = null)
    {
        var connection = _game.Connect(Load(character), number ?? ++_lastConnection);
        _connections.Add(connection);
        return connection;
    }

    /// <summary>Leaves the game and is saved, as after quit.</summary>
    private async Task QuitAsync(TestConnection connection)
    {
        _game.Leave(connection);
        Assert.True(await _game.Service<CharacterSaveQueue>().QueueSaveAndWaitAsync(connection.Context.Player));
    }

    private PlayerState InTheWorldWithoutAConnection()
    {
        var thor = Load(_thor);
        _world.Population.Enter(thor, Yard);
        Assert.Equal(0, _game.Service<ConnectionRegistry>().Count);
        return thor;
    }

    private PlayerState Load(int character) => CharacterMapper.ToPlayerState(
        Stored(character), _world, TestAffects.Definitions, NullLogger.Instance);

    private async Task AutosaveAsync()
    {
        using (await _game.Service<GameStateGate>().EnterAsync(CancellationToken.None))
        {
            await _game.Service<GameTickService>().ProcessAutoSaveAsync(CancellationToken.None);
        }
    }

    private async Task SaveRequestedAsync()
    {
        using (await _game.Service<GameStateGate>().EnterAsync(CancellationToken.None))
        {
            _game.Service<GameTickService>().ProcessRequestedSaves(CancellationToken.None);
        }
    }

    private void Hit(ICombatant attacker, ICombatant victim, int damage)
    {
        var attempt = Attack.Start(attacker, victim, AttackRules.Standard(_world), Sight.Standard);
        _game.Service<CombatDamage>().Apply(Assert.IsType<AttackAttempt.Allowed>(attempt).Attack, damage);
    }

    private int _trolls;

    private MobInstance Troll(int room)
    {
        var troll = new MobInstance(++_trolls, new MobDefinition(
            100, "troll", "a troll", "A troll is here.", "Desc", 5, "Troll", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, new List<MobAttack>(), null) with { ParsedFlags = MobFlags.Memory });
        _world.Population.Enter(troll, room);
        return troll;
    }

    private static Character NewCharacter(Account account, string name) => new()
    {
        Account = account, Name = name, Race = "human", CharacterClass = "cleric", Sex = "Male", Level = 10,
        RoomId = Yard, HitPoints = 100, MaxHitPoints = 100, Mana = 100, MaxMana = 100, Movement = 100, MaxMovement = 100,
        CreatedAt = DateTime.UtcNow
    };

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
