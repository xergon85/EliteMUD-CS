using EliteMud.Application.World;
using EliteMud.Server;
using EliteMud.Tests.Skills;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Spells;

/// <summary>
/// The owner's second review of docs/intents/25-armor-and-bless.md: a formula is checked at startup and by --validate
/// with the same limits its field has when it is cast, so one that is wrong at the sample level stops the server there
/// rather than failing in play. Each case is a copy of bless with one formula, in one copy of the content.
/// </summary>
public sealed class FormulaConstraintTests : IDisposable
{
    /// <summary>Spell id, the field, the formula, and the reason it is refused (null: it is accepted).</summary>
    private static readonly (int Id, string Field, string Formula, string? Refused)[] Cases =
    [
        (980, "duration", "return -1", "came to -1, below the least it takes, 0"),
        (981, "duration", "return -0.5", "came to -0.5, below the least it takes, 0"),
        (982, "duration", "return 0/0", "came to NaN, which is no number"),
        (983, "duration", "return 1/0", "came to Infinity, which is no number"),
        (984, "duration", "return 1e12", "came to 1000000000000, beyond the whole numbers the game can count"),
        (985, "duration", "return 0", null),
        (986, "duration", "return 3.7", null),
        (987, "modifier", "return 1e12", "came to 1000000000000, beyond the whole numbers the game can count"),
        (988, "modifier", "return -20", null),
        (989, "modifier", "return -3.7", null)
    ];

    private readonly BuffFixture _fixture = new();
    private readonly string _root = Directory.CreateTempSubdirectory("elitemud-constraints-").FullName;
    private readonly string _content;

    public FormulaConstraintTests()
    {
        var file = SpellTree.Shipped();
        foreach (var (id, field, formula, _) in Cases)
        {
            var duration = field == "duration" ? System.Text.Json.JsonSerializer.Serialize(formula) : "6";
            var modifier = field == "modifier" ? System.Text.Json.JsonSerializer.Serialize(formula) : "2";
            BuffFixture.CopyOfBless(file, id, Name(id), $$"""
                {"kind": "apply_affect", "duration": {{duration}},
                 "modifiers": [{"stat": "hitroll", "modifier": {{modifier}}}]}
                """);
        }

        _content = Path.Combine(_root, "content");
        var real = Path.Combine(RealWorld.RepositoryRoot, "content");
        foreach (var folder in new[] { "rules/classes", "rules/class-families", "meta", "progression", "races" })
        {
            Copy(Path.Combine(real, folder), Path.Combine(_content, folder));
        }

        SkillTree.Shipped().WriteTo(_content);
        file.WriteTo(_content);
        Directory.CreateSymbolicLink(Path.Combine(_root, "zones"), Path.Combine(RealWorld.RepositoryRoot, "zones"));
    }

    public void Dispose()
    {
        _fixture.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>Startup refuses to start, naming each refused formula's path and why, and no accepted one.</summary>
    [Fact]
    public void Startup_RefusesEachFormulaItsFieldWouldRefuse()
    {
        var rules = ServerBootstrap.BuildRules(_content);
        Assert.All(Cases, @case => Assert.NotNull(rules.SpellRegistry.Find(@case.Id.ToString())));

        var error = Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.StopOnBrokenRules(rules));

        Assert.StartsWith($"{Cases.Count(@case => @case.Refused != null)} content formula(s) are broken:", error.Message);
        AssertNamed(error.Message);
    }

    /// <summary>--validate tells the same, one broken formula each, and counts them in its exit code.</summary>
    [Fact]
    public void Validate_TellsEachFormulaItsFieldWouldRefuse()
    {
        var output = new StringWriter();

        var errors = ServerBootstrap.ValidateContent(_content, output);

        var broken = output.ToString().Split('\n').Where(line => line.StartsWith("Error\tBroken formula\t")).ToList();
        Assert.Equal(Cases.Count(@case => @case.Refused != null), broken.Count);
        Assert.True(errors >= broken.Count);
        AssertNamed(string.Join("\n", broken));
    }

    /// <summary>What is accepted is cast as checked: 0 hours, 3.7 hours as 3, −20 and −3.7 as −3.</summary>
    [Theory]
    [InlineData(985, 0, 2)]
    [InlineData(986, 3, 2)]
    [InlineData(988, 6, -20)]
    [InlineData(989, 6, -3)]
    public async Task WhatIsAccepted_IsCastAsChecked(int id, int hours, int hitroll)
    {
        var game = _fixture.Game(ContentLoader.LoadSpells(_content).ToDictionary());
        var hero = _fixture.Player(game, "Hero", 10, id);

        await game.Type(hero, $"cast {id}");

        var affect = Assert.Single(hero.Context.Player.Affects);
        Assert.Equal(hours, affect.DurationHours);
        Assert.Equal([("hitroll", hitroll)], TestAffects.Bonuses(affect));
    }

    /// <summary>Each refused formula by its path, with its reason; each accepted one not at all.</summary>
    private static void AssertNamed(string told)
    {
        foreach (var (id, field, formula, refused) in Cases)
        {
            var path = field == "duration" ? "effects[0].duration" : "effects[0].modifiers[0].modifier";
            var named = $"Formula rules/spells/{Name(id).Replace(' ', '-')}.json, {path} (spell {id} '{Name(id)}') ({formula}) ";
            if (refused is null)
            {
                Assert.DoesNotContain($"'{Name(id)}'", told);
            }
            else
            {
                Assert.Contains(named + refused + ".", told);
            }
        }
    }

    private static string Name(int id) => $"case {id - 979}";

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (var folder in Directory.GetDirectories(from))
        {
            Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
        }
    }
}
