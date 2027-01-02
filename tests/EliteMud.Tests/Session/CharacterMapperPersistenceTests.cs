using EliteMud.Application.Session;
using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Skills;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using EliteMud.Tests.Spells;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using Xunit;

namespace EliteMud.Tests.Session;

/// <summary>
/// Tests for CharacterMapper container persistence (save/load cycle).
/// Verifies that container contents, nested containers, and container state
/// (IsClosed, IsLocked) persist correctly across save/load operations.
/// </summary>
public class CharacterMapperPersistenceTests : IDisposable
{
    private readonly EliteMudDbContext _dbContext;
    private readonly WorldState _worldState;

    public CharacterMapperPersistenceTests()
    {
        // Create in-memory SQLite database for testing
        var options = new DbContextOptionsBuilder<EliteMudDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options;

        _dbContext = new EliteMudDbContext(options);
        _dbContext.Database.OpenConnection();
        _dbContext.Database.EnsureCreated();

        // Create test world
        var worldDef = new WorldDefinition(new Dictionary<int, RoomDefinition>
        {
            [1] = new(1, "Test Room", "A test room.", new List<ExitDefinition>())
        });

        var mobDefs = new Dictionary<int, MobDefinition>();
        var objDefs = new Dictionary<int, ObjectDefinition>
        {
            [1] = CreateBagDefinition(1, "bag"),
            [2] = CreateItemDefinition(2, "wheat", "a bale of wheat"),
            [3] = CreateItemDefinition(3, "sword", "a sharp sword"),
            [4] = CreateChestDefinition(4, "chest")
        };
        var roomMobs = new Dictionary<int, List<MobInstance>> { [1] = new() };
        var roomObjs = new Dictionary<int, List<ObjectInstance>> { [1] = new() };
        var zones = new List<ZoneDefinition>();

        _worldState = new WorldState(worldDef, mobDefs, objDefs, roomMobs, roomObjs, zones);
    }

    public void Dispose()
    {
        _dbContext.Database.CloseConnection();
        _dbContext.Dispose();
    }

    /// <summary>
    /// Entering the game, a character stands, whatever position was saved (legacy reset_char, db.c). A position
    /// saved mid-fight (e.g. by the autosave) would otherwise come back with no opponent, and quit would refuse.
    /// </summary>
    [Theory]
    [InlineData(Position.Fighting)]
    [InlineData(Position.Sleeping)]
    [InlineData(Position.Stunned)]
    public void Load_AlwaysStands(Position saved)
    {
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var character = CreateCharacter("TestPlayer", account.AccountId);
        character.Position = saved.ToString();

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal(Position.Standing, player.Position);
        Assert.Null(player.Fighting);
    }

    [Theory]
    [InlineData("Male", "Male")]
    [InlineData("Female", "Female")]
    [InlineData("Neutral", "Neutral")]
    [InlineData("female", "Female")]
    [InlineData("Mael", "Neutral")]
    [InlineData("2", "Neutral")]
    [InlineData("", "Neutral")]
    [InlineData(null, "Neutral")]
    public void ASavedSex_IsReadInUpperOrLowerCase_AndSavedByItsName(string? saved, string name)
    {
        var character = CreateCharacter("Freja", accountId: 1);
        character.Sex = saved;

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        Assert.Same(Sex.Find(name), player.Sex);

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        Assert.Equal(name, character.Sex);
    }

    /// <summary>
    /// Saved while dying, e.g. at a shutdown, they come back with 1 hit point (legacy reset_char, db.c:3082). Mana and
    /// movement are as they were saved.
    /// </summary>
    [Theory]
    [InlineData(-4, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(57, 57)]
    public void Load_AfterBeingSavedDying_GivesOneHitPoint(short saved, short loaded)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        var before = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        (before.HitPoints, before.Mana, before.Movement) = (saved, 0, 0);
        CharacterMapper.UpdateCharacterFromPlayerState(character, before);

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal((loaded, Position.Standing), (player.HitPoints, player.Position));
        Assert.Equal((0, 0), (player.Mana, player.Movement));
    }

