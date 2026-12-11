using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>What a player and the room see when someone types "kill" (legacy do_hit, act.offensive.c:125).</summary>
public sealed class KillCommandTests : IDisposable
{
    private const int Yard = 1;
    private const int Temple = 2;
    private const int Pit = 3;

    // Melee dice: a natural 20 always hits, a natural 1 never does. A bare-handed 20 does 3 damage.
    private const int Hit = 20;
    private const int Miss = 1;

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private int _ids;

    public KillCommandTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()),
            new RoomDefinition(Temple, "Temple", "Incense.", new List<ExitDefinition>(), RoomFlags.Lawful),
            new RoomDefinition(Pit, "Pit", "Blood.", new List<ExitDefinition>(), RoomFlags.PkOk)
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    [Theory]
    [InlineData("kill guard")]
    [InlineData("k guard")]
    [InlineData("hit guard")]
    public async Task Kill_AGuard_StartsTheFight_AndWaitsARound(string line)
    {
        var game = Game(Hit);
        var killer = Player(game, "Killer");
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(killer, line);

        Assert.Equal(new[] { "You attack a guard!", "You hit a guard hard." }, killer.Lines());
        Assert.Equal(new[] { "Killer attacks a guard!", "Killer hits a guard hard." }, onlooker.Lines());
        Assert.Equal(guard.MaxHitPoints - 3, guard.HitPoints);
        Assert.Same(guard, killer.Context.Player.Fighting);
        Assert.Same(killer.Context.Player, guard.Fighting);
        Assert.Equal(1, killer.Context.Player.WaitState);
    }

    [Fact]
    public async Task Kill_AndMissing_WaitsToo()
    {
        var game = Game(Miss);
        var killer = Player(game, "Killer");
        var guard = Mob("guard");

        await game.Type(killer, "kill guard");

        Assert.Equal(new[] { "You attack a guard!", "You miss a guard with your hit." }, killer.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Same(guard, killer.Context.Player.Fighting);
        Assert.Equal(1, killer.Context.Player.WaitState);
    }

    /// <summary>The second position is that of someone who stood up again after being knocked down in the fight.</summary>
    [Theory]
    [InlineData("kill guard", Position.Fighting)]
    [InlineData("kill orc", Position.Fighting)]
    [InlineData("kill orc", Position.Standing)]
    public async Task Kill_InAFight_HitsNobody(string line, Position position)
    {
        var game = Game(Hit);
        var killer = Player(game, "Killer");
        var guard = Mob("guard");
        var orc = Mob("orc");
        killer.Context.Player.Fighting = guard;
        killer.Context.Player.Position = position;
        guard.Fighting = killer.Context.Player;

        await game.Type(killer, line);

        Assert.Equal(new[] { "You do the best you can!" }, killer.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Equal(orc.MaxHitPoints, orc.HitPoints);
        Assert.Null(orc.Fighting);
        Assert.Equal(0, killer.Context.Player.WaitState);
    }

    [Fact]
    public async Task Kill_Yourself_OnlyHurtsYourPride()
    {
        var game = Game(Hit);
        var killer = Player(game, "Killer");
        var onlooker = Player(game, "Onlooker");

        await game.Type(killer, "kill killer");

        Assert.Equal(new[] { "You hit yourself...OUCH!" }, killer.Lines());
        Assert.Equal(new[] { "Killer hits himself, and says OUCH!" }, onlooker.Lines());
        Assert.Equal(100, killer.Context.Player.HitPoints);
        Assert.Null(killer.Context.Player.Fighting);
        Assert.Equal(0, killer.Context.Player.WaitState);
    }

    [Fact]
    public async Task Kill_Nobody_SaysSo()
    {
        var game = Game(Hit);
        var killer = Player(game, "Killer");

        await game.Type(killer, "kill");
        await game.Type(killer, "kill nobody");

        Assert.Equal(new[] { "Who do you want to target?", "You don't see 'nobody' here." }, killer.Lines());
    }

    [Fact]
    public async Task Kill_SittingDown_IsRefused()
    {
        var game = Game(Hit);
        var killer = Player(game, "Killer");
        killer.Context.Player.Position = Position.Sitting;
        var guard = Mob("guard");

        await game.Type(killer, "kill guard");

        Assert.Equal(new[] { "You can't attack while sitting down!" }, killer.Lines());
        Assert.Null(guard.Fighting);
    }

    [Fact]
    public async Task Kill_InALawfulRoom_IsRefused()
    {
        var game = Game(Hit);
        var killer = Player(game, "Killer", Temple);
        var guard = Mob("guard", Temple);

        await game.Type(killer, "kill guard");

        Assert.Equal(
            new[] { "No.  You can't bring yourself to hurt someone here, in this place." }, killer.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Null(guard.Fighting);
        Assert.Null(killer.Context.Player.Fighting);
        Assert.Equal(0, killer.Context.Player.WaitState);
    }

    [Fact]
    public async Task Kill_APlayer_IsRefused_OutsideAPlayerKillingRoom()
    {
        var game = Game(Hit);
        var killer = Player(game, "Killer");
        var rival = Player(game, "Rival");

        await game.Type(killer, "kill rival");

        Assert.Equal(new[] { "Player killing is not allowed." }, killer.Lines());
        Assert.Empty(rival.Lines());
        Assert.Equal(100, rival.Context.Player.HitPoints);
        Assert.Null(rival.Context.Player.Fighting);
        Assert.Null(killer.Context.Player.Fighting);
        Assert.Equal(0, killer.Context.Player.WaitState);
    }

    [Theory]
    [InlineData(Hit, "You hit Rival hard.", "Killer hits you hard. [97/100 HP]", "Killer hits Rival hard.")]
    [InlineData(Miss, "You miss Rival with your hit.", "Killer misses you with their hit. [100/100 HP]",
        "Killer misses Rival with their hit.")]
    public async Task Kill_APlayer_IsSeenByTheVictimToo(int roll, string toKiller, string toVictim, string toOthers)
    {
        var game = Game(roll);
        var killer = Player(game, "Killer", Pit);
        var rival = Player(game, "Rival", Pit);
        var onlooker = Player(game, "Onlooker", Pit);

        await game.Type(killer, "kill rival");

        Assert.Equal(new[] { "You attack Rival!", toKiller }, killer.Lines());
        Assert.Equal(new[] { "Killer attacks you!", toVictim }, rival.Lines());
        Assert.Equal(new[] { "Killer attacks Rival!", toOthers }, onlooker.Lines());
    }

    /// <summary>The same line as in the combat rounds.</summary>
    [Fact]
    public async Task Kill_APlayerWhoDodges_TellsThem()
    {
        var game = Game(Hit);
        var killer = Player(game, "Killer", Pit);
        var rival = Player(game, "Rival", Pit);
        rival.Context.Player.SetSkill(SkillType.Dodge, 100);

        await game.Type(killer, "kill rival");

        var lines = rival.Lines();
        Assert.Equal(3, lines.Count);
        Assert.Equal("Killer attacks you!", lines[0]);
        Assert.Contains("dodge", lines[1]);
        Assert.Equal("Killer misses you with their hit. [100/100 HP]", lines[2]);
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(1, false)]
    public async Task Kill_AGuard_BringsInTheHelpers_UnlessItDied(short hitPoints, bool helps)
    {
        var game = Game(Hit);
        var killer = Player(game, "Killer");
        var guard = Mob("guard");
        guard.HitPoints = hitPoints;
        var helper = Mob("helper", flags: MobFlags.Helper);

        await game.Type(killer, "kill guard");

        Assert.Equal(helps ? killer.Context.Player : null, helper.Fighting);
    }

    private TestGame Game(int roll)
    {
        var game = new TestGame(_world, new FixedRandom(roll));
        _disposables.Add(game);
        return game;
    }

    private TestConnection Player(TestGame game, string name, int room = Yard)
    {
        var connection = game.Connect(
            new PlayerState(++_ids, name, room, level: 10, "warrior", "human", sex: 1)
            {
                MaxHitPoints = 100, HitPoints = 100, Movement = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Mob(string name, int room = Yard, MobFlags flags = default)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, name == "orc" ? "an orc" : $"a {name}", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), new List<string>(), 10, 100, 0, new List<MobAttack>(), null)
        {
            ParsedFlags = flags
        });
        _world.Population.Enter(mob, room);
        return mob;
    }
}
