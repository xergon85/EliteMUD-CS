using EliteMud.Application.Commands;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>What a player and the room see when someone types "kick" (legacy do_kick, act.offensive.c:648).</summary>
public sealed class KickCommandTests : IDisposable
{
    private const int Yard = 1;
    private const int Temple = 2;
    private const int Pit = 3;

    // The low roll passes every skill check; the high one fails them all
    private const int Lucky = 1;
    private const int Unlucky = 1000;

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private int _ids;

    public KickCommandTests()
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

    [Fact]
    public async Task Kick_AGuard_HurtsTheGuard_AndStartsTheFight()
    {
        var game = Game(Lucky);
        var kicker = Kicker(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(kicker, "kick guard");

        Assert.Equal(new[] { "Your kick hits a guard [5]" }, kicker.Lines());
        Assert.Equal(new[] { "Kicker kicks a guard!" }, onlooker.Lines());
        Assert.Equal(guard.MaxHitPoints - 5, guard.HitPoints);
        Assert.Same(guard, kicker.Context.Player.Fighting);
        Assert.Same(kicker.Context.Player, guard.Fighting);
        Assert.Equal(CombatConstants.WaitStates.Kick, kicker.Context.Player.WaitState);
    }

    [Fact]
    public async Task Kick_SomeoneElseInAFight_KicksThem_AndTheFightGoesOn()
    {
        var game = Game(Lucky);
        var kicker = Kicker(game);
        var guard = Mob("guard");
        var orc = Mob("orc");
        Fight(kicker, guard);

        await game.Type(kicker, "kick orc");

        Assert.Equal(new[] { "Your kick hits an orc [5]" }, kicker.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Same(guard, kicker.Context.Player.Fighting);
        Assert.Same(kicker.Context.Player, orc.Fighting);
    }

    [Theory]
    [InlineData("kick")]
    [InlineData("kick nobody")]
    public async Task Kick_NobodyInAFight_KicksTheOpponent(string line)
    {
        var game = Game(Lucky);
        var kicker = Kicker(game);
        var guard = Mob("guard");
        var orc = Mob("orc");
        Fight(kicker, guard);

        await game.Type(kicker, line);

        Assert.Equal(new[] { "Your kick hits a guard [5]" }, kicker.Lines());
        Assert.Null(orc.Fighting);
    }

    [Theory]
    [InlineData("kick")]
    [InlineData("kick nobody")]
    public async Task Kick_Nobody_AsksWho(string line)
    {
        var game = Game(Lucky);
        var kicker = Kicker(game);
        var guard = Mob("guard");

        await game.Type(kicker, line);

        Assert.Equal(new[] { "Kick who?" }, kicker.Lines());
        Assert.Null(guard.Fighting);
    }

    [Fact]
    public async Task Kick_Yourself_IsRefused()
    {
        var game = Game(Lucky);
        var kicker = Kicker(game);

        await game.Type(kicker, "kick kicker");

        Assert.Equal(new[] { "Aren't we funny today..." }, kicker.Lines());
        Assert.Null(kicker.Context.Player.Fighting);
    }

    [Fact]
    public async Task Kick_InALawfulRoom_IsRefused()
    {
        var game = Game(Lucky);
        var kicker = Kicker(game, Temple);
        var guard = Mob("guard", Temple);

        await game.Type(kicker, "kick guard");

        Assert.Equal(
            new[] { "No.  You can't bring yourself to hurt someone here, in this place." }, kicker.Lines());
        Assert.Null(guard.Fighting);
    }

    [Fact]
    public async Task Kick_APlayer_IsRefused_OutsideAPlayerKillingRoom()
    {
        var game = Game(Lucky);
        var kicker = Kicker(game);
        var rival = Player(game, "Rival");

        await game.Type(kicker, "kick rival");

        Assert.Equal(new[] { "Player killing is not allowed." }, kicker.Lines());
        Assert.Empty(rival.Lines());
        Assert.Null(rival.Context.Player.Fighting);
    }

    [Theory]
    [InlineData(Lucky, "Your kick hits Rival [5]", "Kicker kicks you! [5]", "Kicker kicks Rival!")]
    [InlineData(Unlucky, "You try to kick Rival, but miss!", "Kicker tries to kick you, but misses!",
        "Kicker tries to kick Rival, but misses!")]
    public async Task Kick_APlayer_IsSeenByTheVictimToo(int roll, string toKicker, string toVictim, string toOthers)
    {
        var game = Game(roll);
        var kicker = Kicker(game, Pit);
        var rival = Player(game, "Rival", Pit);
        var onlooker = Player(game, "Onlooker", Pit);

        await game.Type(kicker, "kick rival");

        Assert.Equal(new[] { toKicker }, kicker.Lines());
        Assert.Equal(new[] { toVictim }, rival.Lines());
        Assert.Equal(new[] { toOthers }, onlooker.Lines());
    }

    [Fact]
    public async Task Kick_AnOpponentWhoHasLeft_IsRefused()
    {
        var game = Game(Lucky);
        var kicker = Kicker(game, Pit);
        var rival = Player(game, "Rival", Pit);
        kicker.Context.Player.Fighting = rival.Context.Player;
        _world.Population.Move(rival.Context.Player, Yard);

        await game.Type(kicker, "kick");

        Assert.Equal(new[] { "They aren't here." }, kicker.Lines());
        Assert.Equal(100, rival.Context.Player.HitPoints);
        Assert.Equal(0, kicker.Context.Player.WaitState);
    }

    [Fact]
    public async Task Kick_WithoutTheSkill_OrSittingDown_IsRefused()
    {
        var game = Game(Lucky);
        var novice = Player(game, "Novice");
        var kicker = Kicker(game);
        kicker.Context.Player.Position = Position.Sitting;
        var guard = Mob("guard");

        await game.Type(novice, "kick guard");
        await game.Type(kicker, "kick guard");

        Assert.Equal(new[] { "You don't know how to kick!" }, novice.Lines());
        Assert.Equal(new[] { "You can't kick while sitting down!" }, kicker.Lines());
        Assert.Null(guard.Fighting);
    }

    private TestGame Game(int roll)
    {
        var game = new TestGame(_world, new FixedRandom(roll));
        _disposables.Add(game);
        return game;
    }

    private TestConnection Kicker(TestGame game, int room = Yard)
    {
        var kicker = Player(game, "Kicker", room);
        kicker.Context.Player.SetSkill(SkillType.Kick, 100);
        return kicker;
    }

    private TestConnection Player(TestGame game, string name, int room = Yard)
    {
        var connection = game.Connect(
            new PlayerState(++_ids, name, room, level: 10, "warrior", "human", sex: 1)
            {
                MaxHitPoints = 100, HitPoints = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Mob(string name, int room = Yard)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, name == "orc" ? "an orc" : $"a {name}", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), new List<string>(), 10, 100, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, room);
        return mob;
    }

    private static void Fight(TestConnection player, MobInstance mob)
    {
        player.Context.Player.Fighting = mob;
        player.Context.Player.Position = Position.Fighting;
        mob.Fighting = player.Context.Player;
    }
}
