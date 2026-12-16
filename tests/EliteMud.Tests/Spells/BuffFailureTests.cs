using EliteMud.Application.Affects;
using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Spells;

/// <summary>
/// The owner's review of docs/intents/25-armor-and-bless.md: a duration that comes to no number of hours when it is
/// cast, a stat written twice in one effect, and the same stat from two sources.
/// </summary>
public sealed class BuffFailureTests : IDisposable
{
    private const int Blessing = 998;
    private const string Failed = "Something is wrong with that spell, and nothing happens.";

    private readonly BuffFixture _fixture = new();
    private readonly EffectiveStats _stats = new(RulesContent.Empty);

    public void Dispose() => _fixture.Dispose();

    /// <summary>
    /// A duration that comes to less than 0, to no number, or to more hours than the game can count, at the level it
    /// is cast at, is the content's mistake: the caster is told nothing happened and pays nothing, the target keeps
    /// what they had, word for word, the error is logged, and the caster stays connected. Below level 15 it is 3.
    /// </summary>
    [Theory]
    [InlineData("-5", false)]
    [InlineData("-5", true)]
    [InlineData("-0.5", false)]
    [InlineData("-0.5", true)]
    [InlineData("1e12", false)]
    [InlineData("1e12", true)]
    [InlineData("-1e12", true)]
    [InlineData("2147483648", true)]
    [InlineData("1/0", false)]
    [InlineData("-1/0", true)]
    [InlineData("0/0", true)]
    [InlineData("random(level, 10)", false)]
    [InlineData("math.random(1, 2147483647)", false)]
    [InlineData("math.random(1, 2147483647)", true)]
    [InlineData("math.random(level, 10)", true)]
    public async Task ADurationThatIsNoNumberOfHours_ChangesNothing_AndKeepsTheCasterConnected(
        string duration, bool renewing)
    {
        var game = Game($"if level < 15 then return 3 end return {duration}");
        var hero = _fixture.Player(game, "Hero", 10, Blessing);
        var friend = _fixture.Player(game, "Friend", 20, Blessing);
        friend.Context.Player.SetSpell(new SpellId(Blessing), 90);
        await game.Type(hero, "cast 'test blessing'");
        var before = hero.Context.Player.Affects.ToList();
        var had = before.Select(affect => (affect.DurationHours, affect.InvocationLevel, affect.Origin,
            TestAffects.Bonuses(affect))).ToList();
        hero.Lines();
        friend.Lines();
        game.Log.Clear();

        await game.Type(friend, renewing ? "cast 'test blessing' hero" : "cast 'test blessing'");

        Assert.Equal([Failed], friend.Lines());
        Assert.False(friend.Context.Ended.IsCancellationRequested);
        Assert.Equal(100, friend.Context.Player.Mana);
        Assert.Equal(1, friend.Context.Player.WaitState); // a cast's wait, as when concentration is lost
        Assert.Equal(90, friend.Context.Player.GetSpell(new SpellId(Blessing)));
        Assert.Empty(friend.Context.Player.GetAllSpellgainTimes());
        Assert.Empty(friend.Context.Player.Affects);
        Assert.Equal(before, hero.Context.Player.Affects);
        Assert.Equal(had, hero.Context.Player.Affects.Select(affect => (affect.DurationHours,
            affect.InvocationLevel, affect.Origin, TestAffects.Bonuses(affect))));
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.Contains("test blessing", error.Message);
        Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Contains("test blessing.effects[0].duration", error.Exception!.Message);

        friend.Context.Player.WaitState = 0;
        await game.Type(friend, "cast 'bless'");
        Assert.Equal(["Sorry, you can't do that."], friend.Lines());
    }