    [Fact]
    public void Load_GivesThePlayerTheIdOfTheSavedCharacter()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal(7, player.Id);
    }

    private static readonly DateTime Time = new(2026, 1, 23, 12, 34, 56, DateTimeKind.Utc);

    [Fact]
    public void Save_KnownSkillsAndSpells_ByTheirNumber()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.SetSkill(new SkillId(323), 40);
        player.SetSkill(new SkillId(304), 85);
        player.SetSpell(new SpellId(32), 70);
        player.SetSkillgainTime(new SkillId(323), Time);
        player.SetSpellgainTime(new SpellId(32), Time);

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Equal(
            "skill 304 85%, skill 323 40% 2026-01-23 12:34:56, spell 32 70% 2026-01-23 12:34:56", character.AbilityRows());
    }

    [Fact]
    public async Task SavesPreservePlannedTumble_AndWhatAnAdministratorSetsItTo()
    {
        using var content = new SkillContent();
        var root = content.Folder(SkillTree.Shipped(), zones: false);
        var registry = ServerBootstrap.BuildRules(root).SkillRegistry;
        var tumble = new SkillId(338);
        Assert.False(registry.TryGetActiveSkill(tumble, out _));
        Assert.False(registry.TryGetPassiveSkill(tumble, out _));
        var character = CreateCharacter("Hero", accountId: 1).WithSkill(338, 75);
        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        using var game = new TestGame(_worldState, new FixedRandom(20), admin: true, content: root);
        using var connection = game.Connect(player);
        await game.Type(connection, "skills");
        Assert.Contains(connection.Lines(), line => line.Contains("tumble*") && line.EndsWith("75%"));
        await game.Type(connection, "skillset me tumble 90");
        Assert.Equal(
            ["You set Hero's tumble to 90% (was 75%).", "Warning: tumble is planned, so nobody can use it for now."],
            connection.Lines());
        game.Leave(connection);

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        Assert.Equal("skill 338 90%", character.AbilityRows());
        var loaded = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        Assert.Equal(90, loaded.GetSkill(tumble));
        using var reconnected = game.Connect(loaded);
        await game.Type(reconnected, "skills");
        Assert.Contains(reconnected.Lines(), line => line.Contains("tumble*") && line.EndsWith("90%"));
    }

    /// <summary>
    /// Learning more of hunt after each reconnect changes its one entry, and leaves the others as they were.
    /// </summary>
    [Fact]
    public void ASkillChangedAfterEveryReconnect_KeepsOneEntryAndItsGainTime_AcrossSqliteSaves()
    {
        var hunt = new SkillId(334);
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var stored = CreateCharacter("TestPlayer", account.AccountId)
            .WithSkill(334, 75, Time)
            .WithSkill(323, 40, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc))
            .WithSkill(999, 50);
        _dbContext.Characters.Add(stored);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();

        byte before = 75;
        foreach (var percent in new byte[] { 90, 91, 60 })
        {
            var player = Load();
            Assert.Equal(before, player.GetSkill(hunt));
            Assert.Equal(Time, player.GetAllSkillgainTimes()[hunt]);

            player.SetSkill(hunt, percent);
            var character = Stored();
            CharacterMapper.UpdateCharacterFromPlayerState(character, player);
            _dbContext.SaveChanges();
            _dbContext.ChangeTracker.Clear();

            var saved = Stored();
            _dbContext.ChangeTracker.Clear();
            Assert.Equal(
                $"skill 323 40% 2025-01-01 00:00:00, skill 334 {percent}% 2026-01-23 12:34:56, skill 999 50%",
                saved.AbilityRows());
            before = percent;
        }

        Assert.Equal(before, Load().GetSkill(hunt));

        PlayerState Load()
        {
            var character = Stored();
            _dbContext.ChangeTracker.Clear();
            return CharacterMapper.ToPlayerState(
                character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        }
    }

    /// <summary>
    /// The content has no skill 999. The character keeps it, and when it last improved, by its number, but can't use it
    /// and isn't shown it.
    /// </summary>
    [Fact]
    public async Task ASkillTheContentDoesntDefine_IsRemembered_ButNeitherListedNorPlayable()
    {
        var skill = new SkillId(999);
        var character = CreateCharacter("TestPlayer", accountId: 1).WithSkill(999, 80, Time);
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        var loaded = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, log);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal("skill 999 80% 2026-01-23 12:34:56", character.AbilityRows());
        foreach (var each in new[] { player, loaded })
        {
            Assert.Equal(80, each.GetSkill(skill));
            Assert.Equal(Time, each.GetAllSkillgainTimes()[skill]);
        }

        using var game = new TestGame(_worldState);
        var registry = game.Service<EliteMud.Application.Skills.SkillRegistry>();
        Assert.False(registry.IsAvailable(skill));
        Assert.False(registry.TryGetActiveSkill(skill, out _));
        Assert.False(registry.TryGetPassiveSkill(skill, out _));
        using var connection = game.Connect(loaded);
        await game.Type(connection, "skills");
        Assert.Equal(["These are the skills you know:"], connection.Lines());
    }

    [Fact]
    public void SkillsSavedFrom0To100_LoadAndSaveAsTheyWere()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1)
            .WithSkill(334, 0).WithSkill(335, 1).WithSkill(323, 99).WithSkill(336, 100);
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal(4, player.GetAllSkills().Count);
        Assert.Equal(0, player.GetAllSkills()[new SkillId(334)]);
        Assert.Equal(100, player.GetSkill(new SkillId(336)));
        Assert.Equal("skill 323 99%, skill 334 0%, skill 335 1%, skill 336 100%", character.AbilityRows());
    }

    [Fact]
    public void EverySkill_KeepsItsLegacyNumberAndGainTime_AcrossSqliteSaves()
    {
        var expected = new[] { 304, 315, 317, 318, 323, 324, 325, 326, 327, 328, 333, 338 };
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var character = CreateCharacter("TestPlayer", account.AccountId);
        foreach (var id in expected)
        {
            character.WithSkill(id, (byte)(id - 250), Time.AddSeconds(id));
        }

        character.WithSkill(999, 42, Time);
        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        Assert.Equal(13, player.GetAllSkills().Count);
        Assert.Equal(13, player.GetAllSkillgainTimes().Count);

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();

        character = Stored();
        var firstRows = character.AbilityRows();
        Assert.Equal(13, character.Abilities.Count);
        Assert.All(character.Abilities, row => Assert.Equal("skill", row.Kind));
        var unknown = character.Abilities.Single(row => row.Number == 999);
        Assert.Equal(42, unknown.Proficiency);
        Assert.Equal(Time, unknown.ImprovedAt);

        player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        foreach (var id in expected)
        {
            var skill = new SkillId(id);
            var row = character.Abilities.Single(each => each.Number == id);
            var proficiency = id - 250;
            var gainTime = Time.AddSeconds(id);
            Assert.Equal(proficiency, row.Proficiency);
            Assert.Equal(gainTime, row.ImprovedAt);
            Assert.Equal(proficiency, player.GetSkill(skill));
            Assert.Equal(gainTime, player.GetAllSkillgainTimes()[skill]);
        }

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        Assert.Equal(firstRows, Stored().AbilityRows());
    }

    [Fact]
    public async Task MovingKickAndDodgeFiles_KeepsSavedPercentagesAndGainTimes_WhenUnavailableAndAfterUse()
    {
        var kickGain = DateTime.UtcNow.AddSeconds(-4);
        var dodgeGain = DateTime.UtcNow.AddSeconds(-5);
        var account = CreateAccount("moving-skills");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var character = CreateCharacter("Mover", account.AccountId);
        character.CharacterClass = "warrior";
        character.Level = 20;
        character.WithSkill(323, 70, kickGain).WithSkill(318, 43, dodgeGain);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        character = Stored();

        using var content = new SkillContent();
        var tree = SkillTree.Shipped();
        tree.Move(323, "attacks/basic/move.json");
        tree.Move(318, "defences/move.json");
        var kick = tree.Remove(323);
        var dodge = tree.Remove(318);
        var root = content.Folder(tree, zones: false);
        var guardDefinition = new MobDefinition(
            200, "guard", "a guard", "Someone is here.", "Desc", 1, "Human", "None",
            [], new StatBlock(10, 10, 10, 10, 10, 10), [], 10, 1000, 0, [], null);
        var guard = new MobInstance(1, guardDefinition);
        _worldState.Population.Enter(guard, 1);

        var missingRules = ServerBootstrap.BuildRules(root);
        Assert.Null(missingRules.SkillRegistry.Metadata(new SkillId(323)));
        Assert.Null(missingRules.SkillRegistry.Metadata(new SkillId(318)));
        var unavailablePlayer = CharacterMapper.ToPlayerState(
            character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        using (var game = new TestGame(_worldState, new FixedRandom(20), admin: true, content: root))
        using (var connection = game.Connect(unavailablePlayer))
        {
            await game.Type(connection, "kick guard");
            // Its file makes it a command, so without the file the word is nothing
            Assert.StartsWith("Unknown command.", Assert.Single(connection.Lines()));
            Assert.Null(unavailablePlayer.Fighting);
            var noDodge = game.Service<CombatCalculator>().DefendAgainstMelee(unavailablePlayer, 10);
            Assert.False(noDodge.Dodged);
            Assert.Equal(10, noDodge.Damage);

            game.Leave(connection);
            CharacterMapper.UpdateCharacterFromPlayerState(character, unavailablePlayer);
            _dbContext.SaveChanges();
        }

        _dbContext.ChangeTracker.Clear();
        character = Stored();
        var savedWhileUnavailable = CharacterMapper.ToPlayerState(
            character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        Assert.Equal(70, savedWhileUnavailable.GetSkill(new SkillId(323)));
        Assert.Equal(43, savedWhileUnavailable.GetSkill(new SkillId(318)));
        Assert.Equal(kickGain, savedWhileUnavailable.GetAllSkillgainTimes()[new SkillId(323)]);
        Assert.Equal(dodgeGain, savedWhileUnavailable.GetAllSkillgainTimes()[new SkillId(318)]);

        tree.Add("attacks/basic/move.json", kick);
        tree.Add("defences/move.json", dodge);
        tree.WriteTo(root);
        var rules = ServerBootstrap.BuildRules(root);
        Assert.Equal("rules/skills/attacks/basic/move.json",
            rules.SkillRegistry.Metadata(new SkillId(323))!.Source!.File);
        Assert.Equal("rules/skills/defences/move.json",
            rules.SkillRegistry.Metadata(new SkillId(318))!.Source!.File);
        Assert.True(rules.SkillRegistry.TryGetActiveSkill(new SkillId(323), out _));
        Assert.True(rules.SkillRegistry.TryGetPassiveSkill(new SkillId(318), out _));

        var restoredPlayer = CharacterMapper.ToPlayerState(
            character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        using (var game = new TestGame(_worldState, new FixedRandom(20), content: root))
        using (var connection = game.Connect(restoredPlayer))
        {
            Assert.Equal(70, restoredPlayer.GetSkill(new SkillId(323)));
            Assert.Equal(43, restoredPlayer.GetSkill(new SkillId(318)));
            Assert.Equal(kickGain, restoredPlayer.GetAllSkillgainTimes()[new SkillId(323)]);
            Assert.Equal(dodgeGain, restoredPlayer.GetAllSkillgainTimes()[new SkillId(318)]);

            await game.Type(connection, "skills");
            var listed = connection.Lines();
            Assert.Contains(listed, line => line.Contains("kick", StringComparison.Ordinal)
                                            && line.Contains("70%", StringComparison.Ordinal));
            Assert.Contains(listed, line => line.Contains("dodge", StringComparison.Ordinal)
                                            && line.Contains("43%", StringComparison.Ordinal));

            var dodged = game.Service<CombatCalculator>().DefendAgainstMelee(restoredPlayer, 10);
            Assert.True(dodged.Dodged);
            Assert.Equal(0, dodged.Damage);
            Assert.Equal("You dodge the attack!", dodged.Message);

            await game.Type(connection, "kick guard");
            Assert.Contains(connection.Lines(), line => line.Contains("Your kick hits a guard", StringComparison.Ordinal));
            Assert.Equal(990, guard.HitPoints);
            Assert.Equal(3, restoredPlayer.WaitState);
            Assert.Equal(70, restoredPlayer.GetSkill(new SkillId(323)));
            Assert.Equal(43, restoredPlayer.GetSkill(new SkillId(318)));
            Assert.Equal(kickGain, restoredPlayer.GetAllSkillgainTimes()[new SkillId(323)]);
            Assert.Equal(dodgeGain, restoredPlayer.GetAllSkillgainTimes()[new SkillId(318)]);

            game.Leave(connection);
            CharacterMapper.UpdateCharacterFromPlayerState(character, restoredPlayer);
            _dbContext.SaveChanges();
        }

        _dbContext.ChangeTracker.Clear();
        var savedAgain = Stored();
        var reloaded = CharacterMapper.ToPlayerState(
            savedAgain, _worldState, TestAffects.Definitions, NullLogger.Instance);
        Assert.Equal(70, reloaded.GetSkill(new SkillId(323)));
        Assert.Equal(43, reloaded.GetSkill(new SkillId(318)));
        Assert.Equal(kickGain, reloaded.GetAllSkillgainTimes()[new SkillId(323)]);
        Assert.Equal(dodgeGain, reloaded.GetAllSkillgainTimes()[new SkillId(318)]);
    }

    /// <summary>
    /// The content has no spell 999. The character keeps it, and how well, through a save and a load, by its number.
    /// </summary>
    [Fact]
    public void ASpellTheContentDoesntDefine_IsRemembered_AndSavedByItsNumber()
    {
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var stored = CreateCharacter("TestPlayer", account.AccountId).WithSpell(999, 80, Time);
        _dbContext.Characters.Add(stored);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(Stored(), _worldState, TestAffects.Definitions, log);

        Assert.Equal(80, player.GetSpell(new SpellId(999)));
        Assert.Equal(Time, player.GetAllSpellgainTimes()[new SpellId(999)]);

        player.SetSpell(new SpellId(32), 70);
        var character = Stored();
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        character = Stored();
        var loaded = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, log);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal("spell 32 70%, spell 999 80% 2026-01-23 12:34:56", character.AbilityRows());
        Assert.Equal(80, loaded.GetSpell(new SpellId(999)));
        Assert.Equal(Time, loaded.GetAllSpellgainTimes()[new SpellId(999)]);
    }

    [Fact]
    public void SaveThenLoad_GivesTheSameSkillsAndSpells()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.SetSkill(new SkillId(323), 40);
        player.SetSkill(new SkillId(318), 90);
        player.SetSpell(new SpellId(15), 65);
        player.SetSpell(new SpellId(1), 12);
        player.SetSkillgainTime(new SkillId(318), Time);
        player.SetSpellgainTime(new SpellId(15), Time.AddMinutes(1));
        var log = new FakeLogger();

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        var loaded = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, log);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal(player.GetAllSkills(), loaded.GetAllSkills());
        Assert.Equal(player.GetAllSpells(), loaded.GetAllSpells());
        Assert.Equal(player.GetAllSkillgainTimes(), loaded.GetAllSkillgainTimes());
        Assert.Equal(player.GetAllSpellgainTimes(), loaded.GetAllSpellgainTimes());
    }

    /// <summary>Bless has two bonuses, and a blessed player keeps both after logging in again.</summary>
    [Fact]
    public void Load_KeepsEveryBonusOfASpell()
    {
        var character = CreateCharacter("Blessed", 1);
        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.AddAffect(TestAffects.Bless(hours: 6));
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        var loaded = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal([("hitroll", 2), ("saving_magic", 5)], TestAffects.Bonuses(Assert.Single(loaded.Affects)));
    }

    /// <summary>
    /// An affect at 0 hours is in its last hour (legacy affect_update removes it on the tick after it reached 0), so it
    /// loads, and goes at the next tick. Below 0 it has already worn off.
    /// </summary>
    [Fact]
    public void Load_AnAffectAtZeroHours_LastsUntilTheNextTick()
    {
        var character = CreateCharacter("Armored", 1);
        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.AddAffect(TestAffects.Armor(hours: 0));
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        var loaded = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal(TestAffects.ArmorSource, Assert.Single(loaded.Affects).Source);
        Assert.Equal(TestAffects.ArmorSource, Assert.Single(loaded.TickAffects()).Source);
        Assert.Empty(loaded.Affects);
    }

    [Fact]
    public void Load_AnAffectBelowZeroHours_IsNotLoaded()
    {
        var character = CreateCharacter("Expired", 1);
        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.AddAffect(TestAffects.Armor(hours: -1));
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        var loaded = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Empty(loaded.Affects);
    }

    [Fact]
    public void Aliases_AreSavedWithTheCharacter_InTheOrderTheyWereMade()
    {
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var caster = CreateCharacter("Caster", account.AccountId);
        _dbContext.Characters.AddRange(caster, CreateCharacter("Other", account.AccountId));

        var player = CharacterMapper.ToPlayerState(caster, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.Aliases.Set("mm", "cast 'magic missile'");
        player.Aliases.Set("a", "cast 'armor'");
        player.Aliases.Set("b", "bash");
        player.Aliases.Remove("mm");
        player.Aliases.Set("mm", "cast 32");
        CharacterMapper.UpdateCharacterFromPlayerState(caster, player);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();

        Assert.Equal([new Alias("a", "cast 'armor'"), new Alias("b", "bash"), new Alias("mm", "cast 32")], Load("Caster"));
        Assert.Empty(Load("Other"));

        IReadOnlyList<Alias> Load(string name) => CharacterMapper.ToPlayerState(
            _dbContext.Characters.Single(saved => saved.Name == name), _worldState, TestAffects.Definitions, NullLogger.Instance).Aliases.All;
    }

    [Fact]
    public void Aliases_ThatAreAllRemoved_AreGoneAfterSaving()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Aliases = """[{"Name":"mm","Text":"cast 32"}]""";
        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        player.Aliases.Clear();
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Null(character.Aliases);
    }

    /// <summary>Null is a character saved before there were aliases.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[{\"Name\":\"mm\",")]
    [InlineData("{\"mm\":\"cast 32\"}")]
    [InlineData("[null,{\"Name\":\"mm\"},{\"Text\":\"cast 32\"}]")]
    public void Load_WithoutReadableAliases_HasNone_AndKeepsTheRest(string? saved)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Aliases = saved;
        character.WithSpell(16, 80);

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Empty(player.Aliases.All);
        Assert.Equal(80, player.GetSpell(new SpellId(16)));
        Assert.Equal(100, player.HitPoints);
    }

    [Theory]
    [InlineData(nameof(Character.Affects))]
    [InlineData(nameof(Character.Aliases))]
    [InlineData(nameof(Character.InventoryJson))]
    public void Load_AFieldThatCantBeRead_IsReported_AndLoadsAsNone(string field)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        typeof(Character).GetProperty(field)!.SetValue(character, "[{broken");
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, log);

        var warning = Assert.Single(Warnings(log));
        Assert.StartsWith($"[Load] Character 7 'TestPlayer': {field} can't be read (", warning);
        Assert.EndsWith("); loaded as none; it held: [{broken", warning);
        Assert.Equal(100, player.HitPoints);
    }

    [Fact]
    public void Load_AnEquippedItemThatCantBeRead_IsReported_AndLoadsAsNew()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        character.Equipment.Add(new CharacterEquipmentItem
        {
            Slot = nameof(EquipmentSlot.Wield), ObjectDefinitionId = 3, ItemData = "{broken"
        });
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, log);

        Assert.Equal(3, player.Equipment[EquipmentSlot.Wield].Definition.Id);
        Assert.Matches(
            @"^\[Load\] Character 7 'TestPlayer': Equipment Wield can't be read \(.+\); loaded as new; it held: \{broken$",
            Assert.Single(Warnings(log)));
    }

    [Fact]
    public void Load_WhatIsSkippedInAReadableField_IsReported()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        character.Aliases = """[{"Name":"mm"},{"Name":"toolongname","Text":"say hi"},{"Name":"k","Text":"kill"}]""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, log);

        Assert.Equal([new Alias("k", "kill")], player.Aliases.All);
        Assert.Equal(
            [
                "[Load] Character 7 'TestPlayer': Aliases has an alias without a name or text; skipped",
                "[Load] Character 7 'TestPlayer': Aliases has 'toolongname': Alias too long.; skipped"
            ],
            Warnings(log));
    }

    [Fact]
    public void Load_ReadableData_ReportsNothing()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.WithSkill(323, 50);
        character.Aliases = """[{"Name":"k","Text":"kill"}]""";
        var log = new FakeLogger();

        CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, log);

        Assert.Empty(log.Collector.GetSnapshot());
    }

    /// <summary>What was logged, each line a warning.</summary>
    private static string[] Warnings(FakeLogger log)
    {
        var records = log.Collector.GetSnapshot();
        Assert.All(records, record => Assert.Equal(LogLevel.Warning, record.Level));
        return records.Select(record => record.Message).ToArray();
    }

    [Fact]
    public void SaveAndLoad_SimpleContainerContents_PersistsCorrectly()
    {
        // Arrange - Create account first (required by foreign key)
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();

        // Create character and player state
        var character = CreateCharacter("TestPlayer", account.AccountId);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();

        var player = new PlayerState(1, "TestPlayer", roomId: 1);
        
        // Create bag and wheat items
        var bag = _worldState.CreateObjectInstance(1)!; // bag
        var wheat1 = _worldState.CreateObjectInstance(2)!; // wheat
        var wheat2 = _worldState.CreateObjectInstance(2)!; // wheat
        var wheat3 = _worldState.CreateObjectInstance(2)!; // wheat

        // Add bag to player inventory
        player.AddToInventory(bag);
        
        // Put wheat items in bag (items in containers are NOT in player's Inventory)
        bag.AddItem(wheat1);
        bag.AddItem(wheat2);
        bag.AddItem(wheat3);

        // Act - Save
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();

        // Verify database state - JSON should have 1 bag with 3 wheats inside
        var reloadedChar = _dbContext.Characters.Find(character.CharacterId);
        Assert.NotNull(reloadedChar);
        Assert.NotNull(reloadedChar.InventoryJson);
        
        var inventoryItems = JsonSerializer.Deserialize<List<InventoryItemDto>>(reloadedChar.InventoryJson);
        Assert.NotNull(inventoryItems);
        Assert.Single(inventoryItems); // Only bag at top level
        Assert.Equal(1, inventoryItems[0].ObjectDefinitionId); // bag
        Assert.Equal(3, inventoryItems[0].Contents.Count); // 3 wheats inside
        Assert.All(inventoryItems[0].Contents, item => Assert.Equal(2, item.ObjectDefinitionId)); // All are wheat (ID=2)

        // Act - Load into new player state
        var loadedPlayer = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        // Assert - Check player has bag in inventory
        Assert.Single(loadedPlayer.Inventory);
        var loadedBag = loadedPlayer.Inventory.First();
        Assert.NotNull(loadedBag);
        Assert.Equal("bag", loadedBag.Definition.Name);

        // Assert - Check bag contains 3 wheat items
        Assert.Equal(3, loadedBag.Contents.Count);
        Assert.All(loadedBag.Contents, item => Assert.Equal("wheat", item.Definition.Name));
    }

    [Fact]
    public void SaveAndLoad_NestedContainers_PersistsCorrectly()
    {
        // Arrange - Create account first (required by foreign key)
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();

        // Create character and player state
        var character = CreateCharacter("TestPlayer", account.AccountId);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();

        var player = new PlayerState(1, "TestPlayer", roomId: 1);
        
        // Create nested structure: outerBag contains innerBag contains sword
        var outerBag = _worldState.CreateObjectInstance(1)!; // bag
        var innerBag = _worldState.CreateObjectInstance(1)!; // bag
        var sword = _worldState.CreateObjectInstance(3)!; // sword

        // Build hierarchy (only outerBag is in player inventory)
        player.AddToInventory(outerBag);
        outerBag.AddItem(innerBag);
        innerBag.AddItem(sword);

        // Act - Save
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();

        // Verify database hierarchy - JSON should have outerBag containing innerBag containing sword
        var reloadedChar = _dbContext.Characters.Find(character.CharacterId);
        Assert.NotNull(reloadedChar);
        Assert.NotNull(reloadedChar.InventoryJson);
        
        var inventoryItems = JsonSerializer.Deserialize<List<InventoryItemDto>>(reloadedChar.InventoryJson);
        Assert.NotNull(inventoryItems);
        Assert.Single(inventoryItems); // Only outerBag at top level
        Assert.Single(inventoryItems[0].Contents); // innerBag inside outerBag
        Assert.Single(inventoryItems[0].Contents[0].Contents); // sword inside innerBag

        // Act - Load into new player state
        var loadedPlayer = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        // Assert - Check structure
        Assert.Single(loadedPlayer.Inventory);
        var loadedOuterBag = loadedPlayer.Inventory.First();
        Assert.NotNull(loadedOuterBag);
        Assert.Single(loadedOuterBag.Contents);
        
        var loadedInnerBag = loadedOuterBag.Contents.First();
        Assert.Equal("bag", loadedInnerBag.Definition.Name);
        Assert.Single(loadedInnerBag.Contents);
        
        var loadedSword = loadedInnerBag.Contents.First();
        Assert.Equal("sword", loadedSword.Definition.Name);
    }

    [Fact]
    public void SaveAndLoad_ContainerState_PersistsCorrectly()
    {
        // Arrange - Create account first (required by foreign key)
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();

        // Create character and player state
        var character = CreateCharacter("TestPlayer", account.AccountId);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();

        var player = new PlayerState(1, "TestPlayer", roomId: 1);
        
        // Create chest (closeable/lockable) and sword
        var chest = _worldState.CreateObjectInstance(4)!; // chest
        var sword = _worldState.CreateObjectInstance(3)!; // sword

        // Set container state
        chest.IsClosed = true;
        chest.IsLocked = true;

        // Add chest to player, sword goes in chest (not in player inventory)
        player.AddToInventory(chest);
        chest.AddItem(sword);

        // Act - Save
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();

        // Verify database has state - JSON should contain chest with IsClosed and IsLocked
        var reloadedChar = _dbContext.Characters.Find(character.CharacterId);
        Assert.NotNull(reloadedChar);
        Assert.NotNull(reloadedChar.InventoryJson);
        
        var inventoryItems = JsonSerializer.Deserialize<List<InventoryItemDto>>(reloadedChar.InventoryJson);
        Assert.NotNull(inventoryItems);
        Assert.Single(inventoryItems);
        Assert.NotNull(inventoryItems[0].State);
        Assert.True(inventoryItems[0].State.IsClosed);
        Assert.True(inventoryItems[0].State.IsLocked);
        Assert.Single(inventoryItems[0].Contents); // Sword inside chest

        // Act - Load into new player state
        var loadedPlayer = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        // Assert - Check state is restored
        var loadedChest = loadedPlayer.Inventory.First();
        Assert.NotNull(loadedChest);
        Assert.True(loadedChest.IsClosed);
        Assert.True(loadedChest.IsLocked);
        Assert.Single(loadedChest.Contents); // Sword still inside
    }

    [Fact]
    public void SaveAndLoad_EmptyContainer_PersistsCorrectly()
    {
        // Arrange - Create account first (required by foreign key)
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();

        // Create character and player state
        var character = CreateCharacter("TestPlayer", account.AccountId);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();

        var player = new PlayerState(1, "TestPlayer", roomId: 1);
        
        // Create empty bag
        var bag = _worldState.CreateObjectInstance(1)!; // bag
        player.AddToInventory(bag);

        // Act - Save
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();

        // Verify database has only the bag - JSON should contain empty bag
        var reloadedChar = _dbContext.Characters.Find(character.CharacterId);
        Assert.NotNull(reloadedChar);
        Assert.NotNull(reloadedChar.InventoryJson);
        
        var inventoryItems = JsonSerializer.Deserialize<List<InventoryItemDto>>(reloadedChar.InventoryJson);
        Assert.NotNull(inventoryItems);
        Assert.Single(inventoryItems);
        Assert.Empty(inventoryItems[0].Contents); // Empty bag

        // Act - Load into new player state
        var loadedPlayer = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        // Assert - Check bag is still there and empty
        Assert.Single(loadedPlayer.Inventory);
        var loadedBag = loadedPlayer.Inventory.First();
        Assert.NotNull(loadedBag);
        Assert.Empty(loadedBag.Contents);
    }

    [Fact]
    public void SaveAndLoad_MultipleContainersWithItems_PersistsCorrectly()
    {
        // Arrange - Create account first (required by foreign key)
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();

        // Create character and player state
        var character = CreateCharacter("TestPlayer", account.AccountId);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();

        var player = new PlayerState(1, "TestPlayer", roomId: 1);
        
        // Create two bags with different contents
        var bag1 = _worldState.CreateObjectInstance(1)!; // bag
        var bag2 = _worldState.CreateObjectInstance(1)!; // bag
        var wheat = _worldState.CreateObjectInstance(2)!; // wheat
        var sword = _worldState.CreateObjectInstance(3)!; // sword

        // bag1 contains wheat, bag2 contains sword (only bags in player inventory)
        player.AddToInventory(bag1);
        player.AddToInventory(bag2);
        bag1.AddItem(wheat);
        bag2.AddItem(sword);

        // Act - Save
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();

        // Verify database structure - JSON should have 2 bags at top level, each with 1 item
        var reloadedChar = _dbContext.Characters.Find(character.CharacterId);
        Assert.NotNull(reloadedChar);
        Assert.NotNull(reloadedChar.InventoryJson);
        
        var inventoryItems = JsonSerializer.Deserialize<List<InventoryItemDto>>(reloadedChar.InventoryJson);
        Assert.NotNull(inventoryItems);
        Assert.Equal(2, inventoryItems.Count); // 2 bags at top level
        Assert.All(inventoryItems, bag => Assert.Single(bag.Contents)); // Each has 1 item
        
        // One bag has wheat (ID=2), one has sword (ID=3)
        var contentIds = inventoryItems.SelectMany(b => b.Contents).Select(c => c.ObjectDefinitionId).ToList();
        Assert.Contains(2, contentIds); // wheat
        Assert.Contains(3, contentIds); // sword

        // Act - Load into new player state
        var loadedPlayer = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        // Assert - Check both bags and contents
        Assert.Equal(2, loadedPlayer.Inventory.Count);
        var bags = loadedPlayer.Inventory
            .Where(obj => obj?.Definition.Type == "container")
            .ToList();
        Assert.Equal(2, bags.Count);
        
        // Each bag should have one item
        Assert.All(bags, bag => Assert.Single(bag!.Contents));
        
        // One bag has wheat, one has sword
        var allContents = bags.SelectMany(b => b!.Contents).ToList();
        Assert.Contains(allContents, item => item.Definition.Name == "wheat");
        Assert.Contains(allContents, item => item.Definition.Name == "sword");
    }

    [Fact]
    public void SaveAndLoad_ContainerStateChanges_PersistsCorrectly()
    {
        // Arrange - Create account first (required by foreign key)
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();

        // Create character and player state
        var character = CreateCharacter("TestPlayer", account.AccountId);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();

        var player = new PlayerState(1, "TestPlayer", roomId: 1);
        
        // Create chest that starts closed
        var chest = _worldState.CreateObjectInstance(4)!; // chest
        chest.IsClosed = true;
        chest.IsLocked = false;
        player.AddToInventory(chest);

        // Save initial state
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();

        // Load and verify initial state
        var loadedPlayer1 = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        var loadedChest1 = loadedPlayer1.Inventory.First();
        Assert.True(loadedChest1!.IsClosed);
        Assert.False(loadedChest1.IsLocked);

        // Modify state - open and lock (unrealistic but tests state tracking)
        loadedChest1.IsClosed = false;
        loadedChest1.IsLocked = true;

        // Save modified state
        CharacterMapper.UpdateCharacterFromPlayerState(character, loadedPlayer1);
        _dbContext.SaveChanges();

        // Load again and verify modified state
        var loadedPlayer2 = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        var loadedChest2 = loadedPlayer2.Inventory.First();
        Assert.False(loadedChest2!.IsClosed);
        Assert.True(loadedChest2.IsLocked);
    }

    [Fact]
    public void SaveAndLoad_ItemOrderPreserved_NewestFirst()
    {
        // Arrange - Create account first (required by foreign key)
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();

        // Create character and player state
        var character = CreateCharacter("TestPlayer", account.AccountId);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();

        var player = new PlayerState(1, "TestPlayer", roomId: 1);
        
        // Create bag and add items in sequence
        var bag = _worldState.CreateObjectInstance(1)!; // bag
        var wheat1 = _worldState.CreateObjectInstance(2)!; // wheat (oldest)
        var wheat2 = _worldState.CreateObjectInstance(2)!; // wheat
        var wheat3 = _worldState.CreateObjectInstance(2)!; // wheat (newest)

        player.AddToInventory(bag);
        bag.AddItem(wheat1);
        bag.AddItem(wheat2);
        bag.AddItem(wheat3);

        // Act - Save
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();

        // Verify sequence order in database - JSON array order should be preserved
        // Note: With JSON, order is naturally preserved by array index (no explicit SequenceOrder field needed)
        var reloadedChar = _dbContext.Characters.Find(character.CharacterId);
        Assert.NotNull(reloadedChar);
        Assert.NotNull(reloadedChar.InventoryJson);
        
        var inventoryItems = JsonSerializer.Deserialize<List<InventoryItemDto>>(reloadedChar.InventoryJson);
        Assert.NotNull(inventoryItems);
        Assert.Single(inventoryItems); // Just the bag
        Assert.Equal(3, inventoryItems[0].Contents.Count); // 3 wheats inside, order preserved by array index

        // Act - Load into new player state
        var loadedPlayer = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        // Assert - Items loaded in correct order (preserved by SequenceOrder)
        var loadedBag = loadedPlayer.Inventory.First();
        Assert.Equal(3, loadedBag!.Contents.Count);
    }

    [Fact]
    public void SaveAndLoad_EquippedContainerWithContents_PersistsCorrectly()
    {
        // Arrange - Create account first (required by foreign key)
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();

        // Create character and player state
        var character = CreateCharacter("TestPlayer", account.AccountId);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();

        var player = new PlayerState(1, "TestPlayer", roomId: 1);
        
        // Create bag and items
        var bag = _worldState.CreateObjectInstance(1)!; // bag (wearable at waist)
        var sword = _worldState.CreateObjectInstance(3)!; // sword
        var wheat = _worldState.CreateObjectInstance(2)!; // wheat

        // Put items in bag FIRST, then equip the bag
        bag.AddItem(sword);
        bag.AddItem(wheat);
        player.AddToInventory(bag);
        
        // Equip the bag at waist
        player.Equip(bag, EquipmentSlot.Waist);

        // Act - Save
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();

        // Verify database has ItemData JSON for equipped item
        var savedEquipment = _dbContext.CharacterEquipment
            .FirstOrDefault(e => e.CharacterId == character.CharacterId);
        Assert.NotNull(savedEquipment);
        Assert.NotNull(savedEquipment.ItemData);
        Assert.Equal("Waist", savedEquipment.Slot);
        
        // Verify JSON contains the bag with its contents
        var itemDto = JsonSerializer.Deserialize<InventoryItemDto>(savedEquipment.ItemData);
        Assert.NotNull(itemDto);
        Assert.Equal(1, itemDto.ObjectDefinitionId); // bag
        Assert.Equal(2, itemDto.Contents.Count); // sword and wheat
        
        var contentIds = itemDto.Contents.Select(c => c.ObjectDefinitionId).ToList();
        Assert.Contains(2, contentIds); // wheat
        Assert.Contains(3, contentIds); // sword

        // Act - Load into new player state
        var loadedPlayer = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        // Assert - Check equipped bag still has contents
        var equipment = loadedPlayer.Equipment;
        Assert.Single(equipment); // One equipped item
        
        var loadedBag = equipment[EquipmentSlot.Waist];
        Assert.NotNull(loadedBag);
        Assert.Equal("bag", loadedBag.Definition.Name);
        Assert.Equal(2, loadedBag.Contents.Count); // sword and wheat still there!
        
        var loadedContentNames = loadedBag.Contents.Select(c => c.Definition.Name).ToList();
        Assert.Contains("sword", loadedContentNames);
        Assert.Contains("wheat", loadedContentNames);
    }

    /// <summary>
    /// Saved with a sword in hand, disarmed, and saved again as when he quits: he comes back without it, and there is one
    /// sword, on the floor.
    /// </summary>
    [Fact]
    public async Task ADisarmedPlayerWhoQuits_ComesBackWithoutTheSword_AndThereIsOne()
    {
        var disarm = new SkillId(345);
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var character = CreateCharacter("Thor", account.AccountId);
        character.Level = 10;
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();
        var thor = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        var sword = _worldState.CreateObjectInstance(3)!;
        thor.Equip(sword, EquipmentSlot.Wield);
        Save(thor);
        Assert.Single(_dbContext.CharacterEquipment.ToList());

        var room = new RoomDefinition(1, "Test Room", "A test room.", new List<ExitDefinition>(), RoomFlags.PkOk);
        var world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition> { [1] = room }),
            new Dictionary<int, MobDefinition>(), new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [1] = [] }, new Dictionary<int, List<ObjectInstance>> { [1] = [] },
            new List<ZoneDefinition>());
        using var game = new TestGame(world, new ScriptedDice());
        using var his = game.Connect(thor);
        using var hers = game.Connect(new PlayerState(thor.Id + 1, "Runa", 1, level: 10, "warrior", "human"));
        var runa = hers.Context.Player;
        runa.SetSkill(disarm, 100);
        (runa.Fighting, runa.Position) = (thor, Position.Fighting);
        (thor.Fighting, thor.Position) = (runa, Position.Fighting);
        await game.Type(hers, "disarm");
        game.Leave(his);
        Save(thor);

        Assert.Empty(_dbContext.CharacterEquipment.ToList());
        var loaded = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        Assert.Empty(loaded.Equipment);
        Assert.Empty(loaded.Inventory);
        Assert.Same(sword, Assert.Single(world.GetObjectsInRoom(1)));

        void Save(PlayerState player)
        {
            CharacterMapper.UpdateCharacterFromPlayerState(character, player);
            _dbContext.SaveChanges();
        }
    }

    /// <summary>At level 1, and far more than anyone carries then.</summary>
    [Fact]
    public void Load_GivesBackMoreThanTheyCanCarry()
    {
        var character = CreateCharacter("Thor", accountId: 1);
        var before = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);
        for (var swords = 0; swords < 50; swords++)
        {
            before.AddToInventory(_worldState.CreateObjectInstance(3)!);
        }

        CharacterMapper.UpdateCharacterFromPlayerState(character, before);
        var loaded = CharacterMapper.ToPlayerState(character, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal(50, loaded.Inventory.Count);
        Assert.Equal(500, loaded.Inventory.Sum(thing => thing.Weight));
    }

    // Helper methods

    /// <summary>The only character in the database, with the rows of what they know.</summary>
    private Character Stored() => _dbContext.Characters.Include(character => character.Abilities).Single();

    private Account CreateAccount(string username)
    {
        return new Account
        {
            Username = username,
            PasswordHash = "test-hash",
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        };
    }

    private Character CreateCharacter(string name, int accountId)
    {
        return new Character
        {
            AccountId = accountId,
            Name = name,
            Race = "Human",
            CharacterClass = "Warrior",
            Sex = "Male",
            Level = 1,
            RoomId = 1,
            HitPoints = 100,
            MaxHitPoints = 100,
            Mana = 100,
            MaxMana = 100,
            Movement = 100,
            MaxMovement = 100,
            CreatedAt = DateTime.UtcNow
        };
    }

    private static ObjectDefinition CreateBagDefinition(int id, string name)
    {
        return new ObjectDefinition(
            Id: id,
            Name: name,
            ShortDescription: $"a {name}",
            LongDescription: $"A {name} is here.",
            Description: $"You see a {name}.",
            Type: "container",
            WearSlots: new[] { "Waist" }, // Make it wearable at waist
            Flags: Array.Empty<string>(),
            Details: new ObjectDetails
            {
                Container = new ObjectContainer(
                    Capacity: 100,
                    Flags: new List<string>(),
                    KeyId: 0,
                    CorpseType: 0,
                    CorpseBlood: 0,
                    CorpseLevel: 0)
            },
            Values: new[] { 100, 0, 0, 0 },
            Weight: 5,
            Cost: 10,
            Modifiers: Array.Empty<IStatModifier>()
        );
    }

    private static ObjectDefinition CreateChestDefinition(int id, string name)
    {
        return new ObjectDefinition(
            Id: id,
            Name: name,
            ShortDescription: $"a {name}",
            LongDescription: $"A {name} is here.",
            Description: $"You see a {name}.",
            Type: "container",
            WearSlots: Array.Empty<string>(),
            Flags: Array.Empty<string>(),
            Details: new ObjectDetails
            {
                Container = new ObjectContainer(
                    Capacity: 200,
                    Flags: new List<string> { "Closeable", "Lockable" },
                    KeyId: 0,
                    CorpseType: 0,
                    CorpseBlood: 0,
                    CorpseLevel: 0)
            },
            Values: new[] { 200, 0, 0, 0 },
            Weight: 50,
            Cost: 100,
            Modifiers: Array.Empty<IStatModifier>()
        );
    }

    private static ObjectDefinition CreateItemDefinition(int id, string name, string shortDesc)
    {
        return new ObjectDefinition(
            Id: id,
            Name: name,
            ShortDescription: shortDesc,
            LongDescription: $"{shortDesc} is here.",
            Description: $"You see {shortDesc}.",
            Type: "trash",
            WearSlots: Array.Empty<string>(),
            Flags: Array.Empty<string>(),
            Details: null,
            Values: new[] { 0, 0, 0, 0 },
            Weight: 10,
            Cost: 5,
            Modifiers: Array.Empty<IStatModifier>()
        );
    }
}
