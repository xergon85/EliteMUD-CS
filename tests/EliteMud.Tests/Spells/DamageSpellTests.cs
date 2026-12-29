using System.Text.Json;
using System.Text.Json.Nodes;
using EliteMud.Application.Combat.DamageSteps;
using EliteMud.Application.Commands;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Spells;

/// <summary>
/// docs/intents/28-content-driven-damage.md: damage spells made in the content alone, as players and builders meet
/// them. Mind jab and gravity focus are the content's own files; the rest are copies only the tests have.
/// </summary>
public sealed class DamageSpellTests : IDisposable
{
    private const string Broken = "Something is wrong with that spell, and nothing happens.";
    private const string Unknown = "Sim Sala Bim Bam Bom???";
    private const int MindJab = 79;
    private const int GravityFocus = 90;
    private const int TestBolt = 991;

    private readonly BuffFixture _fixture = new();
    private readonly SpellContent _content = new();

    public void Dispose()
    {
        _fixture.Dispose();
        _content.Dispose();
    }

    // ===== Scenario 1: nine spells through one catalog =====

    /// <summary>The content's nine spells are cast, and the start of a name still finds the lowest number.</summary>
    [Theory]
    [InlineData("m", 32)]
    [InlineData("mi", MindJab)]
    [InlineData("mind jab", MindJab)]
    [InlineData("g", GravityFocus)]
    [InlineData("79", MindJab)]
    [InlineData("90", GravityFocus)]
    public void NineSpells_AreFound_ByNumberAndName(string typed, int id)
    {
        var spells = _fixture.Game().Service<SpellRegistry>();

        Assert.Equal([1, 3, 5, 15, 16, 30, 32, MindJab, GravityFocus], spells.GetAllSpells().Select(spell => spell.Id.Value));
        Assert.Equal(id, spells.Find(typed)?.Id.Value);
    }

    /// <summary>The new spells, granted and cast by name and by number, with no code of their own.</summary>
    [Theory]
    [InlineData("skillset me 'mind jab' 95", "cast 'mind jab' guard", 1000 - 28, 100 - 6)]
    [InlineData("skillset me 79 95", "cast 79 guard", 1000 - 28, 100 - 6)]
    [InlineData("skillset me 'gravity focus' 85", "cast 'gravity focus' guard", 1000 - 200, 0)]
    [InlineData("skillset me 90 85", "cast 90 guard", 1000 - 200, 0)]
    public async Task ANewSpell_IsGrantedAndCast(string grant, string cast, int hitPoints, int mana)
    {
        var game = _fixture.Game(random: new ScriptedDice(), admin: true);
        var hero = _fixture.Player(game, "Hero");
        hero.Context.Player.Mana = hero.Context.Player.MaxMana = (short)(cast.Contains('g') && mana == 0 ? 200 : 100);
        var guard = _fixture.Guard();

        await game.Type(hero, grant);
        await game.Type(hero, cast);

        Assert.Equal((hitPoints, mana), (guard.HitPoints, hero.Context.Player.Mana));
    }

    /// <summary>A mob casts it as a player does: the same damage, the same messages, and the fight.</summary>
    [Fact]
    public async Task APlayerAndAMob_CastItTheSameWay()
    {
        var game = _fixture.Game(random: new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 10, MindJab);
        var player = hero.Context.Player;
        player.HitPoints = player.MaxHitPoints = 500;
        var guard = _fixture.Guard(level: 10);

        await game.Type(hero, "cast 'mind jab' guard");
        Assert.Equal(["Your mind jab hits a guard! [28]"], hero.Lines().Take(1));
        game.Run<CastCommand>(guard, "'mind jab' hero");

        Assert.Contains("A guard casts mind jab at you! [28]", hero.Lines());
        Assert.Equal((1000 - 28, 500 - 28), (guard.HitPoints, player.HitPoints));
        Assert.Equal((player, guard), (guard.Fighting, player.Fighting));
    }

