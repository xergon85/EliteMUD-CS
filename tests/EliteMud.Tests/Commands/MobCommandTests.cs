using EliteMud.Application.Commands;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>A mob can carry out the same commands as a player (docs/intents/03-commands-for-any-character.md).</summary>
public sealed class MobCommandTests : IDisposable
{
    private const int Arena = 1;
    private const int Outside = 2;
    private const int Cell = 3;

    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _fighter;
    private readonly TestConnection _onlooker;
    private readonly MobInstance _rat;

    public MobCommandTests()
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
        _fighter = Connect(1, "Fighter");
        _onlooker = Connect(2, "Onlooker");
        _rat = Mob(1, "rat", level: 5);
        _world.Population.Enter(_rat, Arena);
    }

    public void Dispose()
    {
        _fighter.Dispose();
        _onlooker.Dispose();
        _game.Dispose();
    }

    private PlayerState Fighter => _fighter.Context.Player;

    /// <summary>Legacy do_flee takes experience from players only (act.offensive.c:450).</summary>
    [Fact]
    public void Flee_TakesTheMobToAnotherRoom_AndEndsTheFight_WithoutAnExperienceLoss()
    {
        Fight();
        Fighter.HitPoints = (short)(Fighter.MaxHitPoints - 5);
        _rat.Experience = 5000;

        var told = _game.Run<FleeCommand>(_rat);

        Assert.Equal("You flee head over heels.\n", told);
        Assert.Equal(Outside, _rat.RoomId);
        Assert.Contains(_rat, _world.Population.MobsIn(Outside));
        Assert.DoesNotContain(_rat, _world.Population.MobsIn(Arena));
        Assert.Null(_rat.Fighting);
        Assert.Null(Fighter.Fighting);
        Assert.Equal(5000, _rat.Experience);
        Assert.Equal(new[] { "A rat panics, and attempts to flee." }, _fighter.Lines());
        Assert.Equal(new[] { "A rat panics, and attempts to flee." }, _onlooker.Lines());
    }

    [Fact]
    public void Flee_WithNoWayOut_LeavesTheMobFighting()
    {
        _world.Population.Move(Fighter, Cell);
        _world.Population.Move(_rat, Cell);
        Fight();

        var told = _game.Run<FleeCommand>(_rat);

        Assert.Equal("PANIC!  You couldn't escape!\n", told);
        Assert.Equal(Cell, _rat.RoomId);
        Assert.Same(Fighter, _rat.Fighting);
    }

    [Fact]
    public void Inventory_AndEquipment_ListWhatTheMobHas()
    {
        Assert.Equal("You are not carrying anything.\n", _game.Run<InventoryCommand>(_rat));
        Assert.Equal("You are not wearing or wielding anything.\n", _game.Run<EquipmentCommand>(_rat));

        _rat.AddToInventory(Item(1, "a crumb"));
        Assert.True(_rat.Equip(Item(2, "a tin hat"), EquipmentSlot.Head));

        Assert.Contains("a crumb", _game.Run<InventoryCommand>(_rat), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("You are using:\n  <Head           > a tin hat\n", _game.Run<EquipmentCommand>(_rat));
    }

    [Fact]
    public void Affects_ShowsTheSpellsOnTheMob()
    {
        _rat.AddAffect(new Affect
        {
            Type = AffectType.Armor,
            Location = AffectLocation.ArmorClass,
            Modifier = -20,
            DurationHours = 24
        });

        Assert.Contains("#CSpell:#N Armor", _game.Run<AffectsCommand>(_rat));
    }

    [Fact]
    public void Consider_ComparesAgainstTheMobItself()
    {
        _world.Population.Enter(Mob(2, "dragon", level: 25), Arena);

        // Same armor and health, 20 levels apart
        Assert.Equal(
            "Your victim is about evenly armored with you.\n"
            + "Your victim is about the same health as you.\n"
            + "Why not pretend you are dead instead?\n",
            _game.Run<ConsiderCommand>(_rat, "dragon"));
    }

    [Fact]
    public void Who_ListsThePlayers()
    {
        Assert.EndsWith("2 visible characters displayed.", _game.Run<WhoCommand>(_rat));
    }

    /// <summary>They describe a player only, so a mob is refused as legacy does (act.informative.c:1066).</summary>
    [Fact]
    public void Score_AndStat_RefuseAMob()
    {
        Assert.Equal("You are a mob without intelligence :(\n", _game.Run<ScoreCommand>(_rat));
        Assert.Equal("You are a mob without intelligence :(\n", _game.Run<StatCommand>(_rat));
    }

    private void Fight()
    {
        Fighter.Fighting = _rat;
        Fighter.Position = Position.Fighting;
        _rat.Fighting = Fighter;
        _rat.Position = Position.Fighting;
    }

    private TestConnection Connect(int id, string name) =>
        _game.Connect(new PlayerState(id, name, Arena, level: 10, "warrior", "human", sex: 1));

    private static MobInstance Mob(int id, string name, int level) => new(id, new MobDefinition(
        100 + id, name, $"a {name}", $"A {name} is here.", "Desc", level, "Animal", "None",
        new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
        new List<string>(), new List<string>(), 10, 10, 0, new List<MobAttack>(), null));

    private static ObjectInstance Item(int id, string shortDescription) =>
        new(id, new ObjectDefinition(
            id, "thing", shortDescription, "A thing is here.", "Desc", "Armor",
            new List<string> { "Take", "Head" }, new List<string>(), null, new List<int>(), 1, 10,
            new List<ObjectAffect>()));
}
