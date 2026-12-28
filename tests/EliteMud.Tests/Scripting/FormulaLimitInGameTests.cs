using System.Text.Json.Nodes;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Isolation;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Scripting;

/// <summary>
/// docs/intents/29-formula-limit.md: a content formula that loops or recurses without end, as the builder meets it at
/// startup and in --validate, and as players meet it in a cast, a skill, a fight and a level gained. Each runs in a
/// process of its own (<see cref="Isolated"/>).
/// </summary>
public sealed class FormulaLimitInGameTests : IDisposable
{
    private const string Broken = "Something is wrong with that spell, and nothing happens.";
    private const int TestBolt = 991;
    private const int TestCure = 992;
    private const int MagicMissile = 32;
    private const string LoopsAt20 = "if level < 15 then return 3 end while true do end";
    private const string RecursesAt20 = "if level < 15 then return 3 end local function f() return f() + 1 end return f()";

    private readonly BuffFixture _fixture = new();
    private readonly SpellContent _content = new();
    private readonly List<TestGame> _games = [];

    public void Dispose()
    {
        _games.ForEach(game => game.Dispose());
        _fixture.Dispose();
        _content.Dispose();
    }

    // ===== Scenario 2: the builder can locate every failure =====

    /// <summary>
    /// A damage formula that loops, a skill formula that recurses and a spell with a save it can't have, in one copy of
    /// the content: startup and --validate check each, and tell each by its file and field or its name, with why the
    /// formula was stopped. The shipped content still validates and starts.
    /// </summary>
    [Fact]
    public Task EveryFailure_IsToldWhereItIs() => Isolated.Run<FormulaLimitInGameTests>(nameof(ToldWhereItIs));

