using EliteMud.Application.Progression;
using EliteMud.Application.Stats;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Server;

namespace EliteMud.Tests.Server;

/// <summary>
/// A zones/ folder of its own with one zone file (zone_030_Test.json, holding the Temple and the given objects),
/// loaded and checked the way the server and --validate do.
/// </summary>
internal sealed class ZoneFolder : IDisposable
{
    public const string File = "zones/zone_030_Test.json";

    private readonly string _root = Directory.CreateTempSubdirectory("elitemud-items-").FullName;

    public string Zones => Path.Combine(_root, "zones");

    /// <summary>
    /// The skills' names and mob classes its mobs are read with. The folder has none beside it, so without these its mobs
    /// know nothing.
    /// </summary>
    public MobSkillContent? MobSkills { get; init; }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Writes the zone file with these objects, each a JSON object.</summary>
    public ZoneFolder With(params string[] objects) => With([], [], objects);

    /// <summary>Writes the zone file with these rooms besides the Temple, mobs and objects, each a JSON object.</summary>
    public ZoneFolder With(string[] rooms, string[] mobs, string[] objects)
    {
        Directory.CreateDirectory(Zones);
        string[] allRooms =
        [
            $$"""{ "Id": {{CharacterStart.StartRoom}}, "Name": "Temple", "Description": "A temple.", "Exits": [] }""",
            .. rooms
        ];
        System.IO.File.WriteAllText(Path.Combine(_root, File), $$"""
            {
              "Zone": { "Id": 30, "Name": "Test", "RoomRange": { "Min": 3000, "Max": 3099 }, "ResetCommands": [] },
              "Rooms": [ {{string.Join(",\n", allRooms)}} ],
              "Mobs": [ {{string.Join(",\n", mobs)}} ],
              "Objects": [ {{string.Join(",\n", objects)}} ]
            }
            """);
        return this;
    }

    /// <summary>What the server loads from the folder, rooms and mobs too.</summary>
    public (WorldDefinition? World, IReadOnlyList<MobDefinition> Mobs, IReadOnlyList<ObjectDefinition> Objects,
        IReadOnlyList<ContentFinding> Findings) LoadAll()
    {
        var loaded = ContentLoader.LoadFromZoneFiles(Zones, mobSkills: MobSkills);
        return (loaded.World, loaded.Mobs, loaded.Objects, loaded.Findings);
    }

    public (IReadOnlyList<ObjectDefinition> Objects, IReadOnlyList<ContentFinding> Findings) Load(
        IReadOnlyList<StatInfo>? stats = null)
    {
        var loaded = ContentLoader.LoadFromZoneFiles(Zones, stats: stats);
        return (loaded.Objects, loaded.Findings);
    }

    public ObjectDefinition Load(int id) => Load().Objects.Single(item => item.Id == id);

    /// <summary>The same objects through the other loader: content/objects/objects.json, without zone files.</summary>
    public (IReadOnlyList<ObjectDefinition> Objects, IReadOnlyList<ContentFinding> Findings) LoadStandalone(
        params string[] objects)
    {
        var content = Path.Combine(_root, "standalone");
        Directory.CreateDirectory(Path.Combine(content, "objects"));
        System.IO.File.WriteAllText(Path.Combine(content, "objects", "objects.json"),
            $$"""{ "objects": [ {{string.Join(",\n", objects)}} ] }""");
        return ContentLoader.LoadObjects(content);
    }

    /// <summary>Mobs through the other loader: content/mobs/mobs.json, without zone files.</summary>
    public (IReadOnlyList<MobDefinition> Mobs, IReadOnlyList<ContentFinding> Findings) LoadStandaloneMobs(
        MobByLevel byLevel, params string[] mobs)
    {
        var content = Path.Combine(_root, "standalone");
        Directory.CreateDirectory(Path.Combine(content, "mobs"));
        System.IO.File.WriteAllText(Path.Combine(content, "mobs", "mobs.json"),
            $$"""{ "mobs": [ {{string.Join(",\n", mobs)}} ] }""");
        return ContentLoader.LoadMobs(content, byLevel, MobSkills);
    }

    /// <summary>Everything --validate reports for this folder.</summary>
    public IReadOnlyList<ContentFinding> Validate(IReadOnlyList<AcceptedFinding>? accepted = null)
    {
        var (world, mobs, objects, zones, findings) = ContentLoader.LoadFromZoneFiles(Zones, mobSkills: MobSkills);
        return ContentValidator.Validate(world!, mobs.ToDictionary(mob => mob.Id), objects.ToDictionary(item => item.Id),
            zones, accepted, findings);
    }
}
