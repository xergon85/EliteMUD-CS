using EliteMud.Application.Ai;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Server;
using Microsoft.Extensions.DependencyInjection;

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

    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");

    private readonly ServiceProvider _services;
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

        _services = BuildServices(_world);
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
        _services.Dispose();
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

    private ValueTask<CommandOutcome> Type(string line) =>
        _services.GetRequiredService<CommandRouter>()
            .HandleAsync(new CommandParser().Parse(line), _fleer.Context, CancellationToken.None);

    private TestConnection Connect(int id, string name)
    {
        var connection = new TestConnection(
            id, new PlayerState(id, name, Arena, level: 10, "warrior", "human", sex: 1) { Experience = 5000 });
        _services.GetRequiredService<ConnectionRegistry>().Add(connection.Context);
        _world.Population.Enter(connection.Context.Player, Arena);
        return connection;
    }

    // What ServerBootstrap registers, without the database and the network
    private static ServiceProvider BuildServices(WorldState world)
    {
        var skills = new SkillMetadataRegistry(ContentLoader.LoadSkills(Content));
        var spells = new SpellMetadataRegistry(ContentLoader.LoadSpells(Content));
        var formulas = new FormulaEvaluator();
        return new ServiceCollection()
            .AddSingleton(new AdminPolicy(Array.Empty<string>()))
            .AddSingleton<IWorldState>(world)
            .AddSingleton<IScriptEngine>(new MockScriptEngine())
            .AddSingleton(skills)
            .AddSingleton(spells)
            .AddSingleton(formulas)
            .AddSingleton(new Application.Skills.SkillRegistry(skills, formulas))
            .AddSingleton(new SpellRegistry(spells, formulas))
            .AddSingleton(RulesContentLoader.Load(Content).Rules)
            .AddSingleton<ExperienceService>()
            .AddSingleton<PlayerProgression>()
            .AddSingleton<CombatExperience>()
            .AddSingleton<CombatDamage>()
            .AddSingleton<ICombatListener, MobMemory>()
            .AddSingleton<MeleeRoll>()
            .AddSingleton<EffectiveStats>()
            .AddSingleton<ActMessageService>()
            .AddSingleton<ActMessenger>()
            .AddSingleton<PathfindingService>()
            .AddSingleton<MobAiService>()
            .AddSingleton<GameStateGate>()
            .AddSingleton<CharacterSaveQueue>()
            .AddCommandHandlers()
            .BuildServiceProvider();
    }
}
