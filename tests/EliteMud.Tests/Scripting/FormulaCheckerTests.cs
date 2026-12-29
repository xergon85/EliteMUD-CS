using System.Text.Json;
using EliteMud.Application.Effects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Scripting;

public class FormulaCheckerTests
{
    private readonly FormulaEvaluator _evaluator = new();

    [Fact]
    public void Check_ValidFormula_HasNoErrors()
    {
        var slot = new FormulaSlot("kick.checks[0].chance", "return ((10 - div(victimAC, 10)) * 2) + random(1,101) <= skillPercent",
            typeof(SkillChanceInputs), FormulaResult.Boolean);

        Assert.Empty(FormulaChecker.Check(_evaluator, new[] { slot }));
    }

    [Theory]
    [InlineData("return level + bonus", "unknown variable(s) 'bonus'")] // variable the slot doesn't provide (static check)
    [InlineData("return level > 5", "expected a number")]              // wrong result type
    [InlineData("return level +", "syntax error")]                     // broken Lua
    public void Check_BrokenFormula_ReportsWhy(string formula, string expected)
    {
        var slot = new FormulaSlot("magic missile.effects[0].amount", formula, typeof(LevelInputs), FormulaResult.Number);

        var error = Assert.Single(FormulaChecker.Check(_evaluator, new[] { slot }));
        Assert.Contains(expected, error);
        Assert.Contains("magic missile.effects[0].amount", error);
    }

    [Fact]
    public void Check_UnknownVariableInUntakenBranch_IsReported()
    {
        // With level = 1 a sample run never reads 'typo'; the static check still catches it
        var slot = new FormulaSlot("magic missile.effects[0].amount", "return level == 1 and 1 or typo",
            typeof(LevelInputs), FormulaResult.Number);

        var error = Assert.Single(FormulaChecker.Check(_evaluator, new[] { slot }));
        Assert.Contains("unknown variable(s) 'typo'", error);
        Assert.Contains("available: div, level, math, random", error);
    }

    [Fact]
    public void Check_MissingFormula_IsSkipped()
    {
        // No formula in content means the code uses its fallback; nothing to check
        var slot = new FormulaSlot("bash.damageFormula", null, typeof(NoInputs), FormulaResult.Number);

        Assert.Empty(FormulaChecker.Check(_evaluator, new[] { slot }));
    }

    [Fact]
    public void CreateSample_UsesNonZeroNumbers()
    {
        // 1, not 0, so formulas that divide by an input don't fail the check
        var sample = (DefenseEffectInputs)FormulaChecker.CreateSample(typeof(DefenseEffectInputs));

        Assert.Equal(new DefenseEffectInputs(1, 1), sample);
    }

    /// <summary>
    /// Every "...Formula" field in the content files reaches a formula slot. A field the loader forgets to map
    /// would otherwise silently fall back to hard-coded values and skip the startup check.
    /// </summary>
    // Content formulas nothing reads yet; each entry points to the issue that wires it up.
    private static readonly HashSet<string> KnownUnusedFormulas = new(StringComparer.OrdinalIgnoreCase)
    {
        // #33: multi-attack is hard-coded in CombatRound (difficulty 120/140/160)
        "second attack.activationFormula",
        "third attack.activationFormula",
        "fourth attack.activationFormula",
        "dual wield.activationFormula",
    };

    /// <summary>Every spell file of the content, as the game finds them, as JSON.</summary>
    internal static List<JsonElement> ContentSpells(string contentRoot) =>
        ContentDiscovery.Find(contentRoot, "rules/spells").Files
            .Select(file => JsonDocument.Parse(File.ReadAllText(file.FullPath)).RootElement)
            .ToList();

    /// <summary>Every skill file of the content, as the game finds them, as JSON.</summary>
    internal static List<JsonElement> ContentSkills(string contentRoot) =>
        ContentDiscovery.Find(contentRoot, "rules/skills").Files
            .Select(file => JsonDocument.Parse(File.ReadAllText(file.FullPath)).RootElement)
            .ToList();

