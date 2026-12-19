using EliteMud.Game;
using EliteMud.Server;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Spells;

public sealed class SpellMetadataLoaderTests : IDisposable
{
    private readonly string _contentRoot = Directory.CreateTempSubdirectory("elitemud-spells-").FullName;

    public void Dispose() => Directory.Delete(_contentRoot, recursive: true);

    [Theory]
    [InlineData("Fighting", Position.Fighting)]
    [InlineData("fighting", Position.Fighting)]
    [InlineData("Standing", Position.Standing)]
    public void MinimumPosition_TakesFightingOrStanding(string written, Position position)
    {
        var (spell, output) = Load($"\"{written}\"");

        Assert.Equal(position, spell.MinimumPosition);
        Assert.DoesNotContain("no valid minimumPosition", output);
    }

    [Theory]
    [InlineData("999")] // no such position: nobody could ever cast it
    [InlineData("8")] // Standing's own number
    [InlineData("7")]
    [InlineData("Sitting")]
    [InlineData("Figthing")]
    [InlineData("")]
    [InlineData(null)]
    public void MinimumPosition_AnythingElse_WarnsAndIsStanding(string? written)
    {
        var (spell, output) = Load(written == null ? "null" : $"\"{written}\"");

        Assert.Equal(Position.Standing, spell.MinimumPosition);
        Assert.Contains(
            $"rules/spells/test-spell.json, minimumPosition (spell 1 'test spell'): has no valid minimumPosition " +
            $"('{written}'); using Standing.", output);
    }

    private (SpellMetadata Spell, string Output) Load(string minimumPosition)
    {
        Directory.CreateDirectory(Path.Combine(_contentRoot, "rules", "spells"));
        File.WriteAllText(
            Path.Combine(_contentRoot, "rules", "spells", "test-spell.json"),
            $$"""{"version": 1, "id": 1, "slug": "test-spell", "status": "active", "name": "test spell", "minimumPosition": {{minimumPosition}}}""");

        var log = new FakeLogger();
        var spell = Assert.Single(ContentLoader.LoadSpells(_contentRoot, log)).Value;
        return (spell, string.Join(Environment.NewLine, log.Collector.GetSnapshot().Select(record => record.Message)));
    }
}
