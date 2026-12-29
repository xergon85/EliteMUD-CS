using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Tests.Commands;

/// <summary>Who or what a typed name means, for any command (docs/intents/05-finding-a-target.md).</summary>
public sealed class TargetFinderTests
{
    private const int Yard = 1;
    private const int Vault = 2;

    private readonly WorldState _world;
    private readonly TargetFinder _targets;
    private readonly PlayerState _actor;
    private int _ids;

    public TargetFinderTests()
    {
        var rooms = new[]
        {
            // Not in legacy's order, which is the order of the directions
            new RoomDefinition(Yard, "Yard", "Gravel.", new[]
            {
                Exit(Direction.West, "gate iron"),
                Exit(Direction.North, "door gate"),
                Exit(Direction.East, "trap_door"),
                Exit(Direction.Down)
            }),
            new RoomDefinition(Vault, "Vault", "Gold.", new List<ExitDefinition>())
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
        _targets = new TargetFinder(_world, new Visible(_world, Sight.Standard));
        _actor = Player("Actor");
    }

    // ===== Characters =====

    [Theory]
    [InlineData("guard")]
    [InlineData("CITY")]
    [InlineData("the guard")]
    [InlineData("guard north")]
    [InlineData("1.guard")]
    public void Characters_AreFoundByAWholeWordOfTheirName(string argument)
    {
        var guard = Mob("guard city");

        Assert.Equal(new Target.Character(guard), _targets.Find(_actor, argument, Scope.Characters));
    }

    [Theory]
    [InlineData("Rival")]
    [InlineData("ri")]
    public void Characters_IncludePlayers_WhoAlsoGoByTheStartOfTheirName(string argument)
    {
        var rival = Player("Rival");

        Assert.Equal(new Target.Character(rival), _targets.Find(_actor, argument, Scope.Characters));
    }

    [Fact]
    public void Characters_IncludeTheActor()
    {
        Assert.Equal(new Target.Character(_actor), _targets.Find(_actor, "actor", Scope.Characters));
    }

    [Fact]
    public void Characters_AreCountedWithTheirNumber_PlayersFirst()
    {
        // As in legacy, the last mob to arrive is the first in the room
        var second = Mob("guard");
        var first = Mob("guard");
        var player = Player("Guard");

        Assert.Equal(new Target.Character(player), _targets.Find(_actor, "guard", Scope.Characters));
        Assert.Equal(new Target.Character(first), _targets.Find(_actor, "2.guard", Scope.Characters));
        Assert.Equal(new Target.Character(second), _targets.Find(_actor, "3.guard", Scope.Characters));
    }

    /// <summary>The start of a name is only enough for a player, takes two letters, and can't be counted.</summary>
    [Theory]
    [InlineData("gua")]
    [InlineData("r")]
    [InlineData("2.ri")]
    [InlineData("2.guard")]
    [InlineData("0.guard")]
    [InlineData("all.guard")]
    [InlineData("2147483648.guard")]
    [InlineData("elsewhere")]
    [InlineData("the")]
    [InlineData("")]
    public void Characters_WithoutAMatch_AreNotFound(string argument)
    {
        Mob("guard");
        Player("Rival");
        Mob("elsewhere", Vault);

        Assert.Equal(
            new Target.NotFound("No-one by that name here."), _targets.Find(_actor, argument, Scope.Characters));
    }

    // ===== Exits =====

    [Theory]
    [InlineData("door", Direction.North)]
    [InlineData("gate", Direction.North)]
    [InlineData("iron", Direction.West)]
    [InlineData("trap", Direction.East)]
    [InlineData("gate west", Direction.West)]
    [InlineData("the GATE to the w", Direction.West)]
    [InlineData("anything down", Direction.Down)]
    public void Exits_AreFoundByName_InTheDirectionGivenOrTheFirst(string argument, Direction direction)
    {
        var exit = _world.World.GetRoom(Yard).Exits.Single(exit => exit.Direction == direction);

        Assert.Equal(new Target.Exit(exit), _targets.Find(_actor, argument, Scope.Exits));
    }

    [Theory]
    [InlineData("Window", "I see no window here.")]
    [InlineData("iro", "I see no iro here.")]
    [InlineData("north", "I see no north here.")]
    [InlineData("", "I see no  here.")]
    [InlineData("iron north", "I see no iron there.")]
    [InlineData("door east", "I see no door there.")]
    [InlineData("door up", "I really don't see how you can close anything there.")]
    [InlineData("wooden door", "That's not a direction.")]
    public void Exits_WithoutAMatch_AreNotFound_WithLegacysReason(string argument, string why)
    {
        Assert.Equal(new Target.NotFound(why), _targets.Find(_actor, argument, Scope.Exits));
    }

    // ===== More than one kind =====

    [Fact]
    public void Kinds_AreTriedInTheOrderGiven()
    {
        var keeper = Mob("keeper door");

        Assert.Equal(
            new Target.Character(keeper), _targets.Find(_actor, "door", Scope.Characters, Scope.Exits));
        Assert.IsType<Target.Exit>(_targets.Find(_actor, "door", Scope.Exits, Scope.Characters));
        Assert.IsType<Target.Exit>(_targets.Find(_actor, "gate", Scope.Characters, Scope.Exits));
    }

    [Fact]
    public void Kinds_ThatAreNotAskedFor_AreNotFound()
    {
        Mob("guard");

        Assert.IsType<Target.NotFound>(_targets.Find(_actor, "door", Scope.Characters));
        Assert.IsType<Target.NotFound>(_targets.Find(_actor, "guard", Scope.Exits));
    }

    [Fact]
    public void NotFound_InAnyKind_GivesTheReasonOfTheLast()
    {
        Assert.Equal(
            new Target.NotFound("I see no nobody here."),
            _targets.Find(_actor, "nobody", Scope.Characters, Scope.Exits));
        Assert.Equal(
            new Target.NotFound("No-one by that name here."),
            _targets.Find(_actor, "nobody", Scope.Exits, Scope.Characters));
    }

    private PlayerState Player(string name)
    {
        var player = new PlayerState(++_ids, name, Yard, level: 10, "warrior", "human", sex: Sex.Male);
        _world.Population.Enter(player, Yard);
        return player;
    }

    private MobInstance Mob(string keywords, int room = Yard)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, keywords, "someone", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 100, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, room);
        return mob;
    }

    private static ExitDefinition Exit(Direction direction, string? keywords = null) =>
        new(direction, Vault, Keywords: keywords?.Split(' '));
}
