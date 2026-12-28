using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Characters;

/// <summary>
/// Dying is a countdown to death, and only help gets Thor out of it (docs/intents/47-dying-is-a-countdown.md). What a
/// login does with those saved while dying is in <c>CharacterMapperPersistenceTests</c>.
/// </summary>
public sealed class DyingTests : IDisposable
{
    // Not 0 or 1: this world has no Void and no Limbo, so nobody is moved for being idle
    private const int Yard = 10;
    private const int Hall = 11;
    private const int Temple = CharacterStart.StartRoom;

    private const string Bleeding = "You lie on the ground suffering from bleeding wounds...";
    private const string SeenBleeding = "Thor lies immobile on the ground, suffering...";
    private const string LastHeartbeat = "You can only lie still as the last heartbeat ebbs...";
    private const string SeenLastHeartbeat = "Thor suffers from blood lack, and the lack of a beating heart...";
    private const string BadShape = "You are in a pretty bad shape, unable to do anything!";

    /// <summary>What anyone who dies with 5000 experience at level 5 reads, whatever killed them.</summary>
    private static readonly string[] Death =
        ["You are dead!  Sorry...", "You lose 3333 experience points."];

    /// <summary>What those around him read then.</summary>
    private static readonly string[] SeenDeath =
        ["Thor is dead!  R.I.P.", "Your blood freezes as you hear Thor's death cry."];

    private readonly BuffFixture _files = new();
    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;

