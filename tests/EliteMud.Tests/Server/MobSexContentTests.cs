using System.Text.Json;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Server;

namespace EliteMud.Tests.Server;

/// <summary>
/// The sex a mob's file gives it, through both loaders, and its mistakes
/// (docs/intents/63-deaths-and-misses-read-as-legacy.md).
/// </summary>
public sealed class MobSexContentTests : IDisposable
{
    private static readonly MobByLevel ByLevel =
        ContentLoader.MobsByLevel(Path.Combine(RealWorld.RepositoryRoot, "content"));

    private const string Rat = """{ "Id": 3099, "Name": "rat", "ShortDescription": "a rat", "Level": 1 }""";

    private readonly ZoneFolder _zones = new();

    public void Dispose() => _zones.Dispose();

    [Theory]
    [InlineData(", \"Sex\": \"Male\"", "Male")]
    [InlineData(", \"Sex\": \"Female\"", "Female")]
    [InlineData(", \"Sex\": \"Neutral\"", "Neutral")]
    [InlineData(", \"Sex\": \"female\"", "Female")]
    [InlineData(", \"Sex\": \"MALE\"", "Male")]
    [InlineData("", "Neutral")]
    public void AMob_HasTheSexItsFileSays(string written, string name)
    {
        var sex = Sex.Find(name);
        foreach (var (_, mobs, findings) in LoadBothWays(Troll(written)))
        {
            Assert.Empty(findings);
            Assert.Equal(sex, Assert.Single(mobs).Sex);
        }
    }

    /// <summary>One error at the file, mob and field. The mob is Neutral and has the rest, and its zone loads.</summary>
    [Theory]
    [InlineData("\"Mael\"", "'Mael' is not a sex (did you mean 'Male'?)")]
    [InlineData("\"FEMAEL\"", "'FEMAEL' is not a sex (did you mean 'Female'?)")]
    [InlineData("\"orc\"", "'orc' is not a sex")]
    [InlineData("\"\"", "'' is not a sex")]
    [InlineData("\"1\"", "'1' is not a sex")]
    [InlineData("1", "1 is not a sex")]
    [InlineData("null", "null is not a sex")]
    [InlineData("[\"Male\"]", "[\"Male\"] is not a sex")]
    public void SomethingElse_IsAnErrorAtItsField(string written, string message)
    {
        foreach (var (file, mobs, findings) in LoadBothWays(Troll($", \"Sex\": {written}, \"Experience\": 7"), Rat))
        {
            Assert.Equal(
                new ContentFinding(
                    ContentSeverity.Error, SexBinder.UnknownSex, $"{file}, mob 3098 (a troll), Sex", message),
                Assert.Single(findings));
            var troll = mobs.Single(mob => mob.Id == 3098);
            Assert.Equal((Sex.Neutral, 7), (troll.Sex, troll.Experience));
            Assert.Contains(mobs, mob => mob.Id == 3099);
        }

        Assert.Equal(1, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    /// <summary>The files themselves, since the server skips inactive zones.</summary>
    [Fact]
    public void EveryMobInTheFiles_HasASexThatCanBeRead()
    {
        var findings = new List<ContentFinding>();
        var read = 0;
        foreach (var file in Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "zones"), "zone_*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (!document.RootElement.TryGetProperty("Mobs", out var mobs) || mobs.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var mob in mobs.EnumerateArray())
            {
                if (mob.TryGetProperty("Sex", out var sex))
                {
                    read++;
                    SexBinder.Bind($"{Path.GetFileName(file)}, mob {mob.GetProperty("Id")}", sex, findings);
                }
            }
        }

        Assert.Empty(findings);
        Assert.NotEqual(0, read);
    }

    [Fact]
    public void TheRealHalfling_IsMale() => Assert.Equal(Sex.Male, RealWorld.State.MobDefinitions[544].Sex);

    /// <summary>From a zone file, and from content/mobs/mobs.json.</summary>
    private IEnumerable<(string File, IReadOnlyList<MobDefinition> Mobs, IReadOnlyList<ContentFinding> Findings)>
        LoadBothWays(params string[] mobs)
    {
        _zones.With([], mobs, []);
        var zones = ContentLoader.LoadFromZoneFiles(_zones.Zones, byLevel: ByLevel);
        yield return (ZoneFolder.File, zones.Mobs, zones.Findings);

        var (standalone, findings) = _zones.LoadStandaloneMobs(ByLevel, mobs);
        yield return ("mobs/mobs.json", standalone, findings);
    }

    /// <param name="written">The fields its file has besides who it is and its level, each after a comma</param>
    private static string Troll(string written) =>
        $$"""{ "Id": 3098, "Name": "troll", "ShortDescription": "a troll", "Level": 10 {{written}} }""";
}
