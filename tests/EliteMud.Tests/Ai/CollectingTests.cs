using EliteMud.Application.Ai;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Ai;

/// <summary>
/// What a mob that collects things can take, and what Runa reads of it (docs/intents/77-how-much-you-can-carry.md). The goblin
/// is level 5 with strength and dexterity 10, so it carries 12 things and 115 pounds. It tries every tick.
/// </summary>
public sealed class CollectingTests : IDisposable
{
    private const int Room = 1;

    private readonly List<ObjectInstance> _floor = [];
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _runa;
    private readonly MobInstance _goblin;
    private int _ids;

    public CollectingTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Room] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Room] = _floor },
            new List<ZoneDefinition>());
        _game = new TestGame(_world, new FixedRandom(0));
        _runa = _game.Connect(new PlayerState(1, "Runa", Room, level: 10, "warrior", "human", sex: Sex.Female));
        _goblin = new MobInstance(1, new MobDefinition(
            100, "goblin", "a goblin", "A goblin is here.", "Desc", 5, "Human", "Warrior",
            new List<string> { "SCAVENGER" }, new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 50, 0, new List<MobAttack>(), null));
        _world.Population.Enter(_goblin, Room);
    }

    public void Dispose()
    {
        _runa.Dispose();
        _game.Dispose();
    }

    [Fact]
    public async Task ItLeavesWhatItCantCarryOrTake_AndTakesTheMostValuableOfTheRest()
    {
        var anvil = OnFloor(Item("an anvil", cost: 1000, weight: 116));
        var statue = OnFloor(Item("a statue", cost: 900, wearSlots: []));
        var bread = OnFloor(Item("a bread", cost: 10));
        var dagger = OnFloor(Item("a dagger", cost: 100));

        await Tick();
        Assert.Equal([dagger], _goblin.Inventory);
        Assert.Equal(["A goblin gets a dagger."], _runa.Lines());

        await Tick();
        await Tick();
        Assert.Equal([bread, dagger], _goblin.Inventory);
        Assert.Equal([anvil, statue], _floor);
        Assert.Equal(["A goblin gets a bread."], _runa.Lines());
    }

    [Theory]
    [InlineData(11, true)]
    [InlineData(12, false)]
    public async Task WithFullHands_ItTakesNothing(int carried, bool takes)
    {
        for (var pebbles = 0; pebbles < carried; pebbles++)
        {
            _goblin.AddToInventory(Item("a pebble", cost: 1));
        }

        OnFloor(Item("a dagger", cost: 100));

        await Tick();

        Assert.Equal(takes ? 0 : 1, _floor.Count);
        string[] read = takes ? ["A goblin gets a dagger."] : [];
        Assert.Equal(read, _runa.Lines());
    }

    /// <summary>It is told, and not only seen.</summary>
    [Fact]
    public async Task BlindRuna_ReadsThatSomeoneGetsSomething()
    {
        _runa.Context.Player.AddAffect(new Affect
        {
            Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
        });
        OnFloor(Item("a dagger", cost: 100));

        await Tick();

        Assert.Equal(["Someone gets something."], _runa.Lines());
    }

    private Task Tick() =>
        _game.Service<MobAiService>().ProcessMobTickAsync(_goblin, Room, _world, (_, _) => Task.CompletedTask);

    private ObjectInstance OnFloor(ObjectInstance thing)
    {
        _floor.Add(thing);
        return thing;
    }

    private ObjectInstance Item(string shortDescription, int cost, int weight = 1, string[]? wearSlots = null) =>
        new(++_ids, new ObjectDefinition(
            _ids, "thing", shortDescription, "Something lies here.", "Desc", "Other", wearSlots ?? ["Take"], [], null, [],
            weight, cost, []));
}
