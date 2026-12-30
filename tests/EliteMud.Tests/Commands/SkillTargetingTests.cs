using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Look;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Server.Adapters.Commands.Skills;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using EliteMud.Scripting;

namespace EliteMud.Tests.Commands;

/// <summary>
/// A skill finds a player to use it on among those in the game and in the room (#79).
/// </summary>
public sealed class SkillTargetingTests : IDisposable
{
    private const int Arena = 1;
    private const int Alley = 2;

    private readonly WorldState _world;
    private readonly ConnectionRegistry _connections = new();
    private readonly RecordingExecutor _rescue = new();
    private readonly TestConnection _actor;
    private readonly TestConnection _rival;
    private readonly TestConnection _elsewhere;

    public SkillTargetingTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Arena] = new(Arena, "Arena", "Sand.", new List<ExitDefinition>()),
                [Alley] = new(Alley, "Alley", "A narrow alley.", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Arena] = new(), [Alley] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Arena] = new(), [Alley] = new() },
            new List<ZoneDefinition>());

        _actor = Connect(1, "Actor", Arena);
        _rival = Connect(2, "Rival", Arena);
        _elsewhere = Connect(3, "Elsewhere", Alley);
    }

    public void Dispose()
    {
        _actor.Dispose();
        _rival.Dispose();
        _elsewhere.Dispose();
    }

    [Fact]
    public async Task ANamedPlayerInTheRoom_IsTheVictim()
    {
        await Use(_rescue, "riv");

        Assert.Same(_rival.Context.Player, _rescue.Victim);
    }

    [Theory]
    [InlineData("Actor")]
    [InlineData("Elsewhere")]
    public async Task YourselfOrAPlayerInAnotherRoom_IsNotFound(string name)
    {
        await Use(_rescue, name);

        Assert.False(_rescue.Ran);
        Assert.Equal(new[] { $"You don't see '{name}' here." }, _actor.Lines());
    }

    private Task Use(RecordingExecutor executor, string? argument)
    {
        var sender = new SkillMessageSender(
            TestActMessenger.For(_world, _connections),
            _connections,
            new LookCommandHandler(
                _world, new Things(_world), new MockScriptEngine(), RulesContent.Empty, new SessionCharacterOutput(_connections),
                TestActMessenger.For(_world, _connections)));
        var metadata = new SkillMetadataRegistry(ContentLoader.LoadSkills(Path.Combine(RealWorld.RepositoryRoot, "content")));
        var handler = new SkillCommandHandler(
            executor, new Visible(_world, Sight.Standard), sender, new SkillRegistry(metadata, new FormulaEvaluator()));
        return handler.HandleAsync(new CommandRequest("skill", argument, null), _actor.Context, CancellationToken.None)
            .AsTask();
    }

    private TestConnection Connect(int id, string name, int room)
    {
        var connection = new TestConnection(id, new PlayerState(id, name, room, level: 5, "warrior", "human", sex: Sex.Male));
        _connections.Add(connection.Context);
        _world.Population.Enter(connection.Context.Player, room);
        return connection;
    }

    private sealed class RecordingExecutor : ISkillExecutor
    {
        public SkillId SkillId => new SkillId(325);

        public TargetingMode Targeting => TargetingMode.RequiredInRoom;

        public bool Ran { get; private set; }

        public ICombatant? Victim { get; private set; }

        public SkillResult Execute(SkillContext context)
        {
            Ran = true;
            Victim = context.Victim;
            return SkillResult.Succeeded();
        }
    }
}
