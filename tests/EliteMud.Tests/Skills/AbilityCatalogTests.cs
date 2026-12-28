using EliteMud.Tests.Server;
using EliteMud.Tests.Ai;
using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Skills;

public sealed class AbilityCatalogTests
{
    [Theory]
    [InlineData("description")]
    [InlineData("mechanics")]
    public void PlannedFilesRejectFieldsBeyondTheirIdentity(string field)
    {
        using var content = new SkillContent();
        var skills = SkillTree.Shipped();
        var planned = skills.Add("future/fixture-skill.json", Planned(999, "fixture-skill", "Fixture Skill"));
        planned[field] = field == "mechanics" ? new JsonObject() : JsonValue.Create("Follow a trail");

        CheckSkillReport(content.Folder(skills), "rules/skills/future/fixture-skill.json", field, "planned");

        planned.Remove(field);
        Assert.Empty(ServerBootstrap.BuildRules(content.Folder(skills)).SkillFindings);
    }

    [Theory]
    [InlineData("\"unknown\"")]
    [InlineData("\"\"")]
    [InlineData("\"1\"")]
    [InlineData("1")]
    public void StatusMustBeAnExplicitName(string written)
    {
        using var content = new SkillContent();
        var skills = SkillTree.Shipped();
        var planned = skills.Add("fixture-skill.json", Planned(999, "fixture-skill", "Fixture Skill"));
        planned["status"] = JsonNode.Parse(written);

        CheckSkillReport(content.Folder(skills), "rules/skills/fixture-skill.json", "status",
            written == "1" ? "takes text" : "status must be active, planned or disabled");
    }

