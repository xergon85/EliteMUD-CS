using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>The attack rules in the game tick: in a fight that is already going on, and for mobs about to start one.</summary>
public sealed class CombatRoundRuleTests : IDisposable
{
    private const int Yard = 1;
    private const int Temple = 2;

    private readonly List<IDisposable> _disposables = new();
    private readonly List<IAttackRule> _rules;
    private readonly WorldState _world;
    private readonly TestGame _game;
    private int _ids;

    public CombatRoundRuleTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()),
            new RoomDefinition(Temple, "Temple", "Incense.", new List<ExitDefinition>(), RoomFlags.Lawful)
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
        _rules = AttackRules.Standard(_world).InOrder.ToList();
        _game = new TestGame(_world, new FixedRandom(20), new AttackRules(_rules)); // a 20 always hits
        _disposables.Add(_game);
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    [Fact]
    public async Task ANewRule_EndsAPlayersFight_AndTellsThemOnce()
    {
        var player = Player("Fighter");
        player.Context.Player.SetSkill(SkillType.SecondAttack, 100); // a 20 is under 100: every extra attack happens
        player.Context.Player.SetSkill(SkillType.ThirdAttack, 100);
        var guard = Mob("guard");
        Fight(player.Context.Player, guard);
        Fight(guard, player.Context.Player);
        await _game.Tick();
        Assert.Equal(4, player.Lines().Count); // three hits, and the guard's
        var (guardHitPoints, playerHitPoints) = (guard.HitPoints, player.Context.Player.HitPoints);

        _rules.Add(new NotOnASunday());
        await _game.Tick();
        await _game.Tick();

        Assert.Equal(new[] { "Not on a Sunday." }, player.Lines());
        Assert.Equal(guardHitPoints, guard.HitPoints);
        Assert.Equal(playerHitPoints, player.Context.Player.HitPoints);
        AssertNotFighting(player.Context.Player);
        AssertNotFighting(guard);
    }

    /// <summary>The player rests, so the guard's swing is the one that is refused.</summary>
    [Fact]
    public async Task ANewRule_EndsAMobsFight_AndTellsThePlayerOnce()
    {
        var player = Player("Fighter");
        var guard = Mob("guard");
        Fight(player.Context.Player, guard);
        Fight(guard, player.Context.Player);
        player.Context.Player.Position = Position.Resting;

        _rules.Add(new NotOnASunday());
        await _game.Tick();
        await _game.Tick();

        Assert.Equal(new[] { "A guard stops fighting you." }, player.Lines());
        Assert.Equal(100, player.Context.Player.HitPoints);
        AssertNotFighting(player.Context.Player);
        AssertNotFighting(guard);
    }

    [Fact]
    public async Task ANewRule_EndsAFightBetweenPlayers_AndTellsEachOnce()
    {
        var player = Player("Fighter");
        var rival = Player("Rival");
        var onlooker = Player("Onlooker");
        Fight(player.Context.Player, rival.Context.Player);
        Fight(rival.Context.Player, player.Context.Player);

        _rules.Add(new NotOnASunday());
        await _game.Tick();
        await _game.Tick();

        Assert.Equal(new[] { "Not on a Sunday." }, player.Lines());
        Assert.Equal(new[] { "Fighter stops fighting you." }, rival.Lines());
        Assert.Empty(onlooker.Lines());
        AssertNotFighting(player.Context.Player);
        AssertNotFighting(rival.Context.Player);
    }

    /// <summary>Only the two of them stop: the guard goes on fighting someone else.</summary>
    [Fact]
    public async Task ARefusedAttacker_LeavesTheVictimsOtherFightAlone()
    {
        var player = Player("Fighter");
        var rival = Player("Rival");
        var guard = Mob("guard");
        Fight(player.Context.Player, guard);
        Fight(guard, rival.Context.Player);

        _rules.Add(new NotFor(player.Context.Player));
        await _game.Tick();

        AssertNotFighting(player.Context.Player);
        Assert.Same(rival.Context.Player, guard.Fighting);
        Assert.True(rival.Context.Player.HitPoints < 100);
    }

    [Fact]
    public async Task AnErrorInOnesTurn_DoesNotStopTheOthers()
    {
        var player = Player("Fighter");
        var rival = Player("Rival");
        var guard = Mob("guard");
        var orc = Mob("orc");
        foreach (var fighter in new ICombatant[] { player.Context.Player, rival.Context.Player })
        {
            Fight(fighter, guard);
        }

        Fight(guard, player.Context.Player);
        Fight(orc, rival.Context.Player);

        _rules.Add(new BrokenFor(player.Context.Player, guard));
        await _game.Tick();

        Assert.Equal(97, guard.HitPoints); // only the rival's hit
        Assert.Equal(100, player.Context.Player.HitPoints);
        Assert.True(rival.Context.Player.HitPoints < 100);
    }

    [Theory]
    [InlineData(MobFlags.Aggressive)]
    [InlineData(MobFlags.Memory)]
    public async Task InALawfulRoom_MobsLeaveAPlayerAlone(MobFlags flags)
    {
        var player = Player("Visitor", Temple);
        var mob = Mob("guard", Temple, flags);
        mob.RememberPlayer(player.Context.Player.Id);

        for (var i = 0; i < 5; i++)
        {
            await _game.Tick();
            Assert.Null(mob.Fighting);
            Assert.Null(player.Context.Player.Fighting);
        }

        Assert.Empty(player.Lines());
        Assert.Equal(100, player.Context.Player.HitPoints);
    }

    [Theory]
    [InlineData(MobFlags.Aggressive)]
    [InlineData(MobFlags.Memory)]
    public async Task OutsideALawfulRoom_MobsAttackAPlayer(MobFlags flags)
    {
        var player = Player("Visitor");
        var mob = Mob("guard", Yard, flags);
        mob.RememberPlayer(player.Context.Player.Id);

        await _game.Tick();

        Assert.Same(player.Context.Player, mob.Fighting);
        Assert.Same(mob, player.Context.Player.Fighting);

        await _game.Tick();

        Assert.True(player.Context.Player.HitPoints < 100);
    }

    private static void Fight(ICombatant attacker, ICombatant victim)
    {
        attacker.Fighting = victim;
        attacker.Position = Position.Fighting;
    }

    private static void AssertNotFighting(ICombatant combatant)
    {
        Assert.Null(combatant.Fighting);
        Assert.Equal(Position.Standing, combatant.Position);
    }

    private TestConnection Player(string name, int room = Yard)
    {
        var connection = _game.Connect(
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
            100, name, $"a {name}", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), new List<string>(), 10, 100, 0, new List<MobAttack>(), null)
        {
            ParsedFlags = flags
        });
        _world.Population.Enter(mob, room);
        return mob;
    }

    private sealed class NotOnASunday : IAttackRule
    {
        public string WhyNot(ICombatant attacker, ICombatant victim) => "Not on a Sunday.";
    }

    private sealed class NotFor(ICombatant refused) : IAttackRule
    {
        public string? WhyNot(ICombatant attacker, ICombatant victim) => attacker == refused ? "Not you." : null;
    }

    private sealed class BrokenFor(params ICombatant[] attackers) : IAttackRule
    {
        public string? WhyNot(ICombatant attacker, ICombatant victim) =>
            attackers.Contains(attacker) ? throw new InvalidOperationException("Broken rule") : null;
    }
}
