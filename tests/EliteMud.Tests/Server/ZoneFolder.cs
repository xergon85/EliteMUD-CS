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

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Writes the zone file with these objects, each a JSON object.</summary>
    public ZoneFolder With(params string[] objects)
    {
        Directory.CreateDirectory(Zones);
        System.IO.File.WriteAllText(Path.Combine(_root, File), $$"""
            {
              "Zone": { "Id": 30, "Name": "Test", "RoomRange": { "Min": 3000, "Max": 3099 }, "ResetCommands": [] },
              "Rooms": [ { "Id": {{CharacterStart.StartRoom}}, "Name": "Temple", "Description": "A temple.", "Exits": [] } ],
              "Mobs": [],
              "Objects": [ {{string.Join(",\n", objects)}} ]
            }
            """);
        return this;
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

    /// <summary>Everything --validate reports for this folder.</summary>
    public IReadOnlyList<ContentFinding> Validate(IReadOnlyList<AcceptedFinding>? accepted = null)
    {
        var (world, mobs, objects, zones, findings) = ContentLoader.LoadFromZoneFiles(Zones);
        return ContentValidator.Validate(world!, mobs.ToDictionary(mob => mob.Id), objects.ToDictionary(item => item.Id),
            zones, accepted, findings);
    }
}
