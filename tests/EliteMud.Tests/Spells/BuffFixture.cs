using System.Text.Json.Nodes;
using EliteMud.Application.World;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Spells;

/// <summary>
/// A yard with players and a guard, and copies of the content's spell file to change, for the timed buff tests
/// (docs/intents/25-armor-and-bless.md). Disposes its games, connections and folders.
/// </summary>
internal sealed class BuffFixture : IDisposable
{
    public const int Yard = 1;

    /// <summary>A ring of +3 hitroll.</summary>
    public const int Ring = 3050;

    private readonly List<IDisposable> _disposables = new();
    private readonly List<string> _folders = new();
    private int _ids;

    public BuffFixture()
    {
        var rooms = new[] { new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()) };
        World = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>
            {
                [Ring] = new(Ring, "ring", "a ring", "A ring lies here.", "", "Worn", ["Take", "Finger"], [], null,
                    [], 1, 1, [new Application.Stats.StatModifier<Application.Stats.Hitroll>(3)])
            },
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    public WorldState World { get; }

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _folders.ForEach(folder => Directory.Delete(folder, recursive: true));
    }

    /// <summary>The content's spell file, to change.</summary>
    public static JsonObject SpellsFile() => JsonNode.Parse(File.ReadAllText(
        Path.Combine(RealWorld.RepositoryRoot, "content", "spells", "spells.json")))!.AsObject();

    /// <summary>The spell with that id in the file.</summary>
    public static JsonObject Spell(JsonObject file, int id) =>
        file["spells"]!.AsArray().Single(spell => (int)spell!["id"]! == id)!.AsObject();

    /// <summary>A copy of bless at another id and name, with this one effect.</summary>
    public static JsonObject CopyOfBless(JsonObject file, int id, string name, string effect)
    {
        var copy = Spell(file, 3).DeepClone().AsObject();
        copy["id"] = id;
        copy["name"] = name;
        copy.Remove("mechanics");
        copy["effects"] = JsonNode.Parse($"[{effect}]");
        file["spells"]!.AsArray().Add(copy);
        return copy;
    }

    /// <summary>A content folder holding the spell file, and the content's skills when asked, as startup reads it.</summary>
    public string Folder(JsonObject spells, bool skills = false)
    {
        var content = Directory.CreateTempSubdirectory("elitemud-buffs-").FullName;
        _folders.Add(content);
        Directory.CreateDirectory(Path.Combine(content, "spells"));
        File.WriteAllText(Path.Combine(content, "spells", "spells.json"), spells.ToJsonString());
        if (skills)
        {
            File.Copy(
                Path.Combine(RealWorld.RepositoryRoot, "content", "skills", "skills.json"),
                Path.Combine(Directory.CreateDirectory(Path.Combine(content, "skills")).FullName, "skills.json"));
        }

        return content;
    }

    /// <summary>The spells of that file, read by the loader.</summary>
    public Dictionary<int, SpellMetadata> Spells(JsonObject file) => ContentLoader.LoadSpells(Folder(file)).ToDictionary();

    public TestGame Game(
        Dictionary<int, SpellMetadata>? spells = null, Random? random = null, bool admin = false,
        Application.Affects.RenewalPolicies? renewals = null)
    {
        var game = new TestGame(World, random ?? new Ai.FixedRandom(50), spells: spells, admin: admin,
            renewals: renewals);
        _disposables.Insert(0, game);
        return game;
    }

    /// <summary>A cleric in the yard, who knows the spells given at 100%.</summary>
    public TestConnection Player(TestGame game, string name, byte level = 10, params int[] spells)
    {
        var player = new PlayerState(++_ids, name, Yard, level, "cleric", "human", sex: 1)
        {
            MaxHitPoints = 100, HitPoints = 100, Mana = 100, MaxMana = 100
        };
        foreach (var spell in spells)
        {
            player.SetSpell(new SpellId(spell), 100);
        }

        return Join(game, player);
    }

    public TestConnection Join(TestGame game, PlayerState player)
    {
        var connection = game.Connect(player);
        _disposables.Insert(0, connection);
        return connection;
    }

    public MobInstance Guard()
    {
        var guard = new MobInstance(++_ids, new MobDefinition(
            100, "guard", "a guard", "Someone is here.", "Desc", 1, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, new List<MobAttack>(), null));
        World.Population.Enter(guard, Yard);
        return guard;
    }

    /// <summary>A saved character, as the database holds it, in the yard.</summary>
    public static Character Character(string? affects, int level = 10) => new()
    {
        CharacterId = 7, AccountId = 1, Name = "Hero", Race = "Human", CharacterClass = "Cleric", Sex = "Male",
        Level = level, RoomId = Yard, HitPoints = 100, MaxHitPoints = 100, Mana = 100, MaxMana = 100, Movement = 100,
        MaxMovement = 100, CreatedAt = DateTime.UtcNow, Affects = affects
    };

    /// <summary>What a cleric in the yard hears of someone else's cast, with dice of 50.</summary>
    public static string Heard(string caster, string spell) => $"{caster} recites the formula, '{spell}'";
}
