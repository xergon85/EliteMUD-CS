using System.Text.Json;
using EliteMud.Application.World;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Legacy.Import;
using EliteMud.Server;

namespace EliteMud.Tests.Server;

/// <summary>
/// A mob is what its level says, unless its file says otherwise (docs/intents/52-mob-by-level.md): what a level gives,
/// what a file changes, its mistakes, the real content and the import.
/// </summary>
public sealed class MobByLevelContentTests : IDisposable
{
    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");
    private static readonly MobByLevel ByLevel = ContentLoader.MobsByLevel(Content);

    private const string Rat = """{ "Id": 3099, "Name": "rat", "ShortDescription": "a rat", "Level": 1 }""";

    private readonly ZoneFolder _zones = new();

    public void Dispose() => _zones.Dispose();

    [Theory]
    [InlineData(0, 25, 25, 100, 266, 9, 9, 9, 9)]
    [InlineData(1, 41, 41, 94, 266, 9, 9, 9, 9)]
    [InlineData(10, 176, 185, 44, 2_133, 10, 9, 10, 9)]
    [InlineData(30, 476, 505, -66, 100_000, 12, 11, 12, 10)]
    [InlineData(109, 1661, 1769, -505, 4_000_000, 19, 18, 22, 15)]
    public void ALevel_GivesLegacysNumbers(
        int level, long lowest, long highest, int armorClass, int experience,
        int strength, int intAndWis, int dexAndCon, int charisma)
    {
        foreach (var mob in LoadBothWays(Mob("", level)))
        {
            Assert.Equal((lowest, highest), (mob.HitDice.Lowest, mob.HitDice.Highest));
            Assert.Equal((armorClass, experience), (mob.ArmorClass, mob.Experience));
            Assert.Equal(new StatBlock(strength, dexAndCon, intAndWis, intAndWis, dexAndCon, charisma), mob.Stats);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(10, 100)]
    [InlineData(109, 11_881)]
    public void ALevel_GivesGold(int level, int gold) =>
        Assert.All(LoadBothWays(Mob("", level)), mob => Assert.Equal(gold, new MobInstance(1, mob).Purse.Coins));

    /// <summary>Each value on its own, the abilities too; a written 0 is 0.</summary>
    [Fact]
    public void WhatIsWritten_Wins_OneValueAtATime()
    {
        var normal = ByLevel.For(80);
        (string Written, MobNumbers Expected)[] cases =
        [
            ("\"Resources\": { \"HitDice\": \"2d6\" }", normal with { HitDice = new HitDice(2, 6, 0) }),
            ("\"Resources\": { \"Mana\": 5 }", normal),
            ("\"Combat\": { \"Armor\": 0 }", normal with { ArmorClass = 0 }),
            ("\"Combat\": { \"Hitroll\": 3 }", normal with { Hitroll = 3 }),
            ("\"Combat\": { \"Hitroll\": 0 }", normal with { Hitroll = 0 }),
            ("\"Attacks\": [{ \"Type\": \"bite\", \"Chance\": 100, \"DamageDice\": \"1d2\" }]", normal),
            ("\"Experience\": 0", normal with { Experience = 0 }),
            ("\"Gold\": 55", normal with { Gold = 55 }),
            ("\"Gold\": 0", normal with { Gold = 0 }),
            ("\"Stats\": { \"Strength\": 0 }", normal with { Stats = normal.Stats with { Strength = 0 } }),
            ("\"Stats\": { \"Dexterity\": 3 }", normal with { Stats = normal.Stats with { Dexterity = 3 } }),
            ("\"Stats\": { \"Intelligence\": 3 }", normal with { Stats = normal.Stats with { Intelligence = 3 } }),
            ("\"Stats\": { \"Wisdom\": 3 }", normal with { Stats = normal.Stats with { Wisdom = 3 } }),
            ("\"Stats\": { \"Constitution\": 3 }", normal with { Stats = normal.Stats with { Constitution = 3 } }),
            ("\"Stats\": { \"Charisma\": 3 }", normal with { Stats = normal.Stats with { Charisma = 3 } })
        ];

        foreach (var (written, expected) in cases)
        {
            foreach (var mob in LoadBothWays(Mob(written, level: 80)))
            {
                Assert.Equal(expected, new MobNumbers(
                    mob.HitDice, mob.ArmorClass, mob.Experience, mob.Stats, mob.Combat!.Hitroll, mob.Gold));
            }
        }
    }

    /// <summary>
    /// Each mistake is one error at the file, mob and field. The mob has its level's hit dice and the rest as written,
    /// and the other mobs of its zone load.
    /// </summary>
    [Theory]
    [InlineData("\"60x10\"", "'60x10'")]
    [InlineData("\"d10\"", "'d10'")]
    [InlineData("\"\"", "''")]
    [InlineData("\"abc\"", "'abc'")]
    [InlineData("-5", "-5")]
    [InlineData("5.5", "5.5")]
    [InlineData("1e3", "1e3")]
    [InlineData("99999999999", "99999999999")]
    [InlineData("null", "null")]
    [InlineData("true", "true")]
    [InlineData("[\"2d6\"]", "[\"2d6\"]")]
    [InlineData("{ \"Count\": 2 }", "{ \"Count\": 2 }")]
    [InlineData("\"\\uD800\"", "\"\\uD800\"")]
    public void UnreadableHitDice_AreAnErrorAtTheirField_AndTheLevelsAreUsed(string written, string shown)
    {
        var troll = Mob($$"""
            "Resources": { "HitDice": {{written}} }, "Experience": 7
            """, level: 10);
        _zones.With([], [troll, Rat], []);
        var zones = ContentLoader.LoadFromZoneFiles(_zones.Zones, byLevel: ByLevel);

        foreach (var (file, mobs, findings) in new[]
                 {
                     (ZoneFolder.File, zones.Mobs, zones.Findings),
                     Standalone(troll, Rat)
                 })
        {
            Assert.Equal(
                new ContentFinding(ContentSeverity.Error, HitDiceBinder.MalformedHitDice,
                    $"{file}, mob 3098 (a troll), Resources.HitDice",
                    $"{shown} is not hit dice, such as \"60d10+10\" or \"5000\""),
                Assert.Single(findings));
            var loaded = mobs.Single(mob => mob.Id == 3098);
            Assert.Equal((new HitDice(1, 10, 175), 7), (loaded.HitDice, loaded.Experience));
            Assert.Contains(mobs, mob => mob.Id == 3099);
        }

        Assert.Equal(1, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    /// <summary>One error at its field. The mob has its level's gold and the rest as written, and the other mobs load.</summary>
    [Theory]
    [InlineData("-5", "-5")]
    [InlineData("5.5", "5.5")]
    [InlineData("99999999999", "99999999999")]
    [InlineData("\"55\"", "'55'")]
    [InlineData("null", "null")]
    public void GoldThatIsNoAmount_IsAnErrorAtItsField_AndTheLevelsIsUsed(string written, string shown)
    {
        var troll = Mob($"\"Gold\": {written}, \"Experience\": 7", level: 10);
        _zones.With([], [troll, Rat], []);
        var zones = ContentLoader.LoadFromZoneFiles(_zones.Zones, byLevel: ByLevel);

        foreach (var (file, mobs, findings) in new[]
                 {
                     (ZoneFolder.File, zones.Mobs, zones.Findings),
                     Standalone(troll, Rat)
                 })
        {
            Assert.Equal(
                new ContentFinding(ContentSeverity.Error, GoldBinder.MalformedGold,
                    $"{file}, mob 3098 (a troll), Gold",
                    $"{shown} is not an amount of gold, a whole number from 0 to 2147483647"),
                Assert.Single(findings));
            var loaded = mobs.Single(mob => mob.Id == 3098);
            Assert.Equal((100, 7), (loaded.Gold, loaded.Experience));
            Assert.Contains(mobs, mob => mob.Id == 3099);
        }

        Assert.Equal(1, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    /// <summary>With or without quotes.</summary>
    [Theory]
    [InlineData("\"5000\"")]
    [InlineData("5000")]
    public void APlainNumber_IsTheSameEveryTime(string written)
    {
        foreach (var mob in LoadBothWays(Mob($"\"Resources\": {{ \"HitDice\": {written} }}", level: 109)))
        {
            Assert.Equal((5000L, 5000L), (mob.HitDice.Lowest, mob.HitDice.Highest));
            Assert.Equal(5000, new MobInstance(1, mob).MaxHitPoints);
        }
    }

    /// <summary>The Janitor's file says only level and sex.</summary>
    [Fact]
    public void TheRealJanitor_IsWhatLevel1Is()
    {
        var janitor = RealWorld.State.MobDefinitions[3061];

        Assert.Equal(41, new MobInstance(1, janitor).MaxHitPoints);
        Assert.Equal((94, 266), (janitor.ArmorClass, janitor.Experience));
        Assert.Equal(new StatBlock(9, 9, 9, 9, 9, 9), janitor.Stats);
    }

    /// <summary>The cityguard's file says everything but the abilities.</summary>
    [Fact]
    public void TheRealCityguard_KeepsWhatItsFileSays()
    {
        var guard = RealWorld.State.MobDefinitions[3060];

        Assert.Equal(new HitDice(1, 12, 160), guard.HitDice);
        Assert.Equal((10, 3000), (guard.ArmorClass, guard.Experience));
        Assert.Equal(10, guard.Stats.Dexterity);
        Assert.Equal(19, ByLevel.For(80).Stats.Dexterity);
    }

    [Fact]
    public void EveryRealMob_LoadsWithoutAFinding_AndHasHitPoints()
    {
        var (_, mobs, _, _, findings) =
            ContentLoader.LoadFromZoneFiles(Path.Combine(RealWorld.RepositoryRoot, "zones"));

        Assert.DoesNotContain(findings, finding => finding.Category == HitDiceBinder.MalformedHitDice);
        Assert.NotEmpty(mobs);
        Assert.All(mobs, mob => Assert.True(mob.HitDice.Lowest >= 1, $"mob {mob.Id}: {mob.HitDice}"));
    }

    /// <summary>
    /// The files themselves, since the server skips inactive zones: no mob has abilities written, and hit dice that are
    /// written can be read.
    /// </summary>
    [Fact]
    public void NoMobInTheFiles_HasAbilities_OrUnreadableHitDice()
    {
        var mobs = 0;
        foreach (var file in Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "zones"), "zone_*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (!document.RootElement.TryGetProperty("Mobs", out var written) || written.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var mob in written.EnumerateArray())
            {
                mobs++;
                var name = $"{Path.GetFileName(file)}, mob {mob.GetProperty("Id")}";
                Assert.False(mob.TryGetProperty("Stats", out _), name);
                if (mob.TryGetProperty("Resources", out var resources)
                    && resources.TryGetProperty("HitDice", out var hitDice))
                {
                    Assert.True(HitDiceBinder.Bind(name, hitDice, []) is { Lowest: >= 1 }, name);
                }
            }
        }

        Assert.NotEqual(0, mobs);
    }

    /// <summary>
    /// Every mob in the files, those of inactive zones too, and each on its own though two files may share a number: what
    /// is written, a 0 too, and level × level for the others.
    /// </summary>
    [Fact]
    public void EveryMobInTheFiles_HasTheGoldItsFileSays()
    {
        var written = new List<string>();
        var expected = new List<(int Id, int Gold)>();
        foreach (var file in Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "zones"), "zone_*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (!document.RootElement.TryGetProperty("Mobs", out var mobs) || mobs.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var mob in mobs.EnumerateArray())
            {
                var level = mob.TryGetProperty("Level", out var value) ? value.GetInt32() : 0;
                written.Add(mob.GetRawText());
                expected.Add((
                    mob.GetProperty("Id").GetInt32(),
                    mob.TryGetProperty("Gold", out var gold) ? gold.GetInt32() : level * level));
            }
        }

        var (_, loaded, findings) = Standalone([.. written]);

        Assert.NotEmpty(expected);
        Assert.Equal(expected, loaded.Select(mob => (mob.Id, new MobInstance(1, mob).Purse.Coins)));
        Assert.DoesNotContain(findings, finding => finding.Category == GoldBinder.MalformedGold);
        Assert.Contains((544, 55), expected);
        Assert.Contains((3061, 1), expected);
    }

    /// <summary>
    /// The import writes what the legacy file says: only level and sex for type A, all but the abilities for type S,
    /// and the abilities too for the old type. The game gives the rest when it loads the file.
    /// </summary>
    [Fact]
    public async Task TheImport_WritesOnlyWhatTheLegacyFileSays()
    {
        const string Records = """
            #1
            janitor~
            the Janitor~
            A janitor is here.
            ~
            ~
            1 0 0 0 800 A
            30 1
            #2
            lion~
            a hungry lion~
            A hungry lion is here.
            ~
            ~
            1 0 0 0 0 S
            25 0 -5 6d6+500
            -1
            -1
            -1
            425 145000 8 8 1
            #3
            brute~
            a brute~
            A brute is here.
            ~
            ~
            8 3 32 7 200  10 11 12 13 14 15
            20 30 4 150 160 200 300 8 8 1 5 180 190 200
            99 98 97
            1 2 3 4 5
            -1
            -1
            -1
            #99999
            $~

            """;
        var root = Directory.CreateTempSubdirectory("elitemud-legacy-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "wld")); // the importer's sign of a legacy world folder
            Directory.CreateDirectory(Path.Combine(root, "mob"));
            await File.WriteAllTextAsync(Path.Combine(root, "mob", "1.mob"), Records.ReplaceLineEndings("\n"));
            var output = Path.Combine(root, "out");
            await new LegacyContentImporter().ImportAsync(root, output, CancellationToken.None,
                new LegacyImportOptions(IncludeRooms: false, IncludeZones: false, IncludeObjects: false));

            using var document = JsonDocument.Parse(
                await File.ReadAllTextAsync(Path.Combine(output, "mobs", "mobs.json")));
            var written = document.RootElement.GetProperty("mobs").EnumerateArray().ToList();
            string[] fromLevel = ["Stats", "Resources", "Combat", "Attacks", "Gold", "Experience"];
            string[] Has(JsonElement mob) => fromLevel.Where(field => mob.TryGetProperty(field, out _)).ToArray();

            Assert.Equal((30, "Male"),
                (written[0].GetProperty("Level").GetInt32(), written[0].GetProperty("Sex").GetString()));
            Assert.Empty(Has(written[0]));
            Assert.Equal(fromLevel[1..], Has(written[1]));
            Assert.Equal(fromLevel, Has(written[2]));
            Assert.False(written[2].GetProperty("Resources").TryGetProperty("HitDice", out _));

            var (mobs, findings) = ContentLoader.LoadMobs(output, ByLevel);
            Assert.Empty(findings);
            var normal = ByLevel.For(30);
            Assert.Equal((normal.HitDice, normal.ArmorClass, normal.Experience, normal.Stats),
                (mobs[0].HitDice, mobs[0].ArmorClass, mobs[0].Experience, mobs[0].Stats));
            Assert.Equal((new HitDice(6, 6, 500), -50, 145000, ByLevel.For(25).Stats),
                (mobs[1].HitDice, mobs[1].ArmorClass, mobs[1].Experience, mobs[1].Stats));
            Assert.Equal((900, 425), (mobs[0].Gold, mobs[1].Gold));
            Assert.Equal((40, 300, new StatBlock(10, 13, 11, 12, 14, 15)),
                (mobs[2].ArmorClass, mobs[2].Experience, mobs[2].Stats));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The one mob, from a zone file and from content/mobs/mobs.json, neither with a finding.</summary>
    private MobDefinition[] LoadBothWays(string mob)
    {
        _zones.With([], [mob], []);
        var zones = ContentLoader.LoadFromZoneFiles(_zones.Zones, byLevel: ByLevel);
        var (_, mobs, findings) = Standalone(mob);
        Assert.Empty(zones.Findings);
        Assert.Empty(findings);
        return [Assert.Single(zones.Mobs), Assert.Single(mobs)];
    }

    private (string File, IReadOnlyList<MobDefinition> Mobs, IReadOnlyList<ContentFinding> Findings) Standalone(
        params string[] mobs)
    {
        var (loaded, findings) = _zones.LoadStandaloneMobs(ByLevel, mobs);
        return ("mobs/mobs.json", loaded, findings);
    }

    /// <param name="written">The fields its file has besides who it is and its level</param>
    private static string Mob(string written, int level)
    {
        var rest = written.Length == 0 ? "" : $", {written}";
        return $$"""
            { "Id": 3098, "Name": "troll", "ShortDescription": "a troll", "Level": {{level}} {{rest}} }
            """;
    }
}
