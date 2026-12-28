using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Characters;

/// <summary>
/// Thor gets up when his hit points allow it, whoever or whatever restored them (docs/intents/46-regain-consciousness.md).
/// </summary>
public sealed class RegainConsciousnessTests : IDisposable
{
    private const int Yard = 1;
    private const int Road = 2;
    private const string Own = "You regain consciousness.";
    private const string Seen = "Thor regains consciousness.";

    private readonly BuffFixture _files = new();
    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;

    public RegainConsciousnessTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", [new ExitDefinition(Direction.North, Road)]),
            new RoomDefinition(Road, "Road", "Dust.", new List<ExitDefinition>())
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _files.Dispose();
    }

    /// <summary>Scenario 1: up at once, told after the cure's own messages, and free to act.</summary>
    [Fact]
    public async Task ACureThatIsEnough_GetsHimUp_AndEveryoneIsTold()
    {
        var game = Game(cure: 9);
        var (thor, runa, freja) = (Player(game, 1, "Thor"), Player(game, 2, "Runa"), Player(game, 3, "Freja"));
        var player = Down(thor, -4, Position.Incapacitated);

        await game.Type(runa, "cast 'cure light' thor");

        Assert.Equal((5, Position.Standing), (player.HitPoints, player.Position));
        Assert.Equal(["You cast cure light on Thor, healing them for 9 hit points.", Seen], runa.Lines());
        // Not the magic words: only those awake hear them, and he was still down when she said them
        Assert.Equal(["Runa casts cure light on you, healing you for 9 hit points.", Own], thor.Lines());
        Assert.Equal(
            [BuffFixture.Heard("Runa", "cure light"), "Runa casts cure light on Thor.", Seen], freja.Lines());

        await game.Type(thor, "look");
        Assert.Contains("Yard", thor.Lines());
        await game.Type(thor, "north");
        Assert.Equal(Road, player.RoomId);
    }

    /// <summary>Scenario 2: better, but still down, which is not coming round.</summary>
    [Theory]
    [InlineData(4, -4, Position.Incapacitated)]
    [InlineData(7, -1, Position.Stunned)]
    public async Task ACureThatIsNotEnough_LeavesHimLessHurt_AndNobodyIsTold(int cure, int after, Position position)
    {
        var game = Game(cure);
        var (thor, runa, freja) = (Player(game, 1, "Thor"), Player(game, 2, "Runa"), Player(game, 3, "Freja"));
        var player = Down(thor, -8, Position.MortallyWounded);

        await game.Type(runa, "cast 'cure light' thor");

        Assert.Equal((after, position), (player.HitPoints, player.Position));
        Assert.Equal([$"You cast cure light on Thor, healing them for {cure} hit points."], runa.Lines());
        AssertNotTold(thor, freja);
    }

    /// <summary>Scenario 3: a game hour gives 8 with a constitution of 16, and he and the room are told once.</summary>
    [Fact]
    public void AGameHourThatIsEnough_GetsHimUp_AndEveryoneIsToldOnce()
    {
        var game = Game();
        var (thor, freja) = (Player(game, 1, "Thor"), Player(game, 3, "Freja"));
        var player = Down(thor, -1, Position.Stunned);

        game.Regenerate();
        game.Regenerate();

        Assert.Equal(Position.Standing, player.Position);
        Assert.Equal(15, player.HitPoints);
        Assert.Equal([Own], thor.Lines());
        Assert.Equal([Seen], freja.Lines());
    }

    /// <summary>Scenario 3: a constitution of 2 gives 1, and 0 is still stunned.</summary>
    [Fact]
    public void AGameHourThatIsNotEnough_LeavesHimStunned_AndNobodyIsTold()
    {
        var game = Game();
        var (thor, freja) = (Player(game, 1, "Thor"), Player(game, 3, "Freja"));
        var player = Down(thor, -1, Position.Stunned);
        player.Constitution = 2;

        game.Regenerate();

        Assert.Equal((0, Position.Stunned), (player.HitPoints, player.Position));
        Assert.Empty(thor.Lines());
        Assert.Empty(freja.Lines());
    }

    /// <summary>Scenario 4.</summary>
    [Theory]
    [InlineData(Position.Sleeping)]
    [InlineData(Position.Resting)]
    [InlineData(Position.Sitting)]
    public async Task SomeoneAsleepOrSeated_GetsHitPoints_AndStaysAsTheyAre(Position position)
    {
        var game = Game(cure: 9);
        var (thor, runa, freja) = (Player(game, 1, "Thor"), Player(game, 2, "Runa"), Player(game, 3, "Freja"));
        var player = Down(thor, 10, position);

        await game.Type(runa, "cast 'cure light' thor");
        Assert.Equal((19, position), (player.HitPoints, player.Position));

        game.Regenerate();
        Assert.Equal((27, position), (player.HitPoints, player.Position));
        AssertNotTold(thor, runa, freja);
    }

    /// <summary>Scenario 5: he had stopped fighting, and the troll's next hit draws him in as it does anyone.</summary>
    [Fact]
    public async Task CuredWhileTheTrollStillHits_HeStands_AndTheNextHitDrawsHimIn()
    {
        var game = Game(cure: 50);
        var (thor, runa) = (Player(game, 1, "Thor"), Player(game, 2, "Runa"));
        var player = Down(thor, -4, Position.Incapacitated);
        var troll = Troll(player);

        await game.Type(runa, "cast 'cure light' thor");
        Assert.Equal((46, Position.Standing), (player.HitPoints, player.Position));
        Assert.Null(player.Fighting);

        await Round(game);

        Assert.InRange(player.HitPoints, 1, 45);
        Assert.Same(troll, player.Fighting);
        Assert.Equal(Position.Fighting, player.Position);
    }

    /// <summary>
    /// Scenario 5: the stunned keep their opponent. The cure leaves him standing, so his first turn goes to getting into
    /// the fighting position, silently, and then he hits.
    /// </summary>
    [Fact]
    public async Task CuredWhileStunnedInAFight_HeGetsIntoPosition_AndFightsOn()
    {
        var game = Game(cure: 50);
        var (thor, runa) = (Player(game, 1, "Thor"), Player(game, 2, "Runa"));
        var player = Down(thor, -1, Position.Stunned);
        var troll = Troll(player);
        player.Fighting = troll;

        await game.Type(runa, "cast 'cure light' thor");
        Assert.Equal(Position.Standing, player.Position);
        Assert.Same(troll, player.Fighting);

        await Round(game);
        Assert.Equal(Position.Fighting, player.Position);
        Assert.Equal(troll.MaxHitPoints, troll.HitPoints);

        await Round(game);
        Assert.True(troll.HitPoints < troll.MaxHitPoints);
        Assert.Same(troll, player.Fighting);
    }

    /// <summary>Scenario 6: above the maximum stays there. Below stunned they bleed (<see cref="DyingTests"/>).</summary>
    [Fact]
    public void AGameHour_LeavesSomeoneAboveTheirMaximumAsTheyWere()
    {
        var game = Game();
        var thor = Player(game, 1, "Thor");
        var player = Down(thor, 110, Position.Standing);

        game.Regenerate();

        Assert.Equal((110, Position.Standing), (player.HitPoints, player.Position));
        Assert.Empty(thor.Lines());
    }

    /// <summary>
    /// The whole table, at its limits. Someone loaded standing below 0 isn't knocked down, and a position better than
    /// the hit points allow doesn't get worse.
    /// </summary>
    [Theory]
    [InlineData(-10, Position.MortallyWounded, 4, -6, Position.MortallyWounded, false)]
    [InlineData(-10, Position.MortallyWounded, 5, -5, Position.Incapacitated, false)]
    [InlineData(-10, Position.MortallyWounded, 7, -3, Position.Incapacitated, false)]
    [InlineData(-10, Position.MortallyWounded, 8, -2, Position.Stunned, false)]
    [InlineData(-10, Position.MortallyWounded, 10, 0, Position.Stunned, false)]
    [InlineData(-10, Position.MortallyWounded, 11, 1, Position.Standing, true)]
    [InlineData(-20, Position.MortallyWounded, 5, -15, Position.MortallyWounded, false)]
    [InlineData(-8, Position.Stunned, 1, -7, Position.Stunned, false)]
    [InlineData(-4, Position.Standing, 2, -2, Position.Standing, false)]
    [InlineData(-4, Position.Standing, 9, 5, Position.Standing, false)]
    [InlineData(50, Position.Fighting, 9, 59, Position.Fighting, false)]
    [InlineData(-1, Position.Stunned, -5, -1, Position.Stunned, false)]
    public void RestoringHitPoints_APlayersPositionFollows_OnlyUpFromStunnedOrWorse(
        int before, Position was, int amount, int after, Position position, bool regained)
    {
        var player = new PlayerState(1, "Thor", Yard) { HitPoints = (short)before, Position = was };

        var restored = player.RestoreHitPoints(amount, 100);

        Assert.Equal(new RestoredHitPoints(after - before, regained), restored);
        Assert.Equal((after, position), (player.HitPoints, player.Position));
    }

    /// <summary>Scenario 6: a mob is alive or dead, never dying.</summary>
    [Theory]
    [InlineData(Position.Sitting)]
    [InlineData(Position.Stunned)]
    public async Task AMobThatIsCured_KeepsItsPosition(Position position)
    {
        var game = Game(cure: 9);
        var runa = Player(game, 2, "Runa");
        var troll = Troll(opponent: null);
        troll.HitPoints = 10;
        troll.Position = position;

        await game.Type(runa, "cast 'cure light' troll");

        Assert.Equal((19, position), (troll.HitPoints, troll.Position));
        AssertNotTold(runa);
    }

    private static PlayerState Down(TestConnection connection, int hitPoints, Position position)
    {
        var player = connection.Context.Player;
        player.HitPoints = (short)hitPoints;
        player.Position = position;
        return player;
    }

    private static void AssertNotTold(params TestConnection[] connections) =>
        Assert.All(connections, connection =>
            Assert.DoesNotContain(connection.Lines(), line => line.Contains("consciousness")));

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

    /// <summary>A cleric in the yard who knows cure light.</summary>
    private TestConnection Player(TestGame game, int id, string name)
    {
        var player = new PlayerState(id, name, Yard, level: 10, "cleric", "human", sex: Sex.Male)
        {
            MaxHitPoints = 100, HitPoints = 100, Mana = 100, MaxMana = 100
        };
        player.SetSpell(new SpellId(16), 100);
        var connection = game.Connect(player);
        _disposables.Insert(0, connection);
        return connection;
    }

    /// <summary>A troll in the yard with a weak hit, already fighting someone if given.</summary>
    private MobInstance Troll(ICombatant? opponent)
    {
        var troll = new MobInstance(100, new MobDefinition(
            100, "troll", "a troll", "A troll is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, [new MobAttack.Blow(100, DamageType.Hit, new Dice(1, 4, 1))], null))
        {
            Fighting = opponent,
            Position = opponent is null ? Position.Standing : Position.Fighting
        };
        _world.Population.Enter(troll, Yard);
        return troll;
    }
}