    internal void ToldWhereItIs()
    {
        var spells = SpellTree.Shipped();
        Bolt(spells, TestBolt, "test bolt", "while true do end");
        Bolt(spells, 993, "test dud", "return 5", save: "hitroll");
        var content = _content.Folder(spells);
        Change(content, "rules/skills/kick.json", "return ((10 - div(victimAC, 10)) * 2) + random(1,101) <= skillPercent",
            "local function f() return f() end return f()");

        var stopped = Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(content)));
        var output = new StringWriter();
        var errors = ServerBootstrap.ValidateContent(content, output);

        const string Bolted = "rules/spells/test-bolt.json, effects[0].amount (spell 991 'test bolt')";
        Assert.StartsWith("2 content formula(s) are broken:", stopped.Message);
        Assert.Contains("rules/skills/kick.json, checks[0].chance (skill 323 'kick')", stopped.Message);
        Assert.Contains("formula rules/skills/kick.json, checks[0].chance (skill 323 'kick') " +
                        "(\"local function f() return f() end return f()\") went more than 200 calls deep",
            stopped.Message);
        Assert.Contains($"formula {Bolted} (\"while true do end\") didn't finish within 100000 steps", stopped.Message);
        Assert.Equal(3, errors);
        var lines = output.ToString().Split(Environment.NewLine);
        Assert.Equal(2, lines.Count(line => line.StartsWith("Error\tBroken formula\t")));
        Assert.Contains(lines, line => line.StartsWith("Error\tBroken formula\t") &&
                                       line.Contains("rules/skills/kick.json, checks[0].chance"));
        Assert.Contains(lines, line => line.StartsWith("Error\tBroken formula\t") && line.Contains(Bolted));
        Assert.Contains(lines, line => line.StartsWith("Error\t") && line.Contains("rules/spells/test-dud.json")
                                       && line.Contains("effects[0].save"));

        var shipped = Path.Combine(RealWorld.RepositoryRoot, "content");
        ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(shipped));
        Assert.Equal(0, ServerBootstrap.ValidateContent(shipped, new StringWriter()));
    }

    // ===== Scenario 3: a branch missed at startup =====

    /// <summary>
    /// A spell whose formula is fine at level 1, where startup tries it, and loops or recurses at 20, cast at 20 after
    /// concentration holds: the caster is told the spell is broken and keeps the mana, proficiency and gain time, paying
    /// only the wait; the target keeps its hit points and affects, and no fight starts. The caster casts again once the
    /// wait is over, and another player casts meanwhile.
    /// </summary>
    [Theory]
    [InlineData(LoopsAt20, false, "didn't finish within 100000 steps")]
    [InlineData(RecursesAt20, false, "went more than 200 calls deep")]
    [InlineData(LoopsAt20, true, "didn't finish within 100000 steps")]
    public Task ASpellThatFailsAtTheCast_CostsOnlyTheWait(string amount, bool friendly, string why) =>
        Isolated.Run<FormulaLimitInGameTests>(nameof(CostsOnlyTheWait), amount, friendly.ToString(), why);

    internal async Task CostsOnlyTheWait(string amount, string friendlyText, string why)
    {
        var friendly = bool.Parse(friendlyText);
        var spells = SpellTree.Shipped();
        var (id, name) = friendly ? (TestCure, "test cure") : (TestBolt, "test bolt");
        Bolt(spells, id, name, amount, kind: friendly ? "heal" : "damage");
        var dice = new ScriptedDice();
        var game = _fixture.Game(_fixture.Spells(spells), dice);
        var hero = _fixture.Player(game, "Hero", 20, id, 3, MagicMissile);
        var player = hero.Context.Player;
        player.SetSpell(new SpellId(id), 60);
        var friend = _fixture.Player(game, "Friend", 10, 3, MagicMissile);
        var guard = _fixture.Guard();
        await game.Type(friend, "cast 'bless'");
        friend.Context.Player.WaitState = 0;
        friend.Context.Player.HitPoints = 50;
        var blessed = friend.Context.Player.Affects.ToList();
        var mana = friend.Context.Player.Mana;
        hero.Lines();
        friend.Lines();
        dice.Then(1, 101, 1);
        dice.Forget();
        game.Log.Clear();

        await game.Type(hero, friendly ? "cast 'test cure' friend" : "cast 'test bolt' guard");

        Assert.Equal([Broken], hero.Lines());
        Assert.False(hero.Context.Ended.IsCancellationRequested);
        Assert.Equal((100, 1, 60), (player.Mana, player.WaitState, player.GetSpell(new SpellId(id))));
        Assert.Empty(player.GetAllSpellgainTimes());
        Assert.Equal(0, dice.Rolls(1, 100));
        Assert.Equal((null, null, 1000), (player.Fighting, guard.Fighting, guard.HitPoints));
        Assert.Equal(50, friend.Context.Player.HitPoints);
        Assert.Equal(blessed, friend.Context.Player.Affects);
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        var failure = Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Equal($"{name}.effects[0].amount", failure.FormulaName);
        Assert.Contains(why, failure.Message);

        await game.Type(friend, "cast 'magic missile' guard");
        Assert.True(guard.HitPoints < 1000);
        Assert.True(friend.Context.Player.Mana < mana);
        await game.Tick();
        var hurt = guard.HitPoints;
        await game.Type(hero, "cast 'magic missile' guard");
        Assert.True(guard.HitPoints < hurt);
    }

    // ===== Scenario 4: skills share the guard =====

    /// <summary>
    /// Kick, whose damage loops at level 20 or whose roll to hit recurses, and bash, whose damage loops after it hits:
    /// the player is told the command stopped and pays nothing, as the formulas come before the wait; the victim isn't
    /// hit, isn't missed, isn't knocked down and isn't fought, and the error is logged by the formula's name. The player
    /// goes on to the next command and fights.
    /// </summary>
    [Theory]
    [InlineData("kick", "return math.max(1, level / 2)",
        "if level < 15 then return math.max(1, level / 2) end while true do end", "kick.onHit[0].amount")]
    [InlineData("kick", "return ((10 - div(victimAC, 10)) * 2) + random(1,101) <= skillPercent",
        "local function f() return f() end return f()", "kick.checks[0].chance")]
    [InlineData("bash", "return 10", "while true do end", "bash.onHit[0].amount")]
    public Task ASkillWhoseFormulaFails_ChangesNothing(string skill, string formula, string broken, string name) =>
        Isolated.Run<FormulaLimitInGameTests>(nameof(SkillChangesNothing), skill, formula, broken, name);

    internal async Task SkillChangesNothing(string skill, string formula, string broken, string name)
    {
        var skillFile = skill == "bash" ? "rules/skills/bash.json" : "rules/skills/kick.json";
        var game = Game(Content(skillFile, formula, broken), new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 20);
        var player = hero.Context.Player;
        var type = game.Service<SkillMetadataRegistry>().GetByName(skill)!.Id;
        player.SetSkill(type, 80);
        player.Equip(new ObjectInstance(900, new ObjectDefinition(
            900, "shield", "a shield", "A shield is here.", "Desc", "Armor", ["Take", "Shield"], [], null, [], 1, 10,
            [])), EquipmentSlot.Shield); // bash takes one
        var guard = _fixture.Guard();
        game.Log.Clear();

        await game.Type(hero, $"{skill} guard");

        Assert.Equal([InputPulse.BrokenFormula], hero.Lines());
        Assert.False(hero.Context.Ended.IsCancellationRequested);
        Assert.Equal((0, 80), (player.WaitState, (int)player.GetSkill(type)));
        Assert.Equal((null, null, 1000), (player.Fighting, guard.Fighting, guard.HitPoints));
        Assert.Equal(Position.Standing, guard.Position);
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.Equal(name, Assert.IsType<FormulaEvaluationException>(error.Exception).FormulaName);

        await game.Type(hero, "kill guard");
        Assert.Same(guard, player.Fighting);
        await game.Tick();
        Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
    }

    /// <summary>
    /// A dodge that comes off, at level 20, whose effect loops: that swing of the mob's ends there and is logged by the
    /// formula's name; the defender loses nothing and learns nothing from it, the fight goes on, and in the next round
    /// the swing lands as usual.
    /// </summary>
    [Fact]
    public Task ADodgeWhoseEffectLoops_EndsThatSwing() => Isolated.Run<FormulaLimitInGameTests>(nameof(DodgeEndsThatSwing));

    internal async Task DodgeEndsThatSwing()
    {
        var dice = new ScriptedDice();
        var game = Game(Content("rules/skills/dodge.json", "return math.max(0, damage - (level * 2))",
            "if level < 15 then return math.max(0, damage - (level * 2)) end while true do end"), dice);
        var hero = _fixture.Player(game, "Hero", 20);
        var player = hero.Context.Player;
        player.SetSkill(new SkillId(318), 90);
        var guard = _fixture.Guard();
        await game.Type(hero, "kill guard");
        Assert.Same(player, guard.Fighting);
        guard.Position = Position.Fighting; // else it spends the round getting into position
        player.WaitState = 0;
        game.Log.Clear();
        dice.Then(1, 250, 1);

        await game.Tick();

        Assert.Equal((100, 90), (player.HitPoints, (int)player.GetSkill(new SkillId(318))));
        Assert.Equal((guard, player), (player.Fighting, guard.Fighting));
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.Contains("guard", error.Message);
        var failure = Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Equal(("dodge.effectFormula", FormulaFailure.BudgetExhausted), (failure.FormulaName, failure.Reason));
        Assert.False(hero.Context.Ended.IsCancellationRequested);

        await game.Tick();

        Assert.True(player.HitPoints < 100);
        Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
    }

    // ===== Scenario 5: progression =====

    /// <summary>
    /// A kill that would give a level, whose level-up works out the hit points and mana and then loops on the movement:
    /// the kill is done, the killer gains nothing from it, neither the level nor the experience nor any point, also in
    /// what is saved; the error is logged by the formula's name. An admin's setlevel changes nothing either, and the
    /// killer's next cast works.
    /// </summary>
    [Fact]
    public Task ALevelUpThatLoops_GivesNothing() => Isolated.Run<FormulaLimitInGameTests>(nameof(LevelUpGivesNothing));

    internal async Task LevelUpGivesNothing()
    {
        var game = Game(Content("progression/level-up/priest.json", "\"moveGain\": \"return 3\"",
            "\"moveGain\": \"while true do end\""), new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 10, MagicMissile);
        var player = hero.Context.Player;
        player.Experience = game.Service<PlayerProgression>().ExpNeeded(player);
        // The hit's own experience, level 1 × 44 damage / 2, isn't the kill's: it is added as the hit lands
        var before = Progress(player) with { Item2 = player.Experience + 22 };
        var guard = _fixture.Guard();
        guard.HitPoints = 1;
        game.Log.Clear();

        await game.Type(hero, "cast 'magic missile' guard");

        Assert.Equal(
            [
                "Your magic missile hits a guard! [44]", "A guard is dead!  R.I.P.",
                "Your blood freezes as you hear a guard's death cry."
            ],
            hero.Lines());
        Assert.DoesNotContain(guard, _fixture.World.Population.MobsIn(BuffFixture.Yard));
        Assert.Equal(before, Progress(player));
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        var failure = Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Equal(("level-up/priest.moveGain", FormulaFailure.BudgetExhausted), (failure.FormulaName, failure.Reason));
        var saved = BuffFixture.Character(null);
        CharacterMapper.UpdateCharacterFromPlayerState(saved, player);
        Assert.Equal(before, Progress(CharacterMapper.ToPlayerState(saved, _fixture.World, TestAffects.Definitions,
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)));

        // The admin's setlevel works out every level before it changes anything, the rebuild from level 1 included
        await game.Tick();
        game.Log.Clear();
        await game.Type(hero, "setlevel 5");
        Assert.Equal([InputPulse.BrokenFormula], hero.Lines());
        Assert.Equal(before, Progress(player));
        Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);

        var other = _fixture.Guard();
        await game.Type(hero, "cast 'magic missile' guard");
        Assert.True(other.HitPoints < 1000);
        Assert.False(hero.Context.Ended.IsCancellationRequested);
    }

    [Fact]
    public Task SetLevel_WhenTheSecondGainLoops_PreservesTheSavedCharacter() =>
        Isolated.Run<FormulaLimitInGameTests>(nameof(RebuildFailsOnSecondGain));

    internal async Task RebuildFailsOnSecondGain()
    {
        var game = Game(Content("progression/level-up/priest.json", "\"moveGain\": \"return 3\"",
            "\"moveGain\": \"if level == 2 then while true do end end return 3\""), new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 10);
        var player = hero.Context.Player;
        player.Experience = 1234;
        player.Title = "the veteran";
        player.Strength = 17;
        player.HitPoints = 73;
        var before = Snapshot(player);
        game.Log.Clear();

        await game.Type(hero, "setlevel 5");

        Assert.Equal([InputPulse.BrokenFormula], hero.Lines());
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        var failure = Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Equal(("level-up/priest.moveGain", FormulaFailure.BudgetExhausted), (failure.FormulaName, failure.Reason));
        Assert.Equal(before, Snapshot(player));
        var saved = BuffFixture.Character(null);
        CharacterMapper.UpdateCharacterFromPlayerState(saved, player);
        var restored = CharacterMapper.ToPlayerState(saved, _fixture.World, TestAffects.Definitions,
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        Assert.Equal(before, Snapshot(restored));

        static object Snapshot(PlayerState state) => new
        {
            Progression = Progress(state),
            state.Title, state.HitPoints, state.Mana, state.Movement,
            state.Strength, state.StrengthAdd, state.Dexterity, state.Constitution, state.Charisma
        };
    }

    // ===== Helpers =====

    private static (int, int, int, int, int, int, int) Progress(PlayerState player) =>
        (player.Level, player.Experience, player.MaxHitPoints, player.MaxMana, player.MaxMovement, player.Wisdom,
            player.Intelligence);

    /// <summary>A copy of magic missile, whose one effect is this damage or heal; for a heal, at an ally.</summary>
    internal static void Bolt(SpellTree spells, int id, string name, string amount, string kind = "damage",
        string save = "none")
    {
        var spell = spells.Copy(MagicMissile, $"{name.Replace(' ', '-')}.json", id, name);
        spell.Remove("mechanics");
        var effect = new JsonObject { ["kind"] = kind, ["amount"] = amount };
        if (kind == "damage")
        {
            effect["save"] = save;
        }
        else
        {
            spell["targetType"] = "SingleAlly";
        }

        spell["effects"] = new JsonArray(effect);
    }

    private TestGame Game(string content, Random dice)
    {
        var game = new TestGame(_fixture.World, dice, admin: true, content: content);
        _games.Add(game);
        return game;
    }

    /// <summary>A copy of the content, with that file's text changed.</summary>
    private string Content(string file, string from, string to)
    {
        var content = _content.Folder(SpellTree.Shipped(), zones: false);
        Change(content, file, from, to);
        return content;
    }

    /// <summary>
    /// The copy's file changed, text for text; the folder it is in is copied first if it was linked to the real one.
    /// </summary>
    internal static void Change(string content, string file, string from, string to)
    {
        var top = Path.Combine(content, file.Split('/')[0]);
        if (new DirectoryInfo(top).LinkTarget is { } linked)
        {
            Directory.Delete(top);
            Copy(linked, top);
        }

        var path = Path.Combine(content, file);
        var text = File.ReadAllText(path);
        if (file.StartsWith("rules/skills/", StringComparison.Ordinal))
        {
            var skill = JsonNode.Parse(text)!.AsObject();
            var matches = new List<(JsonObject Owner, string Field)>();
            FindStrings(skill);
            var (owner, field) = Assert.Single(matches);
            owner[field] = to;
            File.WriteAllText(path, skill.ToJsonString());
            return;

            void FindStrings(JsonObject owner)
            {
                foreach (var (key, node) in owner.ToList())
                {
                    if (node is JsonValue value && value.TryGetValue<string>(out var formula) && formula == from)
                    {
                        matches.Add((owner, key));
                    }
                    else if (node is JsonObject nested)
                    {
                        FindStrings(nested);
                    }
                    else if (node is JsonArray array)
                    {
                        foreach (var item in array.OfType<JsonObject>())
                        {
                            FindStrings(item);
                        }
                    }
                }
            }
        }

        Assert.Contains(from, text);
        File.WriteAllText(path, text.Replace(from, to));
    }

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
