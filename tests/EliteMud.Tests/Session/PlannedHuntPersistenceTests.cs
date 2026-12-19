using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Game;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Session;

public sealed class PlannedHuntPersistenceTests
{
    [Fact]
    public async Task ShippedHuntStaysOpaqueAcrossSaveAndReconnect()
    {
        using var fixture = new BuffFixture();
        using var game = new TestGame(fixture.World, admin: true);
        var catalog = game.Service<SkillMetadataRegistry>().Catalog;
        Assert.True(catalog.TryResolve("hunt", out var hunt));
        Assert.Equal(334, hunt.Value);
        const string skills = """{"334":75}""";
        const string gainTimes = """{"334":"2026-01-23T12:34:56Z"}""";
        var character = BuffFixture.Character(null);
        character.Skills = skills;
        character.LastSkillgainTimes = gainTimes;

        var player = Load();
        using (var connection = game.Connect(player))
        {
            await game.Type(connection, "skills");
            Assert.DoesNotContain(connection.Lines(), line => line.Contains("hunt"));
            game.Leave(connection);
        }

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        Assert.Equal(skills, character.Skills);
        Assert.Equal(gainTimes, character.LastSkillgainTimes);

        var reloaded = Load();
        Assert.Equal(0, reloaded.GetSkill(hunt));
        Assert.False(reloaded.GetAllSkillgainTimes().ContainsKey(hunt));
        using (var connection = game.Connect(reloaded))
        {
            await game.Type(connection, "skills");
            Assert.DoesNotContain(connection.Lines(), line => line.Contains("hunt"));
            game.Leave(connection);
        }

        using var fresh = game.Connect(new PlayerState(2, "Fresh", BuffFixture.Yard, 20, "ranger", "human", sex: 1));
        Assert.Equal(0, fresh.Context.Player.GetSkill(hunt));
        await game.Type(fresh, "setskill hunt 75");
        Assert.Contains("Unknown skill: hunt", fresh.Lines());
        Assert.Equal(0, fresh.Context.Player.GetSkill(hunt));

        PlayerState Load() => CharacterMapper.ToPlayerState(character, 1, fixture.World,
            AffectDefinitions.Of(game.Service<SpellRegistry>()), NullLogger.Instance);
    }
}
