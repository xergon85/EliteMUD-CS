using System.Text.Json.Nodes;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Scripting;

/// <summary>
/// docs/intents/30-numeric-range-validation.md: a content formula that comes to no whole number, as the builder meets it
/// at startup and in --validate, and as players meet it in a cure, a kick, a dodge and a level gained. Each fails where
/// a formula that never ends fails (docs/intents/29-formula-limit.md), and changes nothing the failure came before.
/// </summary>
public sealed class NumericRangeInGameTests : IDisposable
{
    private const string Broken = "Something is wrong with that spell, and nothing happens.";
    private const int CureLight = 16;
    private const int MagicMissile = 32;
    private const string KickDamage = "return math.max(1, level / 2)";
    private const string PriestMana = "\"manaGain\": \"if level == 1 then return 0 end return 10\"";

    private readonly BuffFixture _fixture = new();
    private readonly SpellContent _content = new();
    private readonly List<TestGame> _games = [];

    public void Dispose()
    {
        _games.ForEach(game => game.Dispose());
        _fixture.Dispose();
        _content.Dispose();
    }

    // ===== Scenario 2: builders see all failures =====

    /// <summary>
    /// Cure light's amount, kick's damage, the mage profile's mana and a heal written the old way, each coming to no whole
    /// number at the sample, in one copy of the content: startup refuses to start and --validate fails, each telling every
    /// one where it is and why. With the formulas mended, the same copy starts and validates.
    /// </summary>
    [Fact]
    public void EveryNumberThatIsNoWholeNumber_IsToldWhereItIs()
    {
        var spells = SpellTree.Shipped();
        spells.Spell(CureLight)["effects"]![0]!["amount"] = "return 0/0";
        var old = spells.Copy(CureLight, "old-cure.json", 994, "old cure");
        old.Remove("effects");
        old["mechanics"] = new JsonObject { ["healingFormula"] = "return 2147483647.5" };
        var content = _content.Folder(spells);
        FormulaLimitInGameTests.Change(content, "rules/skills/kick.json", KickDamage, "return 1e12");
        FormulaLimitInGameTests.Change(content, "progression/level-up/mage.json",
            "\"manaGain\": \"if level == 1 then return 0 end return 10\"", "\"manaGain\": \"return -1/0\"");

        var stopped = Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(content)));
        var output = new StringWriter();
        var errors = ServerBootstrap.ValidateContent(content, output);

        string[] told =
        [
            "Formula rules/spells/cure-light.json, effects[0].amount (spell 16 'cure light') (return 0/0) came to NaN, "
            + "which is no number.",
            "Formula rules/spells/old-cure.json, mechanics.healingFormula (spell 994 'old cure') (return 2147483647.5) "
            + "came to 2147483647.5, beyond the whole numbers the game can count.",
            "Formula rules/skills/kick.json, onHit[0].amount (skill 323 'kick') (return 1e12) came to " +
            "1000000000000, beyond the whole numbers the game can count.",
            "Formula level-up/mage.manaGain (return -1/0) came to -Infinity, which is no number."
        ];
        Assert.StartsWith("4 content formula(s) are broken:", stopped.Message);
        Assert.All(told, line => Assert.Contains(line, stopped.Message));
        var broken = output.ToString().Split(Environment.NewLine)
            .Where(line => line.StartsWith("Error\tBroken formula\t")).ToList();
        Assert.Equal(4, broken.Count);
        Assert.All(told, line => Assert.Contains(broken, found => found.Contains(line)));
        Assert.Equal(4, errors);

        Mend(content, spells);
        ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(content));
        Assert.Equal(0, ServerBootstrap.ValidateContent(content, new StringWriter()));
    }

    // ===== Scenario 3: a cure fails only in play =====

    /// <summary>
    /// Cure light that is 7 at level 1, where startup tries it, and no number at 20, cast at 20 after concentration
    /// holds: the caster is told the spell is broken and keeps the mana, proficiency and gain time, paying only the
    /// wait; the friend keeps their hit points. The caster casts again once the wait is over.
    /// </summary>
    [Fact]
    public async Task ACureThatIsNoNumberAtTheCast_CostsOnlyTheWait()
    {
        var spells = SpellTree.Shipped();
        spells.Spell(CureLight)["effects"]![0]!["amount"] = "if level == 20 then return 0/0 end return 7";
        ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(_content.Folder(spells)));
        var dice = new ScriptedDice();
        var game = _fixture.Game(_fixture.Spells(spells), dice);
        var hero = _fixture.Player(game, "Hero", 20, CureLight, MagicMissile);
        var player = hero.Context.Player;
        player.SetSpell(new SpellId(CureLight), 60);
        var friend = _fixture.Player(game, "Friend", 10);
        friend.Context.Player.HitPoints = 50;
        hero.Lines();
        dice.Forget();
        game.Log.Clear();

        await game.Type(hero, "cast 'cure light' friend");

        Assert.Equal([Broken], hero.Lines());
        Assert.False(hero.Context.Ended.IsCancellationRequested);
        Assert.Equal((100, 1, 60), (player.Mana, player.WaitState, player.GetSpell(new SpellId(CureLight))));
        Assert.Empty(player.GetAllSpellgainTimes());
        Assert.Equal(1, dice.Rolls(1, 101)); // concentration, which held
        Assert.Equal(50, friend.Context.Player.HitPoints);
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        var failure = Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Equal(("cure light.effects[0].amount", FormulaFailure.WrongResult), (failure.FormulaName, failure.Reason));
        Assert.Contains("came to NaN, which is no number", failure.Message);

        await game.Tick();
        var guard = _fixture.Guard();
        await game.Type(hero, "cast 'magic missile' guard");
        Assert.True(guard.HitPoints < 1000);
    }

    /// <summary>
    /// What a cure comes to, if a whole number, is what it heals: a negative one heals nothing and a fraction its whole
    /// part, and a friend above their maximum keeps what they have. Each is paid for.
    /// </summary>
    [Theory]
    [InlineData("return -5", 50, 50)]
    [InlineData("return 7.9", 50, 57)]
    [InlineData("return 7", 150, 150)]
    public async Task ACureThatIsAWholeNumber_HealsAsBefore(string amount, int before, int after)
    {
        var spells = SpellTree.Shipped();
        spells.Spell(CureLight)["effects"]![0]!["amount"] = amount;
        var game = _fixture.Game(_fixture.Spells(spells), new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 20, CureLight);
        var friend = _fixture.Player(game, "Friend", 10);
        friend.Context.Player.HitPoints = (short)before;

        await game.Type(hero, "cast 'cure light' friend");

        Assert.Equal($"You cast cure light on Friend, healing them for {Math.Max(after - before, 0)} hit points.",
            Assert.Single(hero.Lines()));
        Assert.Equal(after, friend.Context.Player.HitPoints);
        Assert.True(hero.Context.Player.Mana < 100);
    }

    // ===== Scenario 4: active and passive skills =====

    /// <summary>
    /// A kick that hits, whose damage at level 20 comes to a fraction beyond an int: the player is told the command
    /// stopped and pays nothing, as the damage comes before the wait; the guard isn't hit or fought, and the error is
    /// logged by the formula's name. The player goes on to the next command and fights.
    /// </summary>
    [Fact]
    public async Task AKickWhoseDamageIsNoWholeNumber_ChangesNothing()
    {
        var game = Game(Content("rules/skills/kick.json", KickDamage,
            "if level == 20 then return 2147483647.5 end return math.max(1, level / 2)"), new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 20);
        var player = hero.Context.Player;
        player.SetSkill(new SkillId(323), 80);
        var guard = _fixture.Guard();
        game.Log.Clear();

        await game.Type(hero, "kick guard");

        Assert.Equal([InputPulse.BrokenFormula], hero.Lines());
        Assert.False(hero.Context.Ended.IsCancellationRequested);
        Assert.Equal((0, 80), (player.WaitState, (int)player.GetSkill(new SkillId(323))));
        Assert.Equal((null, null, 1000), (player.Fighting, guard.Fighting, guard.HitPoints));
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        var failure = Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Equal(("kick.onHit[0].amount", FormulaFailure.WrongResult), (failure.FormulaName, failure.Reason));
        Assert.Contains("came to 2147483647.5, beyond the whole numbers the game can count", failure.Message);

        await game.Type(hero, "kill guard");
        Assert.Same(guard, player.Fighting);
        await game.Tick();
        Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
    }

    /// <summary>
    /// A dodge that comes off, at level 20, whose effect is no number: that swing of the mob's ends there and is logged
    /// by the formula's name; the defender loses nothing and learns nothing from it, the fight goes on, and in the next
    /// round the swing lands as usual.
    /// </summary>
    [Fact]
    public async Task ADodgeWhoseEffectIsNoNumber_EndsThatSwing()
    {
        var dice = new ScriptedDice();
        var game = Game(Content("rules/skills/dodge.json", "return math.max(0, damage - (level * 2))",
            "if level == 20 then return 0/0 end return math.max(0, damage - (level * 2))"), dice);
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
        var failure = Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Equal(("dodge.effectFormula", FormulaFailure.WrongResult), (failure.FormulaName, failure.Reason));
        Assert.False(hero.Context.Ended.IsCancellationRequested);

        await game.Tick();

        Assert.True(player.HitPoints < 100);
        Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
    }

    // ===== Scenario 5: no partial gain =====

    /// <summary>
    /// A cap on one gain that is no number at level 10: a player's kill and a mob's kill give the killer nothing, logged
    /// by the formula's name, and the kill is done.
    /// </summary>
    [Fact]
    public void ACapThatIsNoNumber_GivesNoKillerAnything()
    {
        var game = Game(Content("progression/rules.json", "\"maxGainFormula\": \"",
            "\"maxGainFormula\": \"if level == 10 then return 1/0 end "), new ScriptedDice());
        var player = _fixture.Player(game, "Hero", 10).Context.Player;
        player.Experience = 1000;
        var mob = _fixture.Guard(level: 10);
        var victim = _fixture.Guard();
        victim.Experience = 4000;
        var experience = game.Service<CombatExperience>();
        game.Log.Clear();

        Assert.Empty(experience.Killed(player, victim).Messages);
        Assert.Empty(experience.Killed(mob, victim).Messages);

        Assert.Equal((1000, 10, 0), (player.Experience, player.Level, mob.Experience));
        var errors = game.Log.GetSnapshot().Where(record => record.Level == LogLevel.Error).ToList();
        Assert.Equal(2, errors.Count);
        Assert.All(errors, error => Assert.Equal(("progression/rules.maxGainFormula", FormulaFailure.WrongResult),
            (((FormulaEvaluationException)error.Exception!).FormulaName,
                ((FormulaEvaluationException)error.Exception!).Reason)));
    }

    /// <summary>
    /// A kill that would give a level, whose level-up works out the hit points and then comes to infinity for the mana at
    /// the level it is at: the kill is done, the killer gains nothing from it, neither the level nor the experience nor
    /// any point, stat or title, also once saved to the database and loaded from it as at login. With the formula
    /// mended, the same award gives the level, once.
    /// </summary>
    [Fact]
    public async Task ALevelUpThatIsNoNumber_GivesNothing_UntilMended()
    {
        const string Mana = "\"manaGain\": \"if level == 10 then return 1/0 end if level == 1 then return 0 end return 10\"";
        var game = Game(Content("progression/level-up/priest.json", PriestMana, Mana), new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 10, MagicMissile);
        var player = hero.Context.Player;
        // The hit's own experience, level 1 × 44 damage / 2, isn't the kill's: it is added as the hit lands and brings
        // the hero to the threshold, so it is the kill's award that crosses it
        var needed = game.Service<PlayerProgression>().ExpNeeded(player);
        player.Experience = needed - 22;
        player.Title = "the veteran";
        var before = Snapshot(player) with { Experience = needed };
        var guard = _fixture.Guard();
        guard.HitPoints = 1;
        var award = Math.Max(1, guard.Experience / 4);
        game.Log.Clear();

        await game.Type(hero, "cast 'magic missile' guard");

        Assert.Equal(
            [
                "Your magic missile hits a guard! [44]", "A guard is dead!  R.I.P.",
                "Your blood freezes as you hear a guard's death cry."
            ],
            hero.Lines());
        Assert.Equal(before, Snapshot(player));
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        var failure = Assert.IsType<FormulaEvaluationException>(error.Exception);
        Assert.Equal(("level-up/priest.manaGain", FormulaFailure.WrongResult), (failure.FormulaName, failure.Reason));
        Assert.Contains("came to Infinity, which is no number", failure.Message);
        var loaded = await SavedAndLoaded(player);
        Assert.Equal(before, Snapshot(loaded));

        var mended = Game(Content("progression/level-up/priest.json", PriestMana, PriestMana), new ScriptedDice());
        var gained = mended.Service<PlayerProgression>().GainExperience(loaded, award);

        Assert.True(gained.LeveledUp);
        Assert.Equal((11, 0, before.MaxMana + 10), (loaded.Level, loaded.Experience, loaded.MaxMana));
        Assert.True(loaded.MaxHitPoints > before.MaxHitPoints);
        Assert.NotEqual(before.Title, loaded.Title);
    }

    // ===== Helpers =====

    /// <summary>
    /// The player saved as the game saves one, through the save queue and the character repository into SQLite, and
    /// loaded back from the database as at login.
    /// </summary>
    private async Task<PlayerState> SavedAndLoaded(PlayerState player)
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        await using var services = new ServiceCollection()
            .AddDbContext<EliteMudDbContext>(options => options.UseSqlite(connection))
            .AddScoped<ICharacterRepository, CharacterRepository>()
            .BuildServiceProvider();
        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EliteMudDbContext>();
            db.Database.EnsureCreated();
            var account = new Account { Username = "test", PasswordHash = "x" };
            db.Accounts.Add(account);
            db.SaveChanges();
            var character = BuffFixture.Character(null);
            (character.CharacterId, character.AccountId) = (player.Id, account.AccountId);
            db.Characters.Add(character);
            db.SaveChanges();
        }

        using (var queue = new CharacterSaveQueue(services, new GameStateGate(), NullLogger<CharacterSaveQueue>.Instance))
        {
            Assert.True(await queue.QueueSaveAndWaitAsync(player));
        }

        using var load = services.CreateScope();
        var stored = await load.ServiceProvider.GetRequiredService<ICharacterRepository>().GetByIdAsync(player.Id);
        return CharacterMapper.ToPlayerState(stored!, _fixture.World, TestAffects.Definitions, NullLogger.Instance);
    }

    private sealed record Progress(
        int Level, int Experience, int MaxHitPoints, int MaxMana, int MaxMovement, string? Title, int Strength,
        int Intelligence, int Wisdom, int Dexterity, int Constitution, int Charisma);

    private static Progress Snapshot(PlayerState player) => new(
        player.Level, player.Experience, player.MaxHitPoints, player.MaxMana, player.MaxMovement, player.Title,
        player.Strength, player.Intelligence, player.Wisdom, player.Dexterity, player.Constitution, player.Charisma);

    /// <summary>The copy's broken formulas written as the shipped content has them.</summary>
    private static void Mend(string content, SpellTree spells)
    {
        spells.Spell(CureLight)["effects"]![0]!["amount"] = "return random(1, 8) + 1 + div(level, 16)";
        spells.Spell(994)["mechanics"]!["healingFormula"] = "return 7";
        spells.WriteTo(content);
        FormulaLimitInGameTests.Change(content, "rules/skills/kick.json", "return 1e12", KickDamage);
        FormulaLimitInGameTests.Change(content, "progression/level-up/mage.json", "\"manaGain\": \"return -1/0\"",
            "\"manaGain\": \"return 10\"");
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
        FormulaLimitInGameTests.Change(content, file, from, to);
        return content;
    }
}