    /// <summary>The classes that learn them, as legacy's tables have it (spellconst.c:267, 278, 396, 407, 526, 537).</summary>
    [Theory]
    [InlineData(MindJab, 6, Position.Fighting, "psionicist 1 95 3")]
    [InlineData(GravityFocus, 200, Position.Standing,
        "illusionist 95 95 1, magic-user 90 85 2, psionicist 85 75 1, wizard 85 95 2")]
    public void TheNewSpells_HaveLegacysNumbers(int id, int mana, Position position, string classes)
    {
        var rules = SpellContent.Check(_content.Folder(SpellTree.Shipped()), []);
        var spell = rules.Spells.Get(new SpellId(id))!;

        Assert.Equal((mana, position, 1, "SingleEnemy"),
            (spell.ManaCost, spell.MinimumPosition, spell.WaitStateRounds, spell.TargetType));
        AbilityId ability = new SpellId(id);
        Assert.Equal(classes, string.Join(", ", rules.Rules.Classes.Values
            .OrderBy(learner => learner.Id, StringComparer.Ordinal)
            .SelectMany(learner => learner.Training.Where(taught => taught.Ability.Equals(ability))
                .Select(taught => $"{learner.Id} {taught.MinLevel} {taught.MaxProficiency} {taught.PracticeFactor}"))));
    }

    /// <summary>
    /// A copy with a fresh id, in a folder of its own, with the save no spell of the game uses: nothing but its file.
    /// </summary>
    [Fact]
    public async Task ACopyWithAFreshId_AndAPoisonSave_IsItsFileAlone()
    {
        var spells = SpellTree.Shipped();
        Bolt(spells, "9", "saving_poison");
        spells.Move(TestBolt, "wards/poison/test-bolt.json");
        var content = _content.Folder(spells);
        SpellContent.Check(content, []);
        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary(), new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 10, TestBolt);

