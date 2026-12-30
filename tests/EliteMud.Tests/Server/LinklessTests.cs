using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Look;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;

namespace EliteMud.Tests.Server;

/// <summary>
/// A character without a connection fights, flees and dies as anyone, and others see that they are linkless
/// (docs/intents/44-linkless.md). How a connection ends and comes back, over sockets, is in <see cref="OneSessionTests"/>.
/// </summary>
public sealed class LinklessTests : IDisposable
{
    private const int Yard = 1;
    private const int Alley = 2;
    private const int Temple = CharacterStart.StartRoom;

    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _thor;
    private readonly TestConnection _freja;
    private readonly MobInstance _troll;
    private readonly List<TestConnection> _connections = [];

    public LinklessTests()
    {
        // Every way out of the yard leads to the alley, so a flee never depends on the direction rolled
        var exits = Enum.GetValues<Direction>().Select(direction => new ExitDefinition(direction, Alley)).ToList();
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", exits, RoomFlags.PkOk),
            new RoomDefinition(Alley, "Alley", "Narrow.", []),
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
        _game = new TestGame(_world, new FixedRandom(20));
        _thor = Connect(1, "Thor", sex: Sex.Male);
        _freja = Connect(2, "Freja", sex: Sex.Female);
        _troll = new MobInstance(1, new MobDefinition(
            100, "troll", "a troll", "A troll is here.", "Desc", 5, "Troll", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, [new MobAttack.Blow(100, DamageType.Bite, new Dice(2, 4, 1))], null));
        _world.Population.Enter(_troll, Yard);
    }

    private PlayerState Thor => _thor.Context.Player;

    private PlayerState Freja => _freja.Context.Player;

    public void Dispose()
    {
        _connections.ForEach(connection => connection.Dispose());
        _game.Dispose();
    }

    // ===== Scenarios 1 and 3: the fight, fleeing and dying =====

    [Fact]
    public async Task TheFightGoesOn_AndBothKeepHitting()
    {
        FightTheTroll();
        _game.LoseLink(_thor);

        await _game.Tick();
        var (thorsHits, trollsHits) = (Thor.HitPoints, _troll.HitPoints);
        Assert.True(thorsHits < 100);
        Assert.True(trollsHits < 1000);

        await _game.Tick();
        Assert.True(Thor.HitPoints < thorsHits);
        Assert.True(_troll.HitPoints < trollsHits);
        Assert.Same(_troll, Thor.Fighting);
        Assert.Same(Thor, _troll.Fighting);
    }

    [Fact]
    public async Task HeFlees_BelowHisWimpy()
    {
        FightTheTroll();
        Thor.WimpyLevel = 100;
        _game.LoseLink(_thor);

        await _game.Tick();

        Assert.Equal(Alley, Thor.RoomId);
        Assert.InRange(Thor.HitPoints, 1, 99);
        Assert.Null(Thor.Fighting);
        Assert.Null(_troll.Fighting);
        Assert.Contains("Thor panics, and attempts to flee.", _freja.Lines());
    }

    [Fact]
    public void APlayerWhoKillsHim_GetsTheUsualExperience_AndHePaysTheUsualPenalty()
    {
        var connected = KillThor(linkless: false);
        var linkless = KillThor(linkless: true);

        Assert.True(connected.KillerGained > 0);
        Assert.True(connected.VictimLost > 0);
        Assert.Equal(connected, linkless);
    }

    private static (int KillerGained, int VictimLost) KillThor(bool linkless)
    {
        using var arena = new LinklessTests();
        var (thor, freja) = (arena.Thor, arena.Freja);
        thor.Experience = 5000;
        thor.HitPoints = 5;
        if (linkless)
        {
            arena._game.LoseLink(arena._thor);
        }

        var attempt = Attack.Start(freja, thor, AttackRules.Standard(arena._world), Sight.Standard);
        var outcome = arena._game.Service<CombatDamage>()
            .Apply(Assert.IsType<AttackAttempt.Allowed>(attempt).Attack, 50);

        Assert.True(outcome.VictimDied);
        Assert.Equal(Temple, thor.RoomId);
        Assert.Single(arena._world.GetObjectsInRoom(Yard));
        return (freja.Experience, 5000 - thor.Experience);
    }

    // ===== Scenario 4: what others see =====

    [Fact]
    public async Task TheRoom_ShowsWhoIsLinkless_UntilTheyAreBack()
    {
        Assert.DoesNotContain("linkless", await SeenAsync("look"));

        _game.LoseLink(_thor);
        Assert.Matches(@"(?m)^Thor .*\(linkless\) is standing here\.", await SeenAsync("look"));

        _game.Reconnect(Track(new TestConnection(3, Thor)));
        var back = await SeenAsync("look");
        Assert.Contains("Thor", back);
        Assert.DoesNotContain("linkless", back);
    }

    /// <summary>Only the word is red, as in legacy (act.informative.c:418).</summary>
    [Fact]
    public void TheRoom_ShowsLinklessInLegacysColour_AfterTheNameAndTitle()
    {
        Thor.Title = "the Mighty";
        _game.LoseLink(_thor);

        var look = new LookHandler(
            _world, _game.Service<Things>(), _game.Service<RulesContent>(), _game.Service<ICharacterOutput>());

        Assert.Equal(
            "#CThor#N the Mighty (#Rlinkless#N) is standing here.", Assert.Single(look.Handle(Freja).PlayerLines));
    }

    [Theory]
    [InlineData("Male", "He's linkless at the moment.")]
    [InlineData("Female", "She's linkless at the moment.")]
    [InlineData("Neutral", "It's linkless at the moment.")]
    public async Task ATellAndAReply_SayTheyAreLinkless(string sex, string answer)
    {
        Thor.Sex = Sex.Find(sex)!;
        await _game.Type(_thor, "tell freja hello");
        _freja.Lines();
        _game.LoseLink(_thor);

        await _game.Type(_freja, "tell thor hi");
        Assert.Equal([answer], _freja.Lines());
        await _game.Type(_freja, "reply hi");
        Assert.Equal([answer], _freja.Lines());
        Assert.Null(Thor.LastTellSender);

        var back = Track(new TestConnection(3, Thor));
        _game.Reconnect(back);
        await _game.Type(_freja, "reply hi");
        Assert.Equal(["Freja tells you 'hi'"], back.Lines());
    }

    [Fact]
    public async Task Who_LeavesOutTheLinkless()
    {
        Assert.Contains("2 visible characters displayed.", await SeenAsync("who"));

        _game.LoseLink(_thor);
        var who = await SeenAsync("who");
        Assert.Contains("Freja", who);
        Assert.DoesNotContain("Thor", who);
        Assert.Contains("1 visible characters displayed.", who);

        _game.Reconnect(Track(new TestConnection(3, Thor)));
        Assert.Contains("Thor", await SeenAsync("who"));
    }

    /// <summary>What Freja reads when she types that.</summary>
    private async Task<string> SeenAsync(string line)
    {
        await _game.Type(_freja, line);
        return string.Join('\n', _freja.Lines());
    }

    private void FightTheTroll()
    {
        (Thor.Fighting, Thor.Position) = (_troll, Position.Fighting);
        (_troll.Fighting, _troll.Position) = (Thor, Position.Fighting);
    }

    private TestConnection Connect(int id, string name, Sex sex) =>
        Track(_game.Connect(new PlayerState(id, name, Yard, level: 10, "warrior", "human", sex)
        {
            HitPoints = 100, MaxHitPoints = 100
        }));

    private TestConnection Track(TestConnection connection)
    {
        _connections.Add(connection);
        return connection;
    }
}