    /// <summary>
    /// A modifier that comes to no number or beyond a whole number at the level it is cast at fails the same way:
    /// nothing paid, nothing given. A negative modifier is a modifier, and a fraction is made whole toward 0.
    /// </summary>
    [Theory]
    [InlineData("return 1 / (level - 20)", null)]
    [InlineData("return 0 / (level - 20)", null)]
    [InlineData("return 1e12", null)]
    [InlineData("return -1e12", null)]
    [InlineData("return -2", -2)]
    [InlineData("return -3.7", -3)]
    public async Task AModifierThatIsNoWholeNumber_ChangesNothing(string modifier, int? given)
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, Blessing, "test blessing", $$"""
            {"kind": "apply_affect", "duration": 6,
             "modifiers": [{"stat": "hitroll", "modifier": {{System.Text.Json.JsonSerializer.Serialize(modifier)}}}]}
            """);
        var game = _fixture.Game(_fixture.Spells(file));
        var friend = _fixture.Player(game, "Friend", 20, Blessing);

        await game.Type(friend, "cast 'test blessing'");

        Assert.False(friend.Context.Ended.IsCancellationRequested);
        if (given is { } amount)
        {
            Assert.Equal([("hitroll", amount)], TestAffects.Bonuses(Assert.Single(friend.Context.Player.Affects)));
            return;
        }

        Assert.Equal([Failed], friend.Lines());
        Assert.Equal(100, friend.Context.Player.Mana);
        Assert.Empty(friend.Context.Player.Affects);
        Assert.Contains("test blessing.effects[0].modifiers[0].modifier", Assert.Single(game.Log.GetSnapshot(),
            record => record.Level == LogLevel.Error).Exception!.Message);
    }

    /// <summary>A prepared effect applies once: a second time would give its one roll, or its one affect, again.</summary>
    [Fact]
    public void APreparedEffect_AppliesOnce()
    {
        var game = _fixture.Game(_fixture.Spells(Copy("return 6")));
        var hero = _fixture.Player(game, "Hero", 10, Blessing);
        var spell = game.Service<SpellRegistry>().Find("test blessing")!;
        var prepared = spell.Effect!.Prepare(new EffectUse(spell, hero.Context.Player, hero.Context.Player, 10));

        prepared.Apply();

        Assert.Equal("This effect was applied already; prepare it again for another use.",
            Assert.Throws<InvalidOperationException>(() => prepared.Apply()).Message);
        Assert.Equal(6, Assert.Single(hero.Context.Player.Affects).DurationHours);
    }

    /// <summary>A positive fraction is its whole hours, as a formula's number always was: 3.7 is 3.</summary>
    [Fact]
    public async Task APositiveFraction_IsItsWholeHours()
    {
        var game = Game("return 3.7");
        var hero = _fixture.Player(game, "Hero", 10, Blessing);

        await game.Type(hero, "cast 'test blessing'");

        Assert.Equal(3, Assert.Single(hero.Context.Player.Affects).DurationHours);
    }

    /// <summary>A random duration rolls once per cast, the check before it is given included.</summary>
    [Fact]
    public async Task ARandomDuration_RollsOnce()
    {
        var dice = new CountingRandom(7);
        var game = _fixture.Game(_fixture.Spells(Copy("return random(1, 20)")), dice);
        var hero = _fixture.Player(game, "Hero", 10, Blessing);

        await game.Type(hero, "cast 'test blessing'");

        Assert.Equal(7, Assert.Single(hero.Context.Player.Affects).DurationHours);
        Assert.Equal(1, dice.Rolls(1, 21));
    }

    /// <summary>
    /// A stat written twice in one effect leaves the spell out, at the second one: a save of its level-less bonuses
    /// couldn't tell them apart.
    /// </summary>
    [Theory]
    [InlineData("""[{"stat": "armor_class", "modifier": -10}, {"stat": "armor_class", "modifier": "return -level"}]""", 1)]
    [InlineData("""[{"stat": "hitroll", "modifier": 1}, {"stat": "damroll", "modifier": 1}, {"stat": "hitroll", "modifier": 2}]""", 2)]
    public async Task AStatWrittenTwice_LeavesTheSpellOut(string modifiers, int second)
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, Blessing, "test blessing",
            $$"""{"kind": "apply_affect", "duration": 6, "modifiers": {{modifiers}}}""");
        var game = _fixture.Game(_fixture.Spells(file), admin: true);
        var hero = _fixture.Player(game, "Hero", 10, Blessing);

        await game.Type(hero, "cast 'test blessing'");

        Assert.Equal(["Sim Sala Bim Bam Bom???"], hero.Lines());
        Assert.Empty(hero.Context.Player.Affects);
        Assert.Equal(
            $"Spell 998 'test blessing' can't be cast: effects[0].modifiers[{second}].stat (apply_affect) is " +
            $"'{(second == 1 ? "armor_class" : "hitroll")}' a second time; an effect changes each stat once. " +
            "Neither cast nor setspell offers it.",
            Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Warning).Message);
    }

    /// <summary>Two spells that change the same stat both count: armor's −20 and a copy's −10 make −30.</summary>
    [Fact]
    public async Task TheSameStat_FromTwoSpells_Stacks()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, Blessing, "test blessing",
            """{"kind": "apply_affect", "duration": 6, "modifiers": [{"stat": "armor_class", "modifier": -10}]}""");
        var game = _fixture.Game(_fixture.Spells(file));
        var hero = _fixture.Player(game, "Hero", 10, 1, Blessing);

        await game.Type(hero, "cast 'armor'");
        hero.Context.Player.WaitState = 0;
        await game.Type(hero, "cast 'test blessing'");

        Assert.Equal(2, hero.Context.Player.Affects.Count);
        Assert.Equal(-30, _stats.Breakdown<ArmorClass>(hero.Context.Player).Affects);
    }

    private TestGame Game(string duration) => _fixture.Game(_fixture.Spells(Copy(duration)));

    /// <summary>A copy of bless whose duration is this formula, giving +2 hitroll.</summary>
    private static System.Text.Json.Nodes.JsonObject Copy(string duration)
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, Blessing, "test blessing", $$"""
            {"kind": "apply_affect", "duration": {{System.Text.Json.JsonSerializer.Serialize(duration)}},
             "modifiers": [{"stat": "hitroll", "modifier": 2}]}
            """);
        return file;
    }

    /// <summary>Rolls one value and counts the rolls by their bounds.</summary>
    private sealed class CountingRandom(int value) : Random
    {
        private readonly List<(int, int)> _rolls = [];

        public int Rolls(int min, int max) => _rolls.Count(roll => roll == (min, max));

        public override int Next(int minValue, int maxValue)
        {
            _rolls.Add((minValue, maxValue));
            return Math.Clamp(value, minValue, maxValue - 1);
        }

        public override int Next(int maxValue) => Math.Clamp(value, 0, maxValue - 1);
    }
}
