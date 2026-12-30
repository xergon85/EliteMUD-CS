using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;

namespace EliteMud.Tests.Server;

/// <summary>
/// A name from the content is filled into an act message after its "{a^b}" choices are picked, as legacy act() fills in
/// $p and $t, so a "^" or a brace in a name shows as it is.
/// </summary>
public sealed class ContentInActMessagesTests : IDisposable
{
    private const int Yard = 1;
    private const int MagicMissile = 32;

    private readonly List<IDisposable> _disposables = new();
    private readonly List<ObjectInstance> _yardObjects = new();
    private readonly WorldState _world;

    public ContentInActMessagesTests()
    {
        var yard = new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>());
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition> { [Yard] = yard }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Yard] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Yard] = _yardObjects },
            new List<ZoneDefinition>());
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    [Fact]
    public async Task ASpellNameWithACaret_IsShownWhole()
    {
        var spells = ContentLoader.LoadSpells(Path.Combine(RealWorld.RepositoryRoot, "content"))
            .ToDictionary(pair => pair.Key, pair => pair.Key == MagicMissile
                ? pair.Value with { Name = "magic^missile" }
                : pair.Value);
        var game = Game(spells);
        var caster = Player(game, "Caster");
        caster.Context.Player.SetSpell(new SpellId(32), 100);
        var mage = Player(game, "Mage");
        _world.Population.Enter(new MobInstance(10, new MobDefinition(
            100, "guard", "a guard", "Someone is here.", "Desc", 0, "Human", "Warrior",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, new List<MobAttack>(), null)), Yard);

        await game.Type(caster, "cast 32 guard");

        Assert.Equal(new[] { "Your magic^missile hits a guard! [24]" }, caster.Lines());
        Assert.Equal(
            new[] { "Caster mumbles the formula, 'magic^missile'", "Caster casts magic^missile at a guard! [24]" },
            mage.Lines());
    }

    [Fact]
    public async Task AContainerWithACaretInItsName_IsShownWhole()
    {
        var box = Object(1, "box", "a box^of tricks", "container", new ObjectDetails
        {
            Container = new ObjectContainer(100, Array.Empty<string>(), 0, 0, 0, 0)
        });
        box.AddItem(Object(2, "coin", "a coin", "treasure", null));
        _yardObjects.Add(box);
        var game = Game();
        var taker = Player(game, "Taker");
        var onlooker = Player(game, "Onlooker");

        await game.Type(taker, "get coin box");

        Assert.Equal(new[] { "You get a coin from a box^of tricks." }, taker.Lines());
        Assert.Equal(new[] { "Taker gets a coin from a box^of tricks." }, onlooker.Lines());
    }

    /// <summary>Codes in a thing's name aren't filled in, whichever comes first, and its colors are colors.</summary>
    [Fact]
    public async Task ThingsWithCodesInTheirNames_AreShownAsTheyAre()
    {
        var box = Object(1, "box", "a $n {a^b} #rred#N box", "container", new ObjectDetails
        {
            Container = new ObjectContainer(100, Array.Empty<string>(), 0, 0, 0, 0)
        });
        box.AddItem(Object(2, "coin", "a $P $t $a coin", "treasure", null));
        _yardObjects.Add(box);
        var game = Game();
        var taker = Player(game, "Taker");
        var onlooker = Player(game, "Onlooker");

        await game.Type(taker, "get coin box");
        await game.Type(taker, "get coin box");

        Assert.Equal(
            ["You get a $P $t $a coin from a $n {a^b} red box.", "There doesn't seem to be a coin in a $n {a^b} red box."],
            taker.Lines());
        Assert.Equal(["Taker gets a $P $t $a coin from a $n {a^b} red box."], onlooker.Lines());
    }

    /// <summary>Text filled in is copied as it is: a "$T" typed in it is not filled in again.</summary>
    [Fact]
    public void TextFilledIn_IsNotReadForCodes()
    {
        var game = Game();
        var player = Player(game, "Tracker");

        game.Act.ToChar(player.Context.Player, "You can't find a trail to '$t'.", textArg: "foo$T");

        Assert.Equal(new[] { "You can't find a trail to 'foo$T'." }, player.Lines());
    }

    private TestGame Game(IReadOnlyDictionary<int, SpellMetadata>? spells = null)
    {
        var game = new TestGame(_world, new FixedRandom(1), spells: spells);
        _disposables.Add(game);
        return game;
    }

    private TestConnection Player(TestGame game, string name)
    {
        var connection = game.Connect(
            new PlayerState(_disposables.Count + 1, name, Yard, level: 10, "magic-user", "human", sex: Sex.Male)
            {
                MaxHitPoints = 100, HitPoints = 100, Mana = 100, MaxMana = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private static ObjectInstance Object(
        int id, string name, string shortDescription, string type, ObjectDetails? details) =>
        new(id, new ObjectDefinition(
            id, name, shortDescription, $"{shortDescription} is here.", "Desc", type,
            Array.Empty<string>(), Array.Empty<string>(), details, new[] { 100, 0, 0, 0 }, 1, 10,
            Array.Empty<IStatModifier>()));
}