    [Fact]
    public void ContentFormulaFields_AllReachTheirSlots()
    {
        var contentRoot = Path.Combine(RealWorld.RepositoryRoot, "content");
        var slots = AllSlots(contentRoot)
            .Where(slot => !string.IsNullOrWhiteSpace(slot.Formula))
            .Select(slot => slot.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var spells = ContentSpells(contentRoot);
        var skills = ContentSkills(contentRoot);

        var missing = new List<string>();
        // A spell names a formula by the field as its file writes it; a skill by the field alone
        foreach (var (entry, mechanicsAt) in skills.Select(skill => (skill, "")).Concat(spells.Select(spell => (spell, "mechanics."))))
        {
            var name = entry.GetProperty("name").GetString();
            // A spell's effects are in one list, and a skill's in two
            foreach (var list in new[] { "effects", "onHit", "onMiss" })
            {
                if (entry.TryGetProperty(list, out var effects))
                {
                    missing.AddRange(effects.EnumerateArray()
                        .SelectMany((effect, index) => new[] { "amount", "times" }
                            .Where(field => effect.TryGetProperty(field, out _))
                            .Select(field => $"{name}.{list}[{index}].{field}"))
                        .Where(slotName => !slots.Contains(slotName)));
                }
            }

            if (entry.TryGetProperty("checks", out var checks))
            {
                missing.AddRange(checks.EnumerateArray()
                    .Select((check, index) => (check, index))
                    .Where(check => check.check.TryGetProperty("chance", out _))
                    .Select(check => $"{name}.checks[{check.index}].chance")
                    .Where(slotName => !slots.Contains(slotName)));
            }

            if (entry.TryGetProperty("trigger", out _) && !slots.Contains($"{name}.trigger.chance"))
            {
                missing.Add($"{name}.trigger.chance");
            }

            if (!entry.TryGetProperty("mechanics", out var mechanics) || mechanics.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            missing.AddRange(mechanics.EnumerateObject()
                .Where(field => field.Name.EndsWith("Formula", StringComparison.Ordinal)
                                && field.Value.ValueKind == JsonValueKind.String
                                && !field.Value.GetString()!.StartsWith("NOT_YET", StringComparison.Ordinal))
                .Select(field => $"{name}.{mechanicsAt}{field.Name}")
                .Where(slotName => !slots.Contains(slotName) && !KnownUnusedFormulas.Contains(slotName)));
        }

        Assert.True(missing.Count == 0, "Content formulas that never reach a slot:\n" + string.Join("\n", missing));
    }

    /// <summary>Every skill and spell formula in content/ passes the check (the server refuses to start otherwise).</summary>
    [Fact]
    public void Check_AllContentFormulas_AreValid()
    {
        var slots = AllSlots(Path.Combine(RealWorld.RepositoryRoot, "content")).ToList();

        // 17 since armor and bless write their numbers as numbers, which are no formula (docs/intents/25-armor-and-bless.md)
        Assert.True(slots.Count >= 17, $"expected all skill and spell formula slots, found {slots.Count}");
        Assert.Empty(FormulaChecker.Check(_evaluator, slots));
    }

    private List<FormulaSlot> AllSlots(string contentRoot)
    {
        var affectFiles = ContentLoader.ReadAffects(contentRoot);
        var effects = GameEffects.Catalog(_evaluator, new EffectiveStats(RulesContent.Empty), NoCombat.Here,
            affects: new AffectCatalog(affectFiles.Affects, affectFiles.Written, _evaluator));
        var skillFile = ContentLoader.ReadSkills(contentRoot);
        var skills = new SkillRegistry(
            new SkillMetadataRegistry(skillFile.Skills, skillFile.Catalog), _evaluator, effects);
        var spells = new SpellRegistry(new SpellMetadataRegistry(ContentLoader.LoadSpells(contentRoot)), effects);

        return skills.GetAllActiveSkills().Cast<object>()
            .Concat(skills.GetAllPassiveSkills())
            .Concat(spells.GetAllSpells())
            .OfType<IFormulaSource>()
            .SelectMany(source => source.FormulaSlots)
            .ToList();
    }
}
