using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Server;
using EliteMud.Tests.Skills;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Architecture;

public sealed class AbilityCatalogRuleTests
{
    [Fact]
    public void AnIdentityAddedOnlyInContentCanMoveAndChangeItsDisplayNameWithoutGrantingPractice()
    {
        using var content = new SkillContent();
        var skills = SkillTree.Shipped();
        var baselineRoot = content.Folder(skills);
        skills.Add("future/hunt.json", new JsonObject
        {
            ["version"] = 1, ["id"] = 334, ["slug"] = "hunt", ["name"] = "Hunt", ["status"] = "planned"
        });
        var originalRoot = content.Folder(skills);
        var original = ServerBootstrap.BuildRules(originalRoot);
        var player = new PlayerState(1, "Ranger", 1, 20, "ranger", "human", 1);

        Assert.Equal(13, original.Skills.Catalog.Entries.Count);
        Assert.Equal(9, original.Spells.Catalog.Entries.Count);
        Assert.True(original.Skills.Catalog.TryResolve("hunt", out var hunt));
        Assert.Equal(334, hunt.Value);
        Assert.Equal("hunt", original.Skills.Catalog.SlugOf(hunt));
        Assert.False(original.Skills.Catalog.TryResolve("hnut", out _));
        Assert.False(original.SkillRegistry.IsAvailable(hunt));
        Assert.False(original.SkillRegistry.TryGetActiveSkill(hunt, out _));
        Assert.False(original.SkillRegistry.TryGetPassiveSkill(hunt, out _));
        Assert.Null(original.Skills.GetByNameOrAlias("Hunt"));

        skills.Move(334, "new/place/trailing.json");
        skills.Skill(334)["name"] = "Find a Trail";
        var movedRoot = content.Folder(skills);
        var moved = ServerBootstrap.BuildRules(movedRoot);
        using var fixture = new BuffFixture();
        using var before = new TestGame(fixture.World, content: baselineRoot);
        using var after = new TestGame(fixture.World, content: movedRoot);
        Assert.Equal(RegisteredCommands(before), RegisteredCommands(after));

        Assert.Empty(moved.SkillFindings);
        Assert.True(moved.Skills.Catalog.TryResolve("hunt", out var same));
        Assert.Equal(hunt, same);
        Assert.Equal("hunt", moved.Skills.Catalog.SlugOf(same));
        Assert.Equal(0, player.GetSkill(same));
        Assert.False(moved.Skills.Catalog.TryResolve("trailing", out _));
        Assert.False(moved.Skills.Catalog.TryResolve("Find a Trail", out _));

        var character = BuffFixture.Character(null);
        character.Skills = """{"334":87}""";
        var loaded = CharacterMapper.ToPlayerState(
            character, 1, fixture.World, AffectDefinitions.Of(after.Service<SpellRegistry>()), NullLogger.Instance);
        Assert.Equal(0, loaded.GetSkill(hunt));
        CharacterMapper.UpdateCharacterFromPlayerState(character, loaded);
        Assert.Equal("""{"334":87}""", character.Skills);
    }

    private static IEnumerable<string> RegisteredCommands(TestGame game) =>
        game.Service<IEnumerable<ICommandHandler>>().Where(handler => handler.Definition is not null)
            .Select(handler => $"{handler.Definition!.Name} {string.Join(' ', handler.Definition.Aliases)}")
            .Order(StringComparer.Ordinal);
}