    public DyingTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", []),
            new RoomDefinition(Hall, "Hall", "Echoes.", []),
            new RoomDefinition(Temple, "Temple", "Marble.", [])
        };
        var portal = new ObjectInstance(1, new ObjectDefinition(
            50, "portal", "a portal", "A portal is here.", "Desc", "Portal",
            new List<string>(), new List<string>(), null, new List<int> { Hall, 0, -1, -1, -1, -1 },
            0, 0, new List<IStatModifier>()));
        var objects = rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>());
        objects[Yard].Add(portal);
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            objects,
            new List<ZoneDefinition>());
    }

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _files.Dispose();
    }

    // ===== Scenarios 1 and 2: bleeding to death =====

    [Fact]
    public void EachGameHour_HeLosesHitPoints_AndTheSixthKillsHim()
    {
        var game = Game();
        var (thor, freja) = (Player(game, 1, "Thor"), Player(game, 2, "Freja"));
        var priest = Player(game, 3, "Priest", Temple);
        var player = Down(thor, -3);

        foreach (var (hitPoints, position, state) in new[]
                 {
                     (-4, Position.Incapacitated, "incapacitated and will slowly die, if not aided."),
                     (-5, Position.Incapacitated, "incapacitated and will slowly die, if not aided."),
                     (-6, Position.MortallyWounded, "mortally wounded, and will die soon, if not aided."),
                     (-8, Position.MortallyWounded, "mortally wounded, and will die soon, if not aided."),
                     (-10, Position.MortallyWounded, "mortally wounded, and will die soon, if not aided.")
                 })
        {
            game.Regenerate();

            Assert.Equal((hitPoints, position), (player.HitPoints, player.Position));
            Assert.Equal([Bleeding, $"You are {state}"], thor.Lines());
            Assert.Equal([SeenBleeding, $"Thor is {state}"], freja.Lines());
        }

        game.Regenerate();

        Assert.Equal([LastHeartbeat, .. Death], thor.Lines());
        // Read where he lay, and not in the temple he comes back in
        Assert.Equal([SeenLastHeartbeat, .. SeenDeath], freja.Lines());
        Assert.Empty(priest.Lines());
        AssertDied(player, Yard);
    }

    /// <summary>In the temple the troll would find him in the same room, and go on.</summary>
    [Theory]
    [InlineData(Yard)]
    [InlineData(Temple)]
    public async Task BledToDeath_TheTrollStops_AndNobodyIsRewarded(int room)
    {
        var game = Game();
        var (thor, freja) = (Player(game, 1, "Thor", room), Player(game, 2, "Freja", room));
        var sword = Sword();
        thor.Context.Player.AddToInventory(sword);
        var player = Down(thor, -10);
        var troll = Troll(player, room);
        var (trolls, frejas) = (troll.Experience, freja.Context.Player.Experience);

        game.Regenerate();

        AssertDied(player, room);
        Assert.Empty(player.Inventory);
        Assert.Contains(sword, Corpse(room).Contents);
        Assert.Null(troll.Fighting);
        Assert.Equal((trolls, frejas), (troll.Experience, freja.Context.Player.Experience));

        await Round(game);
        game.Regenerate(); // he is in no room, so nothing hurts or heals him, and he doesn't die twice
        AssertDied(player, room);
    }

    // ===== Any other death (docs/intents/49-death-leads-to-the-main-menu.md) =====

    /// <summary>Both hit whatever they fight, and either's blow is enough.</summary>
    [Theory]
    [InlineData(Yard)]
    [InlineData(Temple)]
    public async Task OfTwoTrolls_TheFirstKillsHim_AndTheSecondDoesNothing(int room)
    {
        var game = Game();
        var (thor, freja) = (Player(game, 1, "Thor", room), Player(game, 2, "Freja", room));
        var player = Down(thor, -10);
        var trolls = new[] { Troll(player, room), Troll(player, room, id: 101) };

        await Round(game);

        AssertDied(player, room);
        Assert.All(trolls, troll => Assert.Null(troll.Fighting));
        Assert.Equal(Death, thor.Lines().TakeLast(2));
        Assert.Single(freja.Lines(), "Thor is dead!  R.I.P.");
        Assert.Equal(ConnectionState.Dead, thor.Context.LeadsTo);

        await Round(game);
        AssertDied(player, room);
        Assert.Empty(thor.Lines());
    }

    [Fact]
    public async Task ASpellFromAnotherPlayer_IsADeathAsAnyOther()
    {
        var game = Game();
        var (thor, freja) = (Player(game, 1, "Thor"), Player(game, 2, "Freja"));
        var player = Down(thor, -10);
        var caster = freja.Context.Player;
        caster.SetSpell(new SpellId(32), 100);
        caster.Fighting = player; // so that it is allowed outside the player killing rooms

        await game.Type(freja, "cast 'magic missile' thor");

        AssertDied(player, Yard);
        Assert.Null(caster.Fighting);
        Assert.Equal(Death, thor.Lines().TakeLast(2));
        Assert.Contains("Thor is dead!  R.I.P.", freja.Lines());
        Assert.Equal(ConnectionState.Dead, thor.Context.LeadsTo);
    }

    // ===== Scenario 3: rescued =====

    [Fact]
    public async Task ACureThatIsNotEnough_SlowsTheBleeding()
    {
        var game = Game(cure: 4);
        var (thor, runa) = (Player(game, 1, "Thor"), Player(game, 2, "Runa"));
        var player = Down(thor, -8);

        await game.Type(runa, "cast 'cure light' thor");
        game.Regenerate();

        Assert.Equal((-5, Position.Incapacitated), (player.HitPoints, player.Position));
    }

    [Theory]
    [InlineData(9, 5)]
    [InlineData(3, -1)]
    public async Task ACureThatIsEnough_EndsTheCountdown(int cure, int after)
    {
        var game = Game(cure);
        var (thor, runa) = (Player(game, 1, "Thor"), Player(game, 2, "Runa"));
        var player = Down(thor, -4);

        await game.Type(runa, "cast 'cure light' thor");
        Assert.Equal(after, player.HitPoints);
        game.Regenerate();

        Assert.Equal(Position.Standing, player.Position);
        Assert.True(player.HitPoints > after);
        Assert.DoesNotContain(Bleeding, thor.Lines());
    }

    // ===== Scenario 4: quitting =====

    /// <summary>The troll is his opponent too when it attacked him as he lay there, until its first hit.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Quitting_KillsHim_AsAnyOtherDeath(bool hasOpponent)
    {
        var game = Game();
        var (thor, freja) = (Player(game, 1, "Thor"), Player(game, 2, "Freja"));
        var player = Down(thor, -4);
        var troll = Troll(player, Yard);
        player.Fighting = hasOpponent ? troll : null;

        Assert.Equal(CommandOutcome.Continue, await game.Type(thor, "quit"));

        Assert.Equal(["You die before your time...", .. Death], thor.Lines());
        Assert.Equal(SeenDeath, freja.Lines());
        AssertDied(player, Yard);
        Assert.Equal("The corpse of Thor is lying here.", Corpse(Yard).Definition.LongDescription);
        Assert.Null(troll.Fighting);
        Assert.True(thor.Context.Ended.IsCancellationRequested);
        Assert.Equal(ConnectionState.Dead, thor.Context.LeadsTo);

        await game.Type(thor, "quit"); // nothing more he types runs
        Assert.Empty(thor.Lines());
    }

    // ===== Scenario 5: no other way out =====

    [Theory]
    [InlineData("recall", -4, Position.Incapacitated, BadShape)]
    [InlineData("recall", -8, Position.MortallyWounded, BadShape)]
    [InlineData("recall", 50, Position.Sleeping, "In your dreams, or what?")]
    [InlineData("recall", 50, Position.Resting, "Nah... You feel too relaxed to do that..")]
    [InlineData("recall", 50, Position.Sitting, "Maybe you should get on your feet first?")]
    [InlineData("enter portal", -4, Position.Incapacitated, BadShape)]
    [InlineData("enter portal", -8, Position.MortallyWounded, BadShape)]
    [InlineData("enter portal", 50, Position.Sleeping, "In your dreams, or what?")]
    [InlineData("enter portal", 50, Position.Resting, "Nah... You feel too relaxed to do that..")]
    [InlineData("enter portal", 50, Position.Sitting, "Maybe you should get on your feet first?")]
    public async Task UnlessHeStands_HeStaysWhereHeIs(string line, int hitPoints, Position position, string answer)
    {
        var game = Game();
        var (thor, freja) = (Player(game, 1, "Thor"), Player(game, 2, "Freja"));
        var player = thor.Context.Player;
        (player.HitPoints, player.Position) = ((short)hitPoints, position);

        await game.Type(thor, line);

        Assert.Equal([answer], thor.Lines());
        Assert.Empty(freja.Lines());
        Assert.Equal((Yard, position), (player.RoomId, player.Position));
    }

    [Theory]
    [InlineData("recall", "You can't recall while fighting!")]
    [InlineData("enter portal", "No way!  You're fighting for your life!")]
    public async Task InAFight_HeStaysWhereHeIs(string line, string answer)
    {
        var game = Game();
        var thor = Player(game, 1, "Thor");
        var player = thor.Context.Player;
        (player.Fighting, player.Position) = (Troll(player, Yard), Position.Fighting);

        await game.Type(thor, line);

        Assert.Equal([answer], thor.Lines());
        Assert.Equal(Yard, player.RoomId);
    }

    [Theory]
    [InlineData("recall", Temple)]
    [InlineData("enter portal", Hall)]
    public async Task Standing_HeGetsThere(string line, int room)
    {
        var game = Game();
        var thor = Player(game, 1, "Thor");

        await game.Type(thor, line);

        Assert.Equal(room, thor.Context.Player.RoomId);
    }

    // ===== Scenario 6: the connection makes no difference =====

    [Fact]
    public void WithoutAConnection_HeBleedsOn_AndIsStillDyingWhenHisPlayerIsBack()
    {
        var game = Game();
        var thor = Player(game, 1, "Thor");
        var player = Down(thor, -4);
        game.LoseLink(thor);

        game.Regenerate();
        Assert.Equal((-5, Position.Incapacitated), (player.HitPoints, player.Position));

        var back = new TestConnection(50, player);
        _disposables.Insert(0, back);
        game.Reconnect(back);
        game.Regenerate();
        Assert.Equal((-6, Position.MortallyWounded), (player.HitPoints, player.Position));
        Assert.Contains(Bleeding, back.Lines());

        game.LoseLink(back);
        game.Regenerate();
        game.Regenerate();
        game.Regenerate();
        AssertDied(player, Yard);
    }

    /// <summary>The idle count would have him out of the game, and standing at the next login.</summary>
    [Fact]
    public void WhileHeIsDying_TheIdleCountDoesntTakeHimOutOfTheGame()
    {
        var game = Game();
        var thor = Player(game, 1, "Thor");
        game.LoseLink(thor);
        game.PassIdleHours(24);
        var player = Down(thor, -4);

        game.PassIdleHours(1);

        Assert.Contains(player, _world.Population.Players);
        game.Regenerate();
        Assert.Equal(-5, player.HitPoints);
    }

    // ===== Helpers =====

    /// <summary>
    /// As after any death: out of the world, to come back in the temple with 1 hit point, one penalty, and one corpse
    /// where he lay.
    /// </summary>
    private void AssertDied(PlayerState player, int room)
    {
        Assert.DoesNotContain(player, _world.Population.Players);
        Assert.DoesNotContain(player, _world.Population.PlayersIn(room));
        Assert.DoesNotContain(player, _world.Population.PlayersIn(Temple));
        Assert.Equal((Temple, 1, Position.Standing), (player.RoomId, player.HitPoints, player.Position));
        Assert.Equal(5000 - 3333, player.Experience);
        Assert.Null(player.Fighting);
        Corpse(room);
    }

    private ObjectInstance Corpse(int room) => Assert.Single(Corpses(room));

    private IEnumerable<ObjectInstance> Corpses(int room) =>
        _world.GetObjectsInRoom(room).Where(thing => thing.Definition.Name.Contains("corpse"));

    private static PlayerState Down(TestConnection connection, int hitPoints)
    {
        var player = connection.Context.Player;
        player.HitPoints = (short)hitPoints;
        player.Position = hitPoints < -5 ? Position.MortallyWounded : Position.Incapacitated;
        return player;
    }

    private static Task Round(TestGame game) =>
        game.Service<GameTickService>().ProcessCombatRoundAsync(CancellationToken.None);

    /// <summary>A game where cure light restores exactly this much, and dice of 50 always hit.</summary>
    private TestGame Game(int cure = 1)
    {
        var spells = SpellTree.Shipped();
        spells.Spell(16)["effects"]![0]!["amount"] = cure;
        var game = new TestGame(_world, new FixedRandom(50), spells: _files.Spells(spells));
        _disposables.Insert(0, game);
        return game;
    }

    /// <summary>A warrior who has learned cure light.</summary>
    private TestConnection Player(TestGame game, int id, string name, int room = Yard)
    {
        var player = new PlayerState(id, name, room, level: 5, "warrior", "human", sex: Sex.Male)
        {
            MaxHitPoints = 100, HitPoints = 100, Mana = 100, MaxMana = 100, Experience = 5000
        };
        player.SetSpell(new SpellId(16), 100);
        var connection = game.Connect(player);
        _disposables.Insert(0, connection);
        return connection;
    }

    private static ObjectInstance Sword() => new(2, new ObjectDefinition(
        51, "sword", "a sword", "A sword is here.", "Desc", "Other",
        new List<string> { "Take" }, new List<string>(), null, new List<int>(), 1, 10, new List<IStatModifier>()));

    /// <summary>A troll already fighting that opponent.</summary>
    private MobInstance Troll(ICombatant opponent, int room, int id = 100)
    {
        var troll = new MobInstance(id, new MobDefinition(
            100, "troll", "a troll", "A troll is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, [new MobAttack.Blow(100, DamageType.Hit, new Dice(1, 4, 1))], null))
        {
            Fighting = opponent,
            Position = Position.Fighting
        };
        _world.Population.Enter(troll, room);
        return troll;
    }
}