        await game.Type(hero, "cast 'test bolt' " + Named(_fixture.Guard(saves: new MobSaves(Poison: 100))));
        Assert.Equal("Your test bolt hits a guard! [4]", hero.Lines()[0]);
    }

    // ===== Scenario 2: mind jab =====

    /// <summary>
    /// Three six-sided dice, showing 1, 2 and 4, and the caster's level, at most 20 (magic.c:268); a mental save halves
    /// it, rounding down, and no other save does.
    /// </summary>
    [Theory]
    [InlineData(19, "", 26)]
    [InlineData(20, "", 27)]
    [InlineData(21, "", 27)]
    [InlineData(20, "mental", 13)]
    [InlineData(20, "magic physical poison", 27)]
    public async Task MindJab_IsThreeDiceAndALevel_AndAMentalSaveHalvesIt(byte level, string saves, int damage)
    {
        var dice = new ScriptedDice().Then(1, 6, 1, 2, 4);
        var game = _fixture.Game(random: dice);
        var hero = _fixture.Player(game, "Hero", level, MindJab);
        var onlooker = _fixture.Player(game, "Onlooker");
        var guard = _fixture.Guard(saves: Saves(saves));
        hero.Context.Player.Fighting = guard;
        hero.Context.Player.Position = Position.Fighting;
        dice.Forget();

        await game.Type(hero, "cast 'mind jab'"); // at whoever they are fighting

        Assert.Equal($"Your mind jab hits a guard! [{damage}]", hero.Lines()[0]);
        Assert.Equal($"Hero casts mind jab at a guard! [{damage}]", onlooker.Lines()[^1]);
        Assert.Equal(1000 - damage, guard.HitPoints);
        Assert.Equal(3, dice.Rolls(1, 6));
        Assert.Equal(2, dice.Rolls(1, 100)); // magic resistance, then the save
        Assert.Equal((100 - 6, 1), (hero.Context.Player.Mana, hero.Context.Player.WaitState));
    }

    // ===== Scenario 3: gravity focus =====

    /// <summary>1d100 + 100 (magic.c:264), whatever the victim's saves: only its dice and magic resistance are rolled.</summary>
    [Theory]
    [InlineData(1, 101)]
    [InlineData(100, 200)]
    public async Task GravityFocus_CannotBeSavedAgainst(int die, int damage)
    {
        var dice = new ScriptedDice().Then(1, 100, die, 1);
        var game = _fixture.Game(random: dice);
        var hero = Focuser(game, 200);
        var guard = _fixture.Guard(saves: Saves("physical mental magic poison"));
        dice.Forget();

        await game.Type(hero, "cast 'gravity focus' guard");

        Assert.Equal($"Your gravity focus hits a guard! [{damage}]", hero.Lines()[0]);
        Assert.Equal(1000 - damage, guard.HitPoints);
        Assert.Equal(2, dice.Rolls(1, 100)); // the damage, then magic resistance, and no save
        Assert.Equal((0, 1), (hero.Context.Player.Mana, hero.Context.Player.WaitState));
        Assert.Same(hero.Context.Player, guard.Fighting);
    }

    /// <summary>Too little mana, a fight, or nobody named: told why, and nothing is spent or rolled.</summary>
    [Theory]
    [InlineData(199, false, "cast 'gravity focus' guard", "You can't summon enough energy to cast the spell.")]
    [InlineData(200, true, "cast 'gravity focus' guard", "Impossible!  You can't concentrate enough!")]
    [InlineData(200, true, "cast 'gravity focus'", "Impossible!  You can't concentrate enough!")]
    [InlineData(200, false, "cast 'gravity focus'", "Who should the spell be cast upon?")]
    public async Task GravityFocus_Refused_CostsNothing(int mana, bool fighting, string line, string why)
    {
        var dice = new ScriptedDice();
        var game = _fixture.Game(random: dice);
        var hero = Focuser(game, mana);
        var guard = _fixture.Guard();
        if (fighting)
        {
            hero.Context.Player.Fighting = guard;
            hero.Context.Player.Position = Position.Fighting;
        }

        dice.Forget();
        await game.Type(hero, line);

        Assert.Equal([why], hero.Lines());
        Assert.Equal((mana, 0, 1000), (hero.Context.Player.Mana, hero.Context.Player.WaitState, guard.HitPoints));
        Assert.Equal((0, 0), (dice.Rolls(1, 101), dice.Rolls(1, 100)));
    }

    /// <summary>Magic resistance stops it: paid for and told to everyone, with no damage, no save and no fight.</summary>
    [Fact]
    public async Task GravityFocus_Resisted_IsPaidFor_WithoutAFight()
    {
        var dice = new ScriptedDice().Then(1, 100, 50, 84); // the damage, then magic resistance
        var game = _fixture.Game(random: dice);
        var hero = Focuser(game, 200);
        var onlooker = _fixture.Player(game, "Onlooker");
        var guard = _fixture.Guard(saves: new MobSaves(MagicResistance: 100));
        dice.Forget();

        await game.Type(hero, "cast 'gravity focus' guard");

        Assert.Equal("Your magic fails to affect a guard.", hero.Lines()[0]);
        Assert.Equal("Hero's spell fails to affect a guard.", onlooker.Lines()[^1]);
        Assert.Equal((0, 1), (hero.Context.Player.Mana, hero.Context.Player.WaitState));
        Assert.Equal(1000, guard.HitPoints);
        Assert.Equal((null, null), (hero.Context.Player.Fighting, guard.Fighting));
        Assert.Equal(2, dice.Rolls(1, 100));
    }

    // ===== Scenario 4: permission and combat =====

    /// <summary>A target the attack rules protect: refused before anything is spent or rolled.</summary>
    [Theory]
    [InlineData("rival", "Player killing is not allowed.")]
    [InlineData("hero", "Aren't we funny today...")]
    public async Task AProtectedTarget_IsRefused_BeforeAnythingIsSpentOrRolled(string target, string why)
    {
        var dice = new ScriptedDice();
        var game = _fixture.Game(random: dice);
        var hero = _fixture.Player(game, "Hero", 10, MindJab);
        var rival = _fixture.Player(game, "Rival");
        dice.Forget();

        await game.Type(hero, $"cast 'mind jab' {target}");

        Assert.Equal([why], hero.Lines());
        Assert.Empty(rival.Lines());
        Assert.Equal((100, 0), (hero.Context.Player.Mana, hero.Context.Player.WaitState));
        Assert.Equal((0, 0, 0), (dice.Rolls(1, 101), dice.Rolls(1, 100), dice.Rolls(1, 6)));
    }

    /// <summary>1 damage, saved against, is 0, which still starts the fight; a resisted spell doesn't.</summary>
    [Theory]
    [InlineData(false, "Your test bolt hits a guard! [0]")]
    [InlineData(true, "Your magic fails to affect a guard.")]
    public async Task AHitSavedDownTo0_StillStartsTheFight_AndAResistedOneDoesnt(bool resisted, string told)
    {
        var dice = new ScriptedDice().Then(1, 100, 1);
        var game = Game("1", "saving_mental", dice);
        var hero = _fixture.Player(game, "Hero", 10, TestBolt);
        var guard = _fixture.Guard(saves: new MobSaves(Mental: 100, MagicResistance: resisted ? 100 : 0));

        await game.Type(hero, "cast 'test bolt' guard");

        Assert.Equal(told, hero.Lines()[0]);
        Assert.Equal(1000, guard.HitPoints);
        Assert.Equal(resisted ? null : guard, hero.Context.Player.Fighting);
        Assert.Equal(resisted ? null : hero.Context.Player, guard.Fighting);
    }

    /// <summary>
    /// Damage that names no resistance and no save meets neither: the guard would resist and save against anything, and
    /// nothing is rolled for it (docs/intents/60-kick-and-bash-from-files.md).
    /// </summary>
    [Fact]
    public async Task DamageThatNamesNeither_IsNeverResistedOrSavedAgainst()
    {
        var spells = SpellTree.Shipped();
        Bolt(spells, "5", "none")["effects"] = JsonNode.Parse("""[{"kind": "damage", "amount": 5}]""");
        var dice = new ScriptedDice().Then(1, 100, 1, 1);
        var game = _fixture.Game(_fixture.Spells(spells), dice);
        var hero = _fixture.Player(game, "Hero", 10, TestBolt);
        var guard = _fixture.Guard(saves: new MobSaves(100, 100, 100, 100, 100));
        dice.Forget();

        await game.Type(hero, "cast 'test bolt' guard");

        Assert.Equal("Your test bolt hits a guard! [5]", hero.Lines()[0]);
        Assert.Equal((995, 0), (guard.HitPoints, dice.Rolls(1, 100)));
    }

    // ===== Scenario 5: invalid declarations =====

    /// <summary>
    /// Damage whose save, resistance or fall isn't one, at its place in its file: never taken for none. The spell is out,
    /// and the nine are cast.
    /// </summary>
    [Theory]
    [InlineData("""{"kind": "damage", "amount": 5, "resistedBy": "magic_resistance"}""", "effects[0].resistedBy", "effects[0].resistedBy (damage) is 'magic_resistance'; it takes one of: magic, none")]
    [InlineData("""{"kind": "damage", "amount": 5, "resistedBy": true}""", "effects[0].resistedBy", "effects[0].resistedBy (damage) is true; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "fallsTo": "Standing"}""", "effects[0].fallsTo", "effects[0].fallsTo (damage) is 'Standing'; it takes one of: ")]
    [InlineData("""{"kind": "damage", "amount": 5, "fallsTo": 6}""", "effects[0].fallsTo", "effects[0].fallsTo (damage) is 6; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": ""}""", "effects[0].save", "effects[0].save (damage) is '', which is no stat; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": " "}""", "effects[0].save", "effects[0].save (damage) is ' ', which is no stat; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": 2}""", "effects[0].save", "effects[0].save (damage) is 2; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": false}""", "effects[0].save", "effects[0].save (damage) is false; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": ["none"]}""", "effects[0].save", "effects[0].save (damage) is a list; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": {"stat": "none"}}""", "effects[0].save", "effects[0].save (damage) is an object; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": "None"}""", "effects[0].save", "effects[0].save (damage) is 'None', which is no stat; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": "saving_mentl"}""", "effects[0].save", "effects[0].save (damage) is 'saving_mentl', which is no stat; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": "hitroll"}""", "effects[0].save", "effects[0].save (damage) is 'hitroll', a stat that is no saving throw; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": "magic_resistance"}""", "effects[0].save", "effects[0].save (damage) is 'magic_resistance', a stat that is no saving throw; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": "to_hit"}""", "effects[0].save", "effects[0].save (damage) is 'to_hit', a stat that is no saving throw; it takes ")]
    [InlineData("""{"kind": "damage", "amount": 5, "save": "none", "svae": "saving_mental"}""", "effects[0].svae", "effects[0] (damage) has 'svae', which damage doesn't take")]
    [InlineData("""{"kind": "damage", "save": "none"}""", "effects[0]", "effects[0] (damage) has no amount, the ")]
    [InlineData("""{"kind": "damage", "amount": null, "save": "none"}""", "effects[0]", "effects[0] (damage) has no amount, the ")]
    [InlineData("""{"kind": "damage", "amount": " ", "save": "none"}""", "effects[0]", "effects[0] (damage) has no amount, the ")]
    [InlineData("""{"kind": "damage", "amount": -1, "save": "none"}""", "effects[0].amount", "effects[0].amount (damage) is -1; it takes a whole number of at least 0, ")]
    [InlineData("""{"kind": "damage", "amount": 2.5, "save": "none"}""", "effects[0].amount", "effects[0].amount (damage) is 2.5, which isn't a whole number")]
    [InlineData("""{"kind": "damage", "amount": 2147483648, "save": "none"}""", "effects[0].amount", "effects[0].amount (damage) is 2147483648, beyond the whole numbers the game can count")]
    [InlineData("""{"kind": "damage", "amount": true, "save": "none"}""", "effects[0].amount", "effects[0].amount (damage) is true; it takes ")]
    [InlineData("""{"kind": "dammage", "amount": 5, "save": "none"}""", "effects[0].kind", "effects[0] has unknown kind 'dammage'")]
    [InlineData("""{"amount": 5, "save": "none"}""", "effects[0]", "effects[0] has no kind")]
    [InlineData("5", "effects[0]", "effects[0] has no kind")]
    [InlineData("null", "effects[0]", "effects[0] has no kind")]
    public async Task ABadDamage_LeavesTheSpellOut_AtItsField(string effect, string path, string why)
    {
        await AssertLeftOut(spell => spell["effects"] = JsonNode.Parse($"[{effect}]"), (path, why));
    }

    [Theory]
    [InlineData("[]", "effects", "a spell has one effect for now, and this one has 0")]
    [InlineData("{}", "effects", "is an object; it takes a list of effects")]
    [InlineData("""[{"kind": "damage", "amount": 5, "save": "none"}, {"kind": "damage", "amount": 5, "save": "none"}]""",
        "effects", "a spell has one effect for now, and this one has 2")]
    public async Task ABadListOfEffects_LeavesTheSpellOut(string effects, string path, string why)
    {
        await AssertLeftOut(spell => spell["effects"] = JsonNode.Parse(effects), (path, why));
    }

    /// <summary>
    /// What needs the fight a skill's hit starts. Cast by itself on an idle orc, it would stun the orc with nothing to get it
    /// up again.
    /// </summary>
    [Theory]
    [InlineData("""{"kind": "fall", "who": "victim", "to": "Stunned"}""", "effects[0] (fall) is for skills; a spell can't have it")]
    [InlineData("""{"kind": "wait", "rounds": 1}""", "effects[0] (wait) is for skills; a spell can't have it")]
    [InlineData("""{"kind": "weapon_damage", "times": 1}""", "effects[0] (weapon_damage) is for skills; a spell can't have it")]
    [InlineData("""{"kind": "use_skill", "skill": "backstab"}""", "effects[0] (use_skill) is for skills; a spell can't have it")]
    [InlineData("""{"kind": "disarm"}""", "effects[0] (disarm) is for skills; a spell can't have it")]
    [InlineData("""{"kind": "afflict", "affect": "blindness", "duration": 2}""",
        "effects[0] (afflict) is for skills; a spell can't have it")]
    public async Task AnEffectOnlySkillsHave_LeavesTheSpellOut(string effect, string why)
    {
        await AssertLeftOut(spell => spell["effects"] = JsonNode.Parse($"[{effect}]"), ("effects[0].kind", why));
    }

    /// <summary>A second, broken effect beside a good one: both reasons.</summary>
    [Fact]
    public async Task ASecondEffect_WithABadSave_IsToldToo()
    {
        await AssertLeftOut(
            spell => spell["effects"]!.AsArray().Add(JsonNode.Parse("""{"kind": "damage", "amount": 5, "save": "hitroll"}""")),
            ("effects", "a spell has one effect for now, and this one has 2"),
            ("effects[1].save", "effects[1].save (damage) is 'hitroll', a stat that is no saving throw; it takes "));
    }

    /// <summary>Damage is done to an enemy the spell names: no other target, and none by default.</summary>
    [Theory]
    [InlineData(null, "is missing")]
    [InlineData("null", "is null")]
    [InlineData("\"Self\"", "is 'Self'")]
    [InlineData("\"SingleAlly\"", "is 'SingleAlly'")]
    [InlineData("\"AreaEnemy\"", "is 'AreaEnemy'")]
    [InlineData("\"Room\"", "is 'Room'")]
    public async Task Damage_AtAnyoneButAnEnemy_LeavesTheSpellOut(string? written, string given)
    {
        await AssertLeftOut(spell =>
        {
            spell.Remove("targetType");
            if (written != null)
            {
                spell["targetType"] = JsonNode.Parse(written);
            }
        }, ("targetType", $"{given}; damage is for targetType SingleEnemy"));
    }

    /// <summary>
    /// #185's magic missile, with the mechanics.damageFormula its class read: no effect, or beside one, the field is
    /// unknown, where it is written, and the spell is out rather than cast by either.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheOldDamageFormula_IsAnUnknownField(bool besideAnEffect)
    {
        var spells = SpellTree.Shipped();
        var missile = spells.Spell(32);
        missile["mechanics"]!["damageFormula"] =
            "return random(1, 6) + random(1, 6) + random(1, 6) + random(1, 6) + 2 * math.min(level, 15)";
        if (!besideAnEffect)
        {
            missile.Remove("effects");
        }

        var content = _content.Folder(spells);
        SpellContent.Check(content,
            [("rules/spells/magic-missile.json, mechanics.damageFormula", "isn't a field of mechanics")]);
        await AssertNotCast(content, 32, "magic missile");
    }

    /// <summary>A spell known at 80% is kept while its file is wrong, and is the same spell once it is repaired.</summary>
    [Fact]
    public async Task ASpellBrokenAndRepaired_IsKnownAsBefore()
    {
        var gained = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var character = BuffFixture.Character(null);
        var learner = new PlayerState(1, "Hero", BuffFixture.Yard, 10, "cleric", "human", sex: Sex.Male);
        learner.SetSpell(new SpellId(MindJab), 80);
        learner.SetSpellgainTime(new SpellId(MindJab), gained);
        CharacterMapper.UpdateCharacterFromPlayerState(character, learner);
        var broken = SpellTree.Shipped();
        broken.Spell(MindJab)["effects"]![0]!["save"] = "saving_mentl";

        var without = _fixture.Game(_fixture.Spells(broken), new ScriptedDice());
        var hero = _fixture.Join(without, Load(character));
        await without.Type(hero, "cast 'mind jab' guard");
        Assert.Equal([Unknown], hero.Lines());
        without.Leave(hero);
        CharacterMapper.UpdateCharacterFromPlayerState(character, hero.Context.Player);

        var repaired = _fixture.Game(random: new ScriptedDice());
        var back = _fixture.Join(repaired, Load(character));
        Assert.Equal(80, back.Context.Player.GetSpell(new SpellId(MindJab)));
        Assert.Equal(gained, back.Context.Player.GetAllSpellgainTimes()[new SpellId(MindJab)]);
        var guard = _fixture.Guard();
        await repaired.Type(back, "cast 'mind jab' guard");
        Assert.True(guard.HitPoints < 1000);
    }

    // ===== Scenario 6: a formula that fails after concentration =====

    /// <summary>
    /// An amount that is fine at startup's sample and wrong at the caster's level: told so, and only the wait is lost.
    /// Nothing is rolled against the victim, nobody fights, and the caster stays connected.
    /// </summary>
    [Theory]
    [InlineData("-0.5", "below the least it takes, 0")]
    [InlineData("-5", "below the least it takes, 0")]
    [InlineData("0/0", "which is no number")]
    [InlineData("1/0", "which is no number")]
    [InlineData("2147483648", "beyond the whole numbers the game can count")]
    [InlineData("2147483647.5", "beyond the whole numbers the game can count")]
    [InlineData("1e12", "beyond the whole numbers the game can count")]
    [InlineData("random(level, 10)", "random: no number from 20 to 10")]
    [InlineData("math.random(1, 2147483647)", "random: no number from 1 to 2147483647")]
    [InlineData("levle", "levle")]
    public async Task AFormulaThatFailsAtTheCast_CostsOnlyTheWait(string amount, string why)
    {
        var dice = new ScriptedDice();
        // A name the check would refuse is hidden from it: what is tried is what a cast does
        var written = amount == "levle" ? "_G['lev' .. 'le']" : amount;
        var game = Game($"if level < 15 then return 3 end return {written}", "saving_mental", dice);
        var hero = _fixture.Player(game, "Hero", 20, TestBolt);
        var player = hero.Context.Player;
        player.SetSpell(new SpellId(TestBolt), 60);
        var onlooker = _fixture.Player(game, "Onlooker");
        var guard = _fixture.Guard();
        dice.Then(1, 101, 1);
        dice.Forget();
        game.Log.Clear();

        await game.Type(hero, "cast 'test bolt' guard");

        Assert.Equal([Broken], hero.Lines());
        Assert.Single(onlooker.Lines()); // the magic words
        Assert.Equal((100, 1, 60), (player.Mana, player.WaitState, player.GetSpell(new SpellId(TestBolt))));
        Assert.Empty(player.GetAllSpellgainTimes());
        Assert.Equal(0, dice.Rolls(1, 100));
        Assert.Equal((null, null, 1000), (player.Fighting, guard.Fighting, guard.HitPoints));
        Assert.False(hero.Context.Ended.IsCancellationRequested);
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Contains("test bolt.effects[0].amount", error.Exception!.Message);
        Assert.Contains(amount == "levle" ? "unknown variable" : why, error.Exception.Message);
    }

    /// <summary>0 is damage: the hit starts the fight. A fraction is made whole toward 0.</summary>
    [Theory]
    [InlineData("return 0", 0)]
    [InlineData("return 3.7", 3)]
    [InlineData("return 2147483647", CapDamage.MaxDamage)] // the most an amount can be; combat does at most 500
    public async Task ZeroAndAFraction_AreDamage(string amount, int damage)
    {
        var game = Game(amount, "none", new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 10, TestBolt);
        var guard = _fixture.Guard();

        await game.Type(hero, "cast 'test bolt' guard");

        Assert.Equal($"Your test bolt hits a guard! [{damage}]", hero.Lines()[0]);
        Assert.Same(guard, hero.Context.Player.Fighting);
    }

    /// <summary>An amount that is wrong at the sample stops startup, and --validate, at its file and field.</summary>
    [Theory]
    [InlineData("return -0.5", "came to -0.5, below the least it takes, 0")]
    [InlineData("return 1e12", "came to 1000000000000, beyond the whole numbers the game can count")]
    [InlineData("return 2147483647.5", "came to 2147483647.5, beyond the whole numbers the game can count")]
    [InlineData("return 1/0", "came to Infinity, which is no number")]
    [InlineData("return lvel", "reads unknown variable(s) 'lvel'")]
    [InlineData("return level +", "Lua syntax error")]
    public void ABadSample_StopsStartup_AndFailsVerification_AtItsFileAndField(string amount, string why)
    {
        var spells = SpellTree.Shipped();
        Bolt(spells, JsonSerializer.Serialize(amount), "none");
        var content = _content.Folder(spells);
        const string At = "rules/spells/test-bolt.json, effects[0].amount (spell 991 'test bolt')";

        var stopped = Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(content)));
        var output = new StringWriter();
        var errors = ServerBootstrap.ValidateContent(content, output);

        Assert.StartsWith("1 content formula(s) are broken:", stopped.Message);
        Assert.Contains(At, stopped.Message);
        Assert.Contains(why, stopped.Message);
        Assert.Equal(1, errors);
        var line = Assert.Single(output.ToString().Split(Environment.NewLine), line => line.StartsWith("Error\tBroken formula\t"));
        Assert.Contains(At, line);
        Assert.Contains(why, line);
    }

    // ===== Helpers =====

    /// <summary>A copy of magic missile called test bolt, changed: each error exactly, and nothing of it playable.</summary>
    private async Task AssertLeftOut(Action<JsonObject> change, params (string Path, string Why)[] errors)
    {
        var spells = SpellTree.Shipped();
        change(Bolt(spells, "5", "none"));
        spells.Move(TestBolt, "wards/broken/test-bolt.json");
        var content = _content.Folder(spells);
        var found = ServerBootstrap.BuildRules(content).SpellFindings
            .Select(finding => (finding.File, finding.Path, finding.Message)).OrderBy(finding => finding.Path).ToList();

        Assert.Equal(errors.Select(error => ("rules/spells/wards/broken/test-bolt.json", error.Path)),
            found.Select(finding => (finding.File!, finding.Path)));
        Assert.All(errors.Zip(found), pair => Assert.StartsWith(pair.First.Why, pair.Second.Message));
        var rules = SpellContent.Check(content,
            found.Select(finding => ($"{finding.File}, {finding.Path}", finding.Message)).ToList());
        Assert.Equal((9, 1), (rules.SpellRegistry.GetAllSpells().Count, rules.DisabledSpells));
        await AssertNotCast(content, TestBolt, "test bolt");
    }

    private async Task AssertNotCast(string content, int id, string name)
    {
        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary(), new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 10, id, 5);
        var guard = _fixture.Guard();

        await game.Type(hero, $"cast '{name}' guard");
        await game.Type(hero, $"cast {id} guard");

        Assert.Equal([Unknown, Unknown], hero.Lines());
        Assert.Equal((100, 0, 1000), (hero.Context.Player.Mana, hero.Context.Player.WaitState, guard.HitPoints));
        Assert.Equal(100, hero.Context.Player.GetSpell(new SpellId(id)));
        await game.Type(hero, "cast 'burning hands' guard"); // a sibling still works
        Assert.True(guard.HitPoints < 1000);
    }

    private PlayerState Load(EliteMud.Data.Entities.Character character) =>
        CharacterMapper.ToPlayerState(character, _fixture.World, TestAffects.Definitions,
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

    private TestGame Game(string amount, string save, Random dice)
    {
        var spells = SpellTree.Shipped();
        Bolt(spells, JsonSerializer.Serialize(amount.StartsWith("return") || amount.StartsWith("if") ? amount : $"return {amount}"), save);
        return _fixture.Game(_fixture.Spells(spells), dice);
    }

    /// <summary>A copy of magic missile called test bolt, whose one effect is this damage, which magic resistance stops.</summary>
    private static JsonObject Bolt(SpellTree spells, string amount, string save)
    {
        var bolt = spells.Copy(32, "test-bolt.json", TestBolt, "test bolt");
        bolt.Remove("mechanics");
        bolt["effects"] = JsonNode.Parse(
            $$"""[{"kind": "damage", "amount": {{amount}}, "resistedBy": "magic", "save": "{{save}}"}]""");
        return bolt;
    }

    private TestConnection Focuser(TestGame game, int mana)
    {
        var hero = _fixture.Player(game, "Hero", 90, GravityFocus);
        (hero.Context.Player.Mana, hero.Context.Player.MaxMana) = ((short)mana, 200);
        return hero;
    }

    private static string Named(MobInstance guard) => guard.Definition.Name;

    /// <summary>100 in each save named, 0 in the others and in magic resistance.</summary>
    private static MobSaves Saves(string names) => new(
        Physical: names.Contains("physical") ? 100 : 0, Mental: names.Contains("mental") ? 100 : 0,
        Magic: names.Contains("magic") ? 100 : 0, Poison: names.Contains("poison") ? 100 : 0);
}
