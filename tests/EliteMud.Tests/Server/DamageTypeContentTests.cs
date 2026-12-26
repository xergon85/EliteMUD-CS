using System.Text.Json;
using EliteMud.Application.Stats;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Legacy.Import;
using EliteMud.Server;

namespace EliteMud.Tests.Server;

/// <summary>
/// A weapon's damage type as content names it (docs/intents/51-damage-type.md): every type loads by its name, and a
/// mistake is an error at its field that costs the weapon nothing but its type.
/// </summary>
public sealed class DamageTypeContentTests : IDisposable
{
    private const string Field = "object 3061 (a sword), Details.Weapon.DamageType";
    private const string Stone = """{ "Id": 3051, "Name": "stone", "ShortDescription": "a stone", "Type": "Trash" }""";

    private readonly ZoneFolder _zones = new();

    public void Dispose() => _zones.Dispose();

    /// <summary>Goes through the list, so a new type is tested without a new test.</summary>
    [Fact]
    public void EveryType_HasItsOwnName_AndLoadsByIt_InAnyCase()
    {
        Assert.NotEmpty(DamageType.All);
        Assert.Equal(DamageType.All.Count,
            DamageType.All.Select(type => type.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var type in DamageType.All)
        {
            Assert.All(new[] { type.Name, type.Verb, type.VerbPlural }, word => Assert.False(string.IsNullOrWhiteSpace(word)));
            foreach (var name in new[] { type.Name, type.Name.ToUpperInvariant() })
            {
                var sword = Sword($"\"DamageType\": \"{name}\",");
                foreach (var (objects, findings) in new[] { _zones.With(sword).Load(), _zones.LoadStandalone(sword) })
                {
                    Assert.Same(type, Assert.Single(objects).Details!.Weapon!.DamageType);
                    Assert.Empty(findings);
                }
            }
        }
    }

    [Fact]
    public void OnlyAStab_CanBackstab() =>
        Assert.Same(DamageType.Stab, Assert.Single(DamageType.All, type => type.CanBackstab));

    /// <summary>
    /// Each mistake is one error at the file, item and field. The weapon is a hit, with its dice and bonuses as
    /// written, and the rest of its zone loads.
    /// </summary>
    [Theory]
    [InlineData("\"DamageType\": \"slahs\",", "Unknown damage type", "'slahs' is not a damage type (did you mean 'slash'?)")]
    [InlineData("\"DamageType\": \"axe\",", "Unknown damage type", "'axe' is not a damage type")]
    [InlineData("\"DamageType\": \"\",", "Unknown damage type", "'' is not a damage type")]
    [InlineData("\"DamageType\": 3,", "Unknown damage type", "3 is not a damage type")]
    [InlineData("\"DamageType\": null,", "Unknown damage type", "null is not a damage type")]
    [InlineData("\"DamageType\": [\"slash\"],", "Unknown damage type", "[\"slash\"] is not a damage type")]
    [InlineData("\"DamageType\": \"\\uD800\",", "Unknown damage type", "\"\\uD800\" is not a damage type")]
    [InlineData("", "Missing damage type", "the weapon has no damage type")]
    public void AMistake_IsAnErrorAtItsField_AndTheWeaponHits(string field, string category, string message)
    {
        var sword = Sword(field);
        _zones.With(sword, Stone);

        foreach (var (file, (objects, findings)) in new[]
                 {
                     (ZoneFolder.File, _zones.Load()),
                     ("objects/objects.json", _zones.LoadStandalone(sword, Stone))
                 })
        {
            Assert.Equal(new ContentFinding(ContentSeverity.Error, category, $"{file}, {Field}", message),
                Assert.Single(findings));
            var loaded = objects.Single(item => item.Id == 3061);
            Assert.Equal(new ObjectWeapon(1, 8, DamageType.Hit, 100), loaded.Details!.Weapon);
            Assert.Equal([new StatModifier<Hitroll>(3)], loaded.Modifiers);
            Assert.Contains(objects, item => item.Id == 3051);
        }

        Assert.Equal(1, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    /// <summary>A weapon without any details has no damage type either.</summary>
    [Fact]
    public void AWeaponWithoutDetails_IsAnErrorToo()
    {
        const string Sword =
            """{ "Id": 3061, "Name": "sword", "ShortDescription": "a sword", "Type": "Weapon", "WearFlags": [ "Wield" ] }""";

        var (objects, findings) = _zones.With(Sword, Stone).Load();

        Assert.Equal((DamageTypeBinder.MissingDamageType, $"{ZoneFolder.File}, {Field}"),
            (Assert.Single(findings).Category, findings[0].Location));
        Assert.Equal(2, objects.Count);
    }

    /// <summary>Every weapon the server loads has a type and no finding, and the long sword slashes.</summary>
    [Fact]
    public void TheRealWeapons_LoadWithTheirType()
    {
        var (_, _, objects, _, findings) =
            ContentLoader.LoadFromZoneFiles(Path.Combine(RealWorld.RepositoryRoot, "zones"));

        Assert.DoesNotContain(findings, finding =>
            finding.Category is DamageTypeBinder.UnknownDamageType or DamageTypeBinder.MissingDamageType);
        var weapons = objects.Where(item => item.Type is "Weapon" or "FireWeapon").ToList();
        Assert.NotEmpty(weapons);
        Assert.All(weapons, weapon => Assert.NotNull(weapon.Details?.Weapon?.DamageType));
        Assert.Same(DamageType.Slash, weapons.Single(weapon => weapon.Id == 3022).Details!.Weapon!.DamageType);
    }

    /// <summary>
    /// The files themselves, since the server skips inactive zones and objects it already has: each weapon names a type.
    /// </summary>
    [Fact]
    public void EveryWeaponInTheFiles_NamesAType()
    {
        var files = Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "zones"), "zone_*.json")
            .Concat(Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "content", "objects"), "*.json"));
        var weapons = 0;
        foreach (var file in files)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var item in document.RootElement.EnumerateObject()
                         .Single(property => property.Name.Equals("Objects", StringComparison.OrdinalIgnoreCase))
                         .Value.EnumerateArray())
            {
                if (!item.TryGetProperty("Details", out var details) || details.ValueKind != JsonValueKind.Object
                    || !details.TryGetProperty("Weapon", out var weapon) || weapon.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                weapons++;
                var written = weapon.GetProperty("DamageType");
                Assert.True(written.ValueKind == JsonValueKind.String && DamageType.Find(written.GetString()!) is not null,
                    $"{Path.GetFileName(file)}, object {item.GetProperty("Id")}: {written.GetRawText()}");
            }
        }

        Assert.NotEqual(0, weapons);
    }

    /// <summary>
    /// Each legacy number becomes its name, and the file the import writes loads with the same type. A number legacy
    /// has no attack for is a hit, with a line in the import's log.
    /// </summary>
    [Fact]
    public async Task TheImport_WritesEachLegacyNumberAsItsName()
    {
        (int Number, DamageType Type)[] table =
        [
            (0, DamageType.Whip), (1, DamageType.Whip), (2, DamageType.Whip), (3, DamageType.Slash),
            (4, DamageType.Crush), (5, DamageType.Crush), (6, DamageType.Crush), (7, DamageType.Pound),
            (8, DamageType.Blast), (9, DamageType.Blast), (10, DamageType.Blast), (11, DamageType.Stab),
            (12, DamageType.Pierce), (13, DamageType.Hit), (57, DamageType.Hit), (-1, DamageType.Hit)
        ];
        var records = table.Select((row, index) => $"""
            #{3100 + index}
            sword~
            a sword~
            A sword lies here.~
            ~
            {(index % 2 == 0 ? 5 : 6)} 1 0 0 an
            0 1 8 {row.Number} 0 100
            8 600 10
            """);
        var root = Directory.CreateTempSubdirectory("elitemud-legacy-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "wld")); // the importer's sign of a legacy world folder
            Directory.CreateDirectory(Path.Combine(root, "obj"));
            await File.WriteAllTextAsync(Path.Combine(root, "obj", "1.obj"),
                (string.Join("\n", records) + "\n#99999\n$~\n").ReplaceLineEndings("\n"));
            var output = Path.Combine(root, "out");
            var log = await new LegacyContentImporter().ImportAsync(root, output, CancellationToken.None,
                new LegacyImportOptions(IncludeRooms: false, IncludeZones: false, IncludeMobs: false));

            using var written = JsonDocument.Parse(
                await File.ReadAllTextAsync(Path.Combine(output, "objects", "objects.json")));
            Assert.Equal(
                table.Select((row, index) => (3100 + index, (string?)row.Type.Name)),
                written.RootElement.GetProperty("objects").EnumerateArray().Select(item => (
                    item.GetProperty("Id").GetInt32(),
                    item.GetProperty("Details").GetProperty("Weapon").GetProperty("DamageType").GetString())));

            var (objects, findings) = ContentLoader.LoadObjects(output);
            Assert.Empty(findings);
            Assert.Equal(
                table.Select((row, index) => (3100 + index, new ObjectWeapon(1, 8, row.Type, 100))),
                objects.Select(item => (item.Id, item.Details!.Weapon!)));

            Assert.Equal(
                ["13: no such damage type; written as 'hit'", "57: no such damage type; written as 'hit'",
                    "-1: no such damage type; written as 'hit'"],
                log.Messages.Where(line => line.Category == "Weapon damage types").Select(line => line.Text));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string Sword(string damageType) => $$"""
        { "Id": 3061, "Name": "sword", "ShortDescription": "a sword", "Type": "Weapon", "WearFlags": [ "Take", "Wield" ],
          "Details": { "Light": null, "Weapon": { "DiceCount": 1, "DiceSides": 8, {{damageType}} "Durability": 100 } },
          "modifiers": [ { "stat": "hitroll", "modifier": 3 } ] }
        """;
}
