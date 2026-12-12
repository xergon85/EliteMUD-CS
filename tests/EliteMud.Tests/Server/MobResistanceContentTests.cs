using EliteMud.Game;
using EliteMud.Server;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Server;

/// <summary>A mob's saves and resistance list, as the zone files give them.</summary>
public sealed class MobResistanceContentTests : IDisposable
{
    private readonly string _zones = Directory.CreateTempSubdirectory("elitemud-zones-").FullName;
    private readonly FakeLogger _log = new();

    public void Dispose() => Directory.Delete(_zones, recursive: true);

    [Fact]
    public void SavesAndResists_Load()
    {
        var mob = LoadMob("""
            "Saves": { "Magic": 30, "MagicResistance": 50 },
            "Resists": [ { "Type": "CharmPerson", "Percent": 100 }, { "Type": "Bash", "Percent": "Level2" } ]
            """);

        Assert.Equal(new MobSaves(Magic: 30, MagicResistance: 50), mob.Saves);
        Assert.Equal(
            new[] { new MobResist("CharmPerson", new ResistPercent.Fixed(100)), new MobResist("Bash", new ResistPercent.TimesLevel(2)) },
            mob.Resists);
        Assert.DoesNotContain(_log.Collector.GetSnapshot(), record => record.Level >= LogLevel.Warning);
    }

    [Fact]
    public void AMobWithNothing_HasNoSavesOrResists()
    {
        var mob = LoadMob("\"Skills\": []");

        Assert.Null(mob.Saves);
        Assert.Empty(mob.Resists);
    }

    [Fact]
    public void TheOldResistancesField_StillLoads_WithAWarning_AndIsIgnored()
    {
        var mob = LoadMob("\"Resistances\": [ \"Resist_4:30\", \"Resist_40:100\" ]");

        Assert.Null(mob.Saves);
        Assert.Empty(mob.Resists);
        Assert.Contains(
            _log.Collector.GetSnapshot(),
            record => record.Message.Contains("Mob 5000") && record.Message.Contains("Resistances"));
    }

    [Theory]
    [InlineData("\"Lots\"")]
    [InlineData("524432")]
    public void AResistPercentThatMeansNothing_IsSkipped_WithAWarning(string percent)
    {
        var mob = LoadMob($$"""
            "Resists": [ { "Type": "Sleep", "Percent": {{percent}} }, { "Type": "Summon", "Percent": 100 } ]
            """);

        Assert.Equal("Summon", Assert.Single(mob.Resists).Type);
        Assert.Contains(_log.Collector.GetSnapshot(), record => record.Message.Contains(percent));
    }

    [Fact]
    public void AResistWithoutAPercent_IsSkipped_WithAWarning()
    {
        var mob = LoadMob("""
            "Resists": [ { "Type": "Sleep" }, { "Type": "Summon", "Percent": 100 } ]
            """);

        Assert.Equal("Summon", Assert.Single(mob.Resists).Type);
        Assert.Contains(_log.Collector.GetSnapshot(), record => record.Message.Contains("Sleep (none)"));
    }

    /// <summary>The real zones/: the misread import is gone, and every value is one legacy allows.</summary>
    [Fact]
    public void TheRealZones_HoldOnlyWhatLegacyAllows()
    {
        var mobs = ContentLoader.LoadFromZoneFiles(Path.Combine(RealWorld.RepositoryRoot, "zones")).Mobs;

        var general = mobs.Single(mob => mob.Id == 12077);
        Assert.Null(general.Saves);
        Assert.Empty(general.Resists);
        Assert.Contains(mobs, mob => mob.Saves?.MagicResistance > 0);
        Assert.All(
            mobs.Where(mob => mob.Saves is not null).Select(mob => mob.Saves!),
            saves => Assert.All(
                new[] { saves.Physical, saves.Mental, saves.Magic, saves.Poison, saves.MagicResistance },
                value => Assert.InRange(value ?? 0, 0, 100)));
        Assert.All(
            mobs.SelectMany(mob => mob.Resists).Select(resist => resist.Percent).OfType<ResistPercent.Fixed>(),
            percent => Assert.InRange(percent.Percent, -100, 100));
    }

    private MobDefinition LoadMob(string fields)
    {
        File.WriteAllText(Path.Combine(_zones, "zone_050_Test.json"), $$"""
            {
              "Zone": { "Id": 50, "Name": "Test", "RoomRange": { "Min": 5000, "Max": 5099 }, "ResetCommands": [] },
              "Rooms": [ { "Id": 5000, "Name": "Room", "Description": "A room.", "Exits": [] } ],
              "Mobs": [ { "Id": 5000, "Name": "lion", "Level": 20, {{fields}} } ],
              "Objects": []
            }
            """);
        return Assert.Single(ContentLoader.LoadFromZoneFiles(_zones, _log).Mobs);
    }
}