    [Theory]
    [InlineData("slug")]
    [InlineData("status")]
    public void ExistingVersionOneFilesRequireEveryIdentityField(string field)
    {
        using var content = new SkillContent();
        var skills = SkillTree.Shipped();
        skills.Skill(323).Remove(field);

        CheckSkillReport(content.Folder(skills), "rules/skills/kick.json", field,
            field == "slug" ? "needs a nonblank slug" : "status must be active, planned or disabled");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DuplicateIdentityLeavesNeitherClaimAvailable(bool sameSlug, bool reverse)
    {
        using var content = new SkillContent();
        var skills = SkillTree.Shipped();
        var original = reverse ? "a/kick.json" : "z/kick.json";
        var copy = reverse ? "z/copy.json" : "a/copy.json";
        skills.Move(323, original);
        skills.Add(copy, Planned(sameSlug ? 999 : 323, sameSlug ? "kick" : "fixture-skill", "Copy"));

        var rules = SkillContent.Check(content.Folder(skills), clashes: 2);
        var field = sameSlug ? "slug" : "id";
        Assert.Empty(rules.SkillFindings);
        foreach (var (file, other) in new[] { (original, copy), (copy, original) })
        {
            var clash = Assert.Single(rules.AbilityClashes,
                clash => clash.Location.StartsWith($"rules/skills/{file}, {field} ("));
            Assert.Contains($"as at rules/skills/{other};", clash.Message);
        }

        Assert.False(rules.SkillRegistry.IsAvailable(new SkillId(323)));
        Assert.True(rules.SkillRegistry.IsAvailable(new SkillId(324)));
    }

    [Fact]
    public void CureBlindCanKeepItsNumberWithoutTakingTheCurePrefix()
    {
        var rules = ServerBootstrap.BuildRules(Path.Combine(RealWorld.RepositoryRoot, "content"));

        Assert.Empty(rules.SpellFindings);
        Assert.True(rules.Spells.Catalog.TryResolve("cure-blind", out var cureBlind));
        Assert.Equal(14, cureBlind.Value);
        Assert.Equal("cure-blind", rules.Spells.Catalog.SlugOf(cureBlind));
        Assert.Equal(15, rules.SpellRegistry.Find("cure")!.Id.Value);
        Assert.Null(rules.SpellRegistry.Find("14"));
        Assert.Null(rules.SpellRegistry.Find("cure bli"));
        Assert.Null(rules.SpellRegistry.Find("cure blind"));
    }

    [Theory]
    [InlineData(1, "'armor'")]
    [InlineData(3, "'bless'")]
    [InlineData(5, "'burning hands' guard")]
    [InlineData(15, "'cure'")]
    [InlineData(16, "'cure light'")]
    [InlineData(30, "'lightning bolt' guard")]
    [InlineData(32, "'magic missile' guard")]
    [InlineData(79, "'mind jab' guard")]
    [InlineData(90, "'gravity focus' guard")]
    public async Task ShippedCureBlindPreservesEveryPlayableCast(int id, string argument)
    {
        using var fixture = new BuffFixture();
        using var game = new TestGame(fixture.World, new FixedRandom(20), admin: true);
        var caster = fixture.Player(game, "Caster", 90, id);
        var actor = caster.Context.Player;
        actor.HitPoints = 50;
        actor.Mana = actor.MaxMana = 1000;
        var guard = fixture.Guard();

        foreach (var unavailable in new[] { "14", "'cure blind'", "'cure bl'" })
        {
            await game.Type(caster, $"cast {unavailable}");
            Assert.Equal(["Sim Sala Bim Bam Bom???"], caster.Lines());
        }

        Assert.Equal(0, actor.GetSpell(new SpellId(14)));

        // Knowing it, as an administrator can make them, makes it no more castable
        await game.Type(caster, "skillset me 14 80");
        Assert.Equal(80, actor.GetSpell(new SpellId(14)));
        caster.Lines();
        await game.Type(caster, "cast 14");
        Assert.Equal(["Sim Sala Bim Bam Bom???"], caster.Lines());
        await game.Type(caster, $"cast {argument}");
        Assert.True(actor.Mana < 1000);
        if (id is 1 or 3)
        {
            Assert.Contains(actor.Affects, affect => affect.Source == AffectSource.Spell(new SpellId(id)));
        }
        else if (id is 15 or 16)
        {
            Assert.True(actor.HitPoints > 50);
        }
        else
        {
            Assert.True(guard.HitPoints < guard.MaxHitPoints);
        }
    }

    [Fact]
    public void ActivatedIdentityNeedsMechanics()
    {
        using var content = new SkillContent();
        var skills = SkillTree.Shipped();
        skills.Remove(323);
        var kick = skills.Add("planned/kick.json", Planned(323, "kick", "kick"));
        var planned = ServerBootstrap.BuildRules(content.Folder(skills));
        Assert.False(planned.SkillRegistry.IsAvailable(new SkillId(323)));
        Assert.True(planned.Skills.Catalog.TryResolve("kick", out var id));

        kick["status"] = "active";
        CheckSkillReport(content.Folder(skills), "rules/skills/planned/kick.json", "mechanics", "mechanics");

        var implemented = SkillTree.Shipped().Skill(323);
        foreach (var field in new[] { "command", "targetType", "minimumPosition", "checks", "onHit", "messages" })
        {
            kick[field] = implemented[field]!.DeepClone();
        }

        var activated = ServerBootstrap.BuildRules(content.Folder(skills));
        Assert.True(activated.Skills.Catalog.TryResolve("kick", out var same));
        Assert.Equal(id, same);
        Assert.True(activated.SkillRegistry.TryGetActiveSkill(same, out _));
    }

    [Fact]
    public void DisabledFormulasGetTheSameValidationAsActiveFormulas()
    {
        using var content = new SkillContent();
        var skills = SkillTree.Shipped();
        var dodge = skills.Skill(318);
        var original = dodge["mechanics"]!["activationFormula"]!.DeepClone();
        dodge["mechanics"]!["activationFormula"] = "return noSuchVariable";
        var activeError = CheckBrokenFormula(content.Folder(skills));

        dodge["status"] = "disabled";
        Assert.Equal(activeError, CheckBrokenFormula(content.Folder(skills)));

        dodge["mechanics"]!["activationFormula"] = original;
        var disabled = ServerBootstrap.BuildRules(content.Folder(skills));
        ServerBootstrap.StopOnBrokenRules(disabled);
        Assert.False(disabled.SkillRegistry.TryGetPassiveSkill(new SkillId(318), out _));

        dodge["status"] = "active";
        var reactivated = ServerBootstrap.BuildRules(content.Folder(skills));
        ServerBootstrap.StopOnBrokenRules(reactivated);
        Assert.True(reactivated.SkillRegistry.TryGetPassiveSkill(new SkillId(318), out _));
    }

    private static string CheckBrokenFormula(string root)
    {
        var rules = ServerBootstrap.BuildRules(root);
        var error = Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.StopOnBrokenRules(rules));
        using var output = new StringWriter();
        Assert.True(ServerBootstrap.ValidateContent(root, output) > 0);
        const string field = "rules/skills/dodge.json, mechanics.activationFormula";
        var line = Assert.Single(error.Message.Split('\n'), line => line.Contains(field)).Trim();
        Assert.Contains("noSuchVariable", line);
        Assert.Contains(line, output.ToString());
        return line;
    }

    private static JsonObject Planned(int id, string slug, string name) =>
        new() { ["version"] = 1, ["id"] = id, ["slug"] = slug, ["name"] = name, ["status"] = "planned" };

    private static ServerBootstrap.LoadedRules CheckSkillReport(string root, string file, string field, string reason)
    {
        var rules = ServerBootstrap.BuildRules(root);
        var finding = Assert.Single(rules.SkillFindings, finding => finding.File == file && finding.Path == field);
        Assert.Contains(reason, finding.Detail);
        var log = new FakeLogger();
        ServerBootstrap.ReportSkills(rules, log);
        Assert.Contains(log.Collector.GetSnapshot(), record => record.Message.Contains(finding.Detail));
        using var output = new StringWriter();
        Assert.True(ServerBootstrap.ValidateContent(root, output) > 0);
        Assert.Contains($"{file}, {field}", output.ToString());
        Assert.Contains(finding.Message, output.ToString());
        return rules;
    }
}
