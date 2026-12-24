using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Session;

public sealed class PlannedHuntPersistenceTests
{
    [Fact]
    public async Task ShippedHuntIsRememberedAndListedAcrossSaveAndReconnect_ButStaysUnavailable()
    {
        using var fixture = new BuffFixture();
        using var game = new TestGame(fixture.World, admin: true);
        var catalog = game.Service<SkillMetadataRegistry>().Catalog;
        Assert.True(catalog.TryResolve("hunt", out var hunt));
        Assert.Equal(334, hunt.Value);
        const string skills = """{"334":75}""";
        const string gainTimes = """{"334":"2026-01-23T12:34:56Z"}""";
        var gained = new DateTime(2026, 1, 23, 12, 34, 56, DateTimeKind.Utc);
        var log = new FakeLogger();
        var character = BuffFixture.Character(null);
        character.Skills = skills;
        character.LastSkillgainTimes = gainTimes;

        for (var visit = 0; visit < 2; visit++)
        {
            var player = Load(character);
            Assert.Equal(75, player.GetSkill(hunt));
            Assert.Equal(gained, player.GetAllSkillgainTimes()[hunt]);

            using var connection = game.Connect(player);
            await game.Type(connection, "skills");
            Assert.Contains(connection.Lines(), line => line.Contains("hunt*") && line.EndsWith("75%"));
            await game.Type(connection, "skillset me hunt 75");
            Assert.Equal(
                ["You set Hero's hunt to 75% (was 75%).", "Warning: hunt is planned, so nobody can use it for now."],
                connection.Lines());
            Assert.Equal(75, player.GetSkill(hunt));
            game.Leave(connection);

            CharacterMapper.UpdateCharacterFromPlayerState(character, player);
            Assert.Equal(skills, character.Skills);
            Assert.Equal(gainTimes, character.LastSkillgainTimes);
        }

        Assert.Empty(log.Collector.GetSnapshot());
        var registry = game.Service<SkillRegistry>();
        Assert.False(registry.IsAvailable(hunt));
        Assert.False(registry.TryGetActiveSkill(hunt, out _));
        Assert.False(registry.TryGetPassiveSkill(hunt, out _));

        var fresh = Load(BuffFixture.Character(null));
        Assert.Equal(0, fresh.GetSkill(hunt));
        Assert.Empty(fresh.GetAllSkills());
        using var newcomer = game.Connect(fresh);
        await game.Type(newcomer, "skills");
        Assert.DoesNotContain(newcomer.Lines(), line => line.Contains("hunt"));

        PlayerState Load(Character saved) => CharacterMapper.ToPlayerState(saved, 1, fixture.World,
            AffectDefinitions.Of(game.Service<SpellRegistry>()), log);
    }
}
