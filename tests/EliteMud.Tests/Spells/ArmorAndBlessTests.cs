using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Combat;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Spells;

/// <summary>
/// Armor and bless are content: one apply_affect effect each (docs/intents/25-armor-and-bless.md). What they give, what
/// they cost and what they say, how a recast renews them, and their formulas.
/// </summary>
public sealed class ArmorAndBlessTests : IDisposable
{
    private const int Armor = 1;
    private const int Bless = 3;

    private readonly BuffFixture _fixture = new();
    private readonly EffectiveStats _stats = new(RulesContent.Empty);

    public void Dispose() => _fixture.Dispose();

    // ===== Scenario 2: fresh application and expiry =====

    /// <summary>
    /// Cast on oneself, on another player and on a mob: the same bonuses and the same cost each time, the recipient's
    /// line to the recipient only, and the magic words to the others; nobody else hears more.
    /// </summary>
    [Theory]
    [InlineData(Armor, "armor", 12, "You feel someone protecting you.")]
    [InlineData(Bless, "bless", 8, "You feel righteous.")]
    public async Task AFreshCast_GivesTheSameBonuses_ToSelfAPlayerAndAMob(int id, string name, int mana, string felt)
    {
        var game = _fixture.Game();
        var caster = _fixture.Player(game, "Caster", 10, id);
        var ally = _fixture.Player(game, "Ally");
        var onlooker = _fixture.Player(game, "Onlooker");
        var guard = _fixture.Guard();
        var heard = BuffFixture.Heard("Caster", name);

        foreach (var (target, told) in new[] { ("", felt), (" ally", "You cast $t on Ally."), (" guard", "You cast $t on a guard.") })
        {
            caster.Context.Player.Mana = 100;
            caster.Context.Player.WaitState = 0;

            await game.Type(caster, $"cast '{name}'{target}");

            Assert.Equal([told.Replace("$t", name)], caster.Lines());
            Assert.Equal(target == " ally" ? [heard, felt] : [heard], ally.Lines());
            Assert.Equal([heard], onlooker.Lines());
            Assert.Equal((100 - mana, 1), (caster.Context.Player.Mana, caster.Context.Player.WaitState));
        }

        foreach (ICombatant recipient in new ICombatant[] { caster.Context.Player, ally.Context.Player, guard })
        {
            var affect = Assert.Single(recipient.Affects);
            Assert.Equal(AffectSource.Spell(new SpellId(id)), affect.Source);
            Assert.Equal(id == Armor ? 24 : 6, affect.DurationHours);
            Assert.Equal(
                id == Armor ? [("armor_class", -20)] : [("hitroll", 2), ("saving_magic", 5)],
                TestAffects.Bonuses(affect));
            Assert.Equal(id == Armor ? (-20, 0, 0) : (0, 2, 5), (_stats.Breakdown<ArmorClass>(recipient).Affects,
                _stats.Breakdown<Hitroll>(recipient).Affects, _stats.Breakdown<SavingMagic>(recipient).Affects));
        }
    }

    /// <summary>
    /// Armor lasts 25 ticks and bless 7, as 24 and 6 hours with 0 the last, and each ends with one line to the one it
    /// was on: armor's one of its three legacy endings, chosen when it is told; a mob's ends without a word.
    /// </summary>
    [Theory]
    [InlineData(0, "You feel less protected.")]
    [InlineData(1, "You feel little exposed.")]
    [InlineData(2, "You feel less armored.")]
    public async Task ArmorAndBless_LastTheirTicks_AndEndWithOneLine(int dice, string armorEnds)
    {
        var game = _fixture.Game(random: new SettableRandom(dice));
        var hero = _fixture.Player(game, "Hero", 10, Armor, Bless);
        var onlooker = _fixture.Player(game, "Onlooker");
        var guard = _fixture.Guard();
        foreach (var line in new[] { "cast 'armor'", "cast 'bless'", "cast 'armor' guard", "cast 'bless' guard" })
        {
            hero.Context.Player.WaitState = 0;
            await game.Type(hero, line);
        }

        hero.Lines();
        onlooker.Lines();
        var ended = new List<(int Tick, string Line)>();
        for (var tick = 1; tick <= 26; tick++)
        {
            game.Regenerate();
            ended.AddRange(hero.Lines().Select(line => (tick, line)));
            Assert.Equal(tick < 7 ? 2 : tick < 25 ? 1 : 0, hero.Context.Player.Affects.Count);
            Assert.Equal(hero.Context.Player.Affects.Count, guard.Affects.Count);
        }

        Assert.Equal([(7, "You feel less righteous."), (25, armorEnds)], ended);
        Assert.Empty(onlooker.Lines());
    }

