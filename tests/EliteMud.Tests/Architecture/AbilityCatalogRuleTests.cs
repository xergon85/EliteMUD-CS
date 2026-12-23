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
        const int id = 999;
        const string slug = "fixture-skill";
        const string name = "Fixture Skill";
        skills.Add("future/fixture-skill.json", new JsonObject
        {
            ["version"] = 1, ["id"] = id, ["slug"] = slug, ["name"] = name, ["status"] = "planned"
        });
        var originalRoot = content.Folder(skills);
        var original = ServerBootstrap.BuildRules(originalRoot);
        var player = new PlayerState(1, "Ranger", 1, 20, "ranger", "human", 1);

        Assert.True(original.Skills.Catalog.TryResolve(slug, out var added));
        Assert.Equal(id, added.Value);
        Assert.Equal(slug, original.Skills.Catalog.SlugOf(added));
        Assert.False(original.Skills.Catalog.TryResolve("fixture-skil", out _));
        Assert.False(original.SkillRegistry.IsAvailable(added));
        Assert.False(original.SkillRegistry.TryGetActiveSkill(added, out _));
        Assert.False(original.SkillRegistry.TryGetPassiveSkill(added, out _));
        Assert.Null(original.Skills.GetByNameOrAlias(name));

        skills.Move(id, "new/place/trailing.json");
        skills.Skill(id)["name"] = "Find a Trail";
        var movedRoot = content.Folder(skills);
        var moved = ServerBootstrap.BuildRules(movedRoot);
        using var fixture = new BuffFixture();
        using var before = new TestGame(fixture.World, content: baselineRoot);
        using var after = new TestGame(fixture.World, content: movedRoot);
        Assert.Equal(RegisteredCommands(before), RegisteredCommands(after));

        Assert.Empty(moved.SkillFindings);
        Assert.True(moved.Skills.Catalog.TryResolve(slug, out var same));
        Assert.Equal(added, same);
        Assert.Equal(slug, moved.Skills.Catalog.SlugOf(same));
        Assert.Equal(0, player.GetSkill(same));
        Assert.False(moved.Skills.Catalog.TryResolve("trailing", out _));
        Assert.False(moved.Skills.Catalog.TryResolve("Find a Trail", out _));

        var character = BuffFixture.Character(null);
        character.Skills = """{"999":87}""";
        var loaded = CharacterMapper.ToPlayerState(
            character, 1, fixture.World, AffectDefinitions.Of(after.Service<SpellRegistry>()), NullLogger.Instance);
        Assert.Equal(87, loaded.GetSkill(added));
        Assert.False(moved.SkillRegistry.IsAvailable(added));
        CharacterMapper.UpdateCharacterFromPlayerState(character, loaded);
        Assert.Equal("""{"999":87}""", character.Skills);
    }

    private static IEnumerable<string> RegisteredCommands(TestGame game) =>
        game.Service<IEnumerable<ICommandHandler>>().Where(handler => handler.Definition is not null)
            .Select(handler => $"{handler.Definition!.Name} {string.Join(' ', handler.Definition.Aliases)}")
            .Order(StringComparer.Ordinal);
}
