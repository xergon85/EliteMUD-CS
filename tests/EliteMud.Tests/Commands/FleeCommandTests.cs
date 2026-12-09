using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What a player and the room see when someone types "flee" (legacy do_flee). Lines go through the real parser and
/// router with the server's own command registration, so these tests don't depend on how the command is built.
/// </summary>
public sealed class FleeCommandTests : IDisposable
{
    private const int Arena = 1;
    private const int Outside = 2;
    private const int Cell = 3;

    private readonly TestGame _game;
    private readonly WorldState _world;
    private readonly TestConnection _fleer;
    private readonly TestConnection _onlooker;
    private readonly MobInstance _rat;

    public FleeCommandTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                // Exits every way, so a flee always gets out
                [Arena] = new(Arena, "Arena", "Sand.",
                    Enum.GetValues<Direction>().Select(d => new ExitDefinition(d, Outside)).ToList()),
                [Outside] = new(Outside, "Outside", "Fresh air.", new List<ExitDefinition>()),
                [Cell] = new(Cell, "Cell", "No way out.", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Arena] = new(), [Outside] = new(), [Cell] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Arena] = new(), [Outside] = new(), [Cell] = new() },
            new List<ZoneDefinition>());

        _game = new TestGame(_world);
        _fleer = Connect(1, "Fleer");
        _onlooker = Connect(2, "Onlooker");

        _rat = new MobInstance(1, new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), new List<string>(), 10, 10, 0, new List<MobAttack>(), null));
        _world.Population.Enter(_rat, Arena);
    }

    public void Dispose()
    {
        _fleer.Dispose();
        _onlooker.Dispose();
        _game.Dispose();
    }

    private PlayerState Fleer => _fleer.Context.Player;

    [Theory]
    [InlineData("flee")]
    [InlineData("f")]
    [InlineData("FLEE now")]
    public async Task Flee_FromAFight_LosesExperience_AndShowsTheNewRoom(string line)
    {
        _rat.HitPoints = (short)(_rat.MaxHitPoints - 30);
        Fight();

        var outcome = await Type(line);

        Assert.Equal(CommandOutcome.Continue, outcome);
        Assert.Equal(
            new[]
            {
                "You lose 150 experience points.", // 30 damage done × level 5
                "You flee head over heels.",
                "Outside",
                "Fresh air.",
                "[Exits: None!]"
            },
            _fleer.Lines());
        Assert.Equal(new[] { "Fleer panics, and attempts to flee." }, _onlooker.Lines());
        Assert.Equal(Outside, Fleer.RoomId);
        Assert.Equal(4850, Fleer.Experience);
        Assert.Null(Fleer.Fighting);
        Assert.Null(_rat.Fighting);
    }

    [Fact]
    public async Task Flee_WithNoWayOut_Panics_AndTheFightGoesOn()
    {
        _world.Population.Move(Fleer, Cell);
        _world.Population.Move(_onlooker.Context.Player, Cell);
        _world.Population.Move(_rat, Cell);
        Fight();

        await Type("flee");

        Assert.Equal(new[] { "PANIC!  You couldn't escape!" }, _fleer.Lines());
        Assert.Equal(new[] { "Fleer panics, and attempts to flee." }, _onlooker.Lines());
        Assert.Equal(Cell, Fleer.RoomId);
        Assert.Same(_rat, Fleer.Fighting);
    }

    [Fact]
    public async Task Flee_InBadShape_IsRefused_AndTheRoomSeesNothing()
    {
        Fleer.Position = Position.Sitting;

        await Type("flee");

        Assert.Equal(new[] { "You are in pretty bad shape, unable to flee!" }, _fleer.Lines());
        Assert.Empty(_onlooker.Lines());
        Assert.Equal(Arena, Fleer.RoomId);
    }

    /// <summary>A command on the old handlers runs next to the new ones.</summary>
    [Fact]
    public async Task Look_StillShowsTheRoom()
    {
        _world.Population.Move(Fleer, Outside);

        await Type("look");

        Assert.Equal(new[] { "Outside", "Fresh air.", "[Exits: None!]" }, _fleer.Lines());
    }

    private void Fight()
    {
        Fleer.Fighting = _rat;
        Fleer.Position = Position.Fighting;
        _rat.Fighting = Fleer;
        _rat.Position = Position.Fighting;
    }

    private ValueTask<CommandOutcome> Type(string line) => _game.Type(_fleer, line);

    private TestConnection Connect(int id, string name) =>
        _game.Connect(
            new PlayerState(id, name, Arena, level: 10, "warrior", "human", sex: 1) { Experience = 5000 });
}