    /// <summary>
    /// A copy of armor whose recipient and room lines hold choices: each viewer gets one, and nobody a brace.
    /// </summary>
    [Fact]
    public async Task AnApplicationLine_WithAChoice_IsOneOfItsChoices()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, Armor)["effects"]![0]!["messages"] = JsonNode.Parse(
            """{"recipient": "You feel {warded^shielded}.", "room": "$n is {wrapped^wreathed} in light."}""");
        var game = _fixture.Game(_fixture.Spells(file), new SettableRandom(1));
        var caster = _fixture.Player(game, "Caster", 10, Armor);
        var onlooker = _fixture.Player(game, "Onlooker");

        await game.Type(caster, "cast 'armor'");

        Assert.Equal(["You feel shielded."], caster.Lines());
        Assert.Equal(["Caster mumbles the formula, 'armor'", "Caster is wreathed in light."], onlooker.Lines());
    }

    /// <summary>
    /// $N is the one it lands on in every line, a cast on oneself and the wear-off included: "you" to them, as act()
    /// says it, and their name to the others.
    /// </summary>
    [Fact]
    public async Task TheTarget_IsNamedInEveryLine()
    {
        var file = BuffFixture.SpellsFile();
        var armor = BuffFixture.Spell(file, Armor)["effects"]![0]!;
        armor["duration"] = 0;
        armor["messages"] = JsonNode.Parse(
            """{"recipient": "A ward wraps around $N.", "room": "A ward wraps around $N.", "wearOff": "The ward around $N fades."}""");
        var game = _fixture.Game(_fixture.Spells(file));
        var caster = _fixture.Player(game, "Caster", 10, Armor);
        var onlooker = _fixture.Player(game, "Onlooker");

        await game.Type(caster, "cast 'armor'");
        game.Regenerate();

        Assert.Equal(["A ward wraps around you.", "The ward around you fades."], caster.Lines());
        Assert.Equal([BuffFixture.Heard("Caster", "armor"), "A ward wraps around Caster."], onlooker.Lines());
    }

    // ===== Scenario 3: renew once =====

    /// <summary>
    /// A recast on a buff that is on averages its time left and a fresh one's once, rounding down, for every bonus;
    /// the bonuses are the fresh ones, never added up.
    /// </summary>
    [Theory]
    [InlineData(Armor, 2, 13)]
    [InlineData(Bless, 2, 4)]
    [InlineData(Bless, 1, 3)]
    [InlineData(Bless, 0, 3)]
    [InlineData(Bless, 6, 6)]
    public async Task ARecast_RenewsTheTimeLeftOnce(int id, int left, int renewed)
    {
        var game = _fixture.Game();
        var hero = _fixture.Player(game, "Hero", 10, id);
        var player = hero.Context.Player;
        await game.Type(hero, $"cast {id}");
        player.Affects[0].DurationHours = left;
        player.WaitState = 0;

        await game.Type(hero, $"cast {id}");

        var affect = Assert.Single(player.Affects);
        Assert.Equal(renewed, affect.DurationHours);
        Assert.Equal(id == Armor ? [("armor_class", -20)] : [("hitroll", 2), ("saving_magic", 5)],
            TestAffects.Bonuses(affect));
    }

    /// <summary>
    /// With bless's bonuses either way round: hitroll 1, a +3 ring, armor and bless. Two ticks later a level 20 friend
    /// renews bless, 4 to 5, with the friend's level and both bonuses; armor and the ring are as they were. Then a cast
    /// that fails changes nothing.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARenewalFromSomeoneElse_KeepsTheOtherSources_AndAFailedCastChangesNothing(bool reversed)
    {
        var file = BuffFixture.SpellsFile();
        if (reversed)
        {
            var modifiers = BuffFixture.Spell(file, Bless)["effects"]![0]!["modifiers"]!.AsArray();
            var hitroll = modifiers[0]!;
            modifiers.RemoveAt(0);
            modifiers.Add(hitroll);
        }

        var game = _fixture.Game(_fixture.Spells(file));
        var hero = _fixture.Player(game, "Hero", 10, Armor, Bless);
        var player = hero.Context.Player;
        player.Hitroll = 1;
        player.Equip(_fixture.World.CreateObjectInstance(BuffFixture.Ring)!, EquipmentSlot.FingerRight);
        await game.Type(hero, "cast 'armor'");
        player.WaitState = 0;
        await game.Type(hero, "cast 'bless'");
        game.Regenerate();
        game.Regenerate();
        Assert.Equal([22, 4], player.Affects.Select(affect => affect.DurationHours));
        var friend = _fixture.Player(game, "Friend", 20, Bless);

        await game.Type(friend, "cast 'bless' hero");

        var bless = player.Affects[1];
        Assert.Equal([TestAffects.ArmorSource, TestAffects.BlessSource], player.Affects.Select(affect => affect.Source));
        Assert.Equal([22, 5], player.Affects.Select(affect => affect.DurationHours));
        Assert.Equal((20, AffectOrigin.Cast(new SpellId(Bless))), (bless.InvocationLevel, bless.Origin));
        Assert.Equal((3, 2, 6), (_stats.Breakdown<Hitroll>(player).Gear, _stats.Breakdown<Hitroll>(player).Affects,
            _stats.Read<Hitroll>(player).Value));
        Assert.Equal((5, -20), (_stats.Breakdown<SavingMagic>(player).Affects,
            _stats.Breakdown<ArmorClass>(player).Affects));

        friend.Context.Player.SetSpell(new SpellId(Bless), 10); // the dice are 50: lost concentration
        friend.Context.Player.WaitState = 0;
        friend.Lines();
        await game.Type(friend, "cast 'bless' hero");

        Assert.Equal(["You lost your concentration!"], friend.Lines());
        Assert.Same(bless, player.Affects[1]);
        Assert.Equal([22, 5], player.Affects.Select(affect => affect.DurationHours));
        Assert.Equal(20, bless.InvocationLevel);
    }

    // ===== Scenario 4: formulas =====

    /// <summary>
    /// A copy of bless with a duration and a bonus by level: cast at 20, 14 hours and +3. Saved and restored on a level
    /// 10 character, +3 still, from the level it was cast at, with the time it had.
    /// </summary>
    [Fact]
    public async Task FormulasByLevel_AreWorkedOutAtTheCastersLevel_AndRestoredAtIt()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, 998, "test blessing", """
            {"kind": "apply_affect", "duration": "return 4 + div(level, 2)",
             "modifiers": [{"stat": "hitroll", "modifier": "return 1 + div(level, 10)"}]}
            """);
        var spells = _fixture.Spells(file);
        var game = _fixture.Game(spells);
        var caster = _fixture.Player(game, "Caster", 20, 998);

        await game.Type(caster, "cast 'test blessing'");

        var affect = Assert.Single(caster.Context.Player.Affects);
        Assert.Equal((14, 20), (affect.DurationHours, affect.InvocationLevel));
        Assert.Equal(3, _stats.Breakdown<Hitroll>(caster.Context.Player).Affects);
        affect.DurationHours = 9;
        var character = BuffFixture.Character(null);
        CharacterMapper.UpdateCharacterFromPlayerState(character, caster.Context.Player);
        character.Level = 10;

        var restored = CharacterMapper.ToPlayerState(character, 9, _fixture.World,
            AffectDefinitions.Of(game.Service<SpellRegistry>()), new FakeLogger());

        Assert.Equal(10, restored.Level);
        Assert.Equal((9, 20), (restored.Affects[0].DurationHours, restored.Affects[0].InvocationLevel));
        Assert.Equal(3, _stats.Breakdown<Hitroll>(restored).Affects);
    }

    /// <summary>A random duration rolls once when the buff is given, once when it is renewed, and never on restore.</summary>
    [Fact]
    public async Task ARandomDuration_RollsOncePerCast_AndNeverOnRestore()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, 998, "test blessing", """
            {"kind": "apply_affect", "duration": "return random(1, 20)", "modifiers": [{"stat": "hitroll", "modifier": 2}]}
            """);
        var dice = new CountingRandom(10);
        var game = _fixture.Game(_fixture.Spells(file), dice);
        var caster = _fixture.Player(game, "Caster", 10, 998);

        await game.Type(caster, "cast 998");
        Assert.Equal(1, dice.Rolls(1, 21));
        Assert.Equal(10, caster.Context.Player.Affects[0].DurationHours);

        caster.Context.Player.Affects[0].DurationHours = 4;
        caster.Context.Player.WaitState = 0;
        await game.Type(caster, "cast 998");
        Assert.Equal(2, dice.Rolls(1, 21));
        Assert.Equal(7, caster.Context.Player.Affects[0].DurationHours);

        var character = BuffFixture.Character(null);
        CharacterMapper.UpdateCharacterFromPlayerState(character, caster.Context.Player);
        var restored = CharacterMapper.ToPlayerState(character, 9, _fixture.World,
            AffectDefinitions.Of(game.Service<SpellRegistry>()), new FakeLogger());

        Assert.Equal(7, restored.Affects[0].DurationHours);
        Assert.Equal(2, dice.Rolls(1, 21));
    }

    /// <summary>A bonus that rolls above level 10 is refused by the check startup and --validate run, at its path.</summary>
    [Fact]
    public void ARandomBonus_FailsTheCheck_AtItsPath()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, 998, "test blessing", """
            {"kind": "apply_affect", "duration": 6,
             "modifiers": [{"stat": "hitroll", "modifier": "if level > 10 then return random(1, 6) end return 2"}]}
            """);
        var rules = ServerBootstrap.BuildRules(_fixture.Folder(file, skills: true));

        var error = Assert.Single(ServerBootstrap.CheckFormulas(rules.Formulas, rules.SkillRegistry,
            rules.SpellRegistry, RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules));

        Assert.Contains("formula test blessing.effects[0].modifiers[0].modifier (", error);
        Assert.Contains("uses random, which it can't", error);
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
