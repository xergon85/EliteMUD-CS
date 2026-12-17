using System.Text.Json.Nodes;
using EliteMud.Application.World;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Spells;

/// <summary>
/// A yard with players and a guard, and copies of the content's spell files to change, for the timed buff tests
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

    /// <summary>A copy of bless at another id and name, with this one effect, in its own file.</summary>
    public static JsonObject CopyOfBless(SpellTree spells, int id, string name, string effect)
    {
        var copy = spells.Copy(3, $"{name.Replace(' ', '-')}.json", id, name);
        copy.Remove("mechanics");
        copy["effects"] = JsonNode.Parse($"[{effect}]");
        return copy;
    }

    /// <summary>A content folder holding the spell files, and the content's skills when asked, as startup reads it.</summary>
    public string Folder(SpellTree spells, bool skills = false)
    {
        var content = Directory.CreateTempSubdirectory("elitemud-buffs-").FullName;
        _folders.Add(content);
        spells.WriteTo(content);
        if (skills)
        {
            File.Copy(
                Path.Combine(RealWorld.RepositoryRoot, "content", "skills", "skills.json"),
                Path.Combine(Directory.CreateDirectory(Path.Combine(content, "skills")).FullName, "skills.json"));
        }

        return content;
    }

    /// <summary>The spells of those files, read by the loader.</summary>
    public Dictionary<int, SpellMetadata> Spells(SpellTree spells) => ContentLoader.LoadSpells(Folder(spells)).ToDictionary();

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

    /// <param name="saves">Its own saves and magic resistance, or the game's default for its level</param>
    public MobInstance Guard(byte level = 1, MobSaves? saves = null)
    {
        var guard = new MobInstance(++_ids, new MobDefinition(
            100, "guard", "a guard", "Someone is here.", "Desc", level, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, new List<MobAttack>(), null, Saves: saves));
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
