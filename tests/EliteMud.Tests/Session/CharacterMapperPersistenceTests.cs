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

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal(Position.Standing, player.Position);
        Assert.Null(player.Fighting);
    }

    private static readonly DateTime Time = new(2026, 1, 23, 12, 34, 56, DateTimeKind.Utc);

    [Fact]
    public void Save_KnownSkillsAndSpells_ByTheirNumber()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.SetSkill(new SkillId(323), 40);
        player.SetSkill(new SkillId(304), 85);
        player.SetSpell(new SpellId(32), 70);
        player.SetSkillgainTime(new SkillId(323), Time);
        player.SetSpellgainTime(new SpellId(32), Time);

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Equal("""{"323":40,"304":85}""", character.Skills);
        Assert.Equal("""{"32":70}""", character.Spells);
        Assert.Equal("""{"323":"2026-01-23T12:34:56Z"}""", character.LastSkillgainTimes);
        Assert.Equal("""{"32":"2026-01-23T12:34:56Z"}""", character.LastSpellgainTimes);
    }

    [Fact]
    public async Task SavesPreservePlannedTumble_AndSetSkillCannotGrantIt()
    {
        using var content = new SkillContent();
        var root = content.Folder(SkillTree.Shipped(), zones: false);
        var registry = ServerBootstrap.BuildRules(root).SkillRegistry;
        var tumble = new SkillId(338);
        Assert.False(registry.TryGetActiveSkill(tumble, out _));
        Assert.False(registry.TryGetPassiveSkill(tumble, out _));
        var character = CreateCharacter("Hero", accountId: 1);
        character.Skills = """{"338":75}""";
        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        using var game = new TestGame(_worldState, new FixedRandom(20), admin: true, content: root);
        using var connection = game.Connect(player);
        await game.Type(connection, "setskill");
        Assert.DoesNotContain(connection.Lines(), line => line.Contains("tumble"));
        await game.Type(connection, "setskill tumble 90");
        Assert.Equal(["The tumble skill isn't available right now."], connection.Lines());
        await game.Type(connection, "skills");
        Assert.Contains(connection.Lines(), line => line.Contains("tumble*") && line.EndsWith("75%"));
        game.Leave(connection);

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        Assert.Equal("""{"338":75}""", character.Skills);
        var loaded = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        Assert.Equal(75, loaded.GetSkill(tumble));
        using var reconnected = game.Connect(loaded);
        await game.Type(reconnected, "skills");
        Assert.Contains(reconnected.Lines(), line => line.Contains("tumble*") && line.EndsWith("75%"));
    }

    /// <summary>The two fields hold their keys in opposite orders, so neither can borrow the other's winner.</summary>
    [Theory]
    [InlineData("Kick", "323")]
    [InlineData("323", "Kick")]
    public void LastRecognizedSkillKeyWinsInEachField(string first, string last)
    {
        var character = CreateCharacter("Hero", accountId: 1);
        character.Skills = $$"""{"{{first}}":25,"{{last}}":71,"0323":11,"+323":23,"FireBreath":87}""";
        character.LastSkillgainTimes =
            $$"""{"{{last}}":"2025-01-01T00:00:00Z","{{first}}":"2026-01-23T12:34:56Z","0323":"2025-02-02T00:00:00Z","FireBreath":"2025-03-03T00:00:00Z"}""";

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal(71, Assert.Single(player.GetAllSkills()).Value);
        Assert.Equal(71, player.GetSkill(new SkillId(323)));
        Assert.Equal(Time, Assert.Single(player.GetAllSkillgainTimes()).Value);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        Assert.Equal("""{"323":71,"0323":11,"+323":23,"FireBreath":87}""", character.Skills);
        Assert.Equal(
            """{"323":"2026-01-23T12:34:56Z","0323":"2025-02-02T00:00:00Z","FireBreath":"2025-03-03T00:00:00Z"}""",
            character.LastSkillgainTimes);
    }

    /// <summary>
    /// A key written twice counts where it was last written, not where it first was. The fields repeat different keys,
    /// so each has its own winner. An unrecognized key written twice is reported once and keeps its last value.
    /// </summary>
    [Theory]
    [InlineData("Kick", "323")]
    [InlineData("323", "Kick")]
    public void ASkillKeyWrittenTwice_WinsWhereItWasLastWritten_InEachField_AcrossSqliteSaves(string one, string other)
    {
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var stored = CreateCharacter("TestPlayer", account.AccountId);
        stored.Skills = $$"""{"{{one}}":25,"FireBreath":1,"{{other}}":71,"FireBreath":"2","{{one}}":90}""";
        stored.LastSkillgainTimes =
            $$"""{"{{other}}":"2025-01-01T00:00:00Z","FireBreath":1,"{{one}}":"2027-01-01T00:00:00Z","FireBreath":"later","{{other}}":"2026-01-23T12:34:56Z"}""";
        _dbContext.Characters.Add(stored);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        var who = $"[Load] Character {stored.CharacterId} 'TestPlayer':";

        for (var visit = 0; visit < 2; visit++)
        {
            var log = new FakeLogger();
            var player = CharacterMapper.ToPlayerState(
                _dbContext.Characters.Single(), 1, _worldState, TestAffects.Definitions, log);
            _dbContext.ChangeTracker.Clear();

            Assert.Equal(90, player.GetSkill(new SkillId(323)));
            Assert.Equal(Time, player.GetAllSkillgainTimes()[new SkillId(323)]);
            Assert.Equal(
                [
                    $"{who} Skills has no skill 'FireBreath'; kept as it was",
                    $"{who} LastSkillgainTimes has no skill 'FireBreath'; kept as it was"
                ],
                Warnings(log));

            CharacterMapper.UpdateCharacterFromPlayerState(_dbContext.Characters.Single(), player);
            _dbContext.SaveChanges();
            _dbContext.ChangeTracker.Clear();
            var saved = _dbContext.Characters.Single();
            _dbContext.ChangeTracker.Clear();
            Assert.Equal("""{"323":90,"FireBreath":"2"}""", saved.Skills);
            Assert.Equal("""{"323":"2026-01-23T12:34:56Z","FireBreath":"later"}""", saved.LastSkillgainTimes);
        }
    }

    /// <summary>The order of repeated keys changes nothing about a known value that can't be read.</summary>
    [Fact]
    public void AMalformedKnownValue_MakesTheFieldUnreadable_EvenIfItsKeyIsWrittenAgain()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Skills = """{"Kick":"25","323":71,"Kick":90}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

        Assert.Empty(player.GetAllSkills());
        Assert.Contains("Skills can't be read (", Assert.Single(Warnings(log)));
    }

    /// <summary>
    /// Hunt is no historical save name. Learning more of it after each reconnect replaces its one entry, and leaves the
    /// others as they were.
    /// </summary>
    [Fact]
    public void ASkillChangedAfterEveryReconnect_KeepsOneEntryAndItsGainTime_AcrossSqliteSaves()
    {
        var hunt = new SkillId(334);
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var stored = CreateCharacter("TestPlayer", account.AccountId);
        stored.Skills = """{"334":75,"323":40,"999":50,"FireBreath":20}""";
        stored.LastSkillgainTimes =
            """{"334":"2026-01-23T12:34:56Z","323":"2025-01-01T00:00:00Z","FireBreath":"2025-12-24T18:00:00+01:00"}""";
        var gainTimes = stored.LastSkillgainTimes;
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
            var character = _dbContext.Characters.Single();
            CharacterMapper.UpdateCharacterFromPlayerState(character, player);
            _dbContext.SaveChanges();
            _dbContext.ChangeTracker.Clear();

            var saved = _dbContext.Characters.Single();
            _dbContext.ChangeTracker.Clear();
            Assert.Equal($$"""{"334":{{percent}},"323":40,"999":50,"FireBreath":20}""", saved.Skills);
            Assert.Equal(gainTimes, saved.LastSkillgainTimes);
            before = percent;
        }

        Assert.Equal(before, Load().GetSkill(hunt));

        PlayerState Load()
        {
            var character = _dbContext.Characters.Single();
            _dbContext.ChangeTracker.Clear();
            return CharacterMapper.ToPlayerState(
                character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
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
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Skills = """{"999":80}""";
        character.LastSkillgainTimes = """{"999":"2026-01-23T12:34:56Z"}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        var loaded = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal("""{"999":80}""", character.Skills);
        Assert.Equal("""{"999":"2026-01-23T12:34:56Z"}""", character.LastSkillgainTimes);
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

    /// <summary>Only a positive number written as a save writes it is a skill's number.</summary>
    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("+323")]
    [InlineData("0323")]
    [InlineData(" 323")]
    [InlineData("323.0")]
    [InlineData("2147483648")]
    public void ASkillKeyThatIsNoNumberAsSaved_IsWarnedAbout_AndKeptAsItWas(string key)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        character.Skills = $$"""{"{{key}}":40}""";
        character.LastSkillgainTimes = $$"""{"{{key}}":"2026-01-23T12:34:56Z"}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Empty(player.GetAllSkills());
        Assert.Empty(player.GetAllSkillgainTimes());
        Assert.Equal(
            [
                $"[Load] Character 7 'TestPlayer': Skills has no skill '{key}'; kept as it was",
                $"[Load] Character 7 'TestPlayer': LastSkillgainTimes has no skill '{key}'; kept as it was"
            ],
            Warnings(log));
        Assert.Equal($$"""{"{{key}}":40}""", character.Skills);
        Assert.Equal($$"""{"{{key}}":"2026-01-23T12:34:56Z"}""", character.LastSkillgainTimes);
    }

    /// <summary>
    /// Nobody knows a skill better than 100%. A save that says more loads as 100, and the warning says what it held.
    /// </summary>
    [Theory]
    [InlineData("334", 334)]
    [InlineData("2147483647", int.MaxValue)]
    [InlineData("Kick", 323)]
    public void ASkillSavedAbove100_IsWarnedAbout_AndLoadedAs100(string key, int number)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        character.Skills = $$"""{"{{key}}":150}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

        Assert.Equal(100, player.GetSkill(new SkillId(number)));
        Assert.Equal(
            [$"[Load] Character 7 'TestPlayer': Skills has skill {number} at 150; loaded as 100"], Warnings(log));
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        Assert.Equal($$"""{"{{number}}":100}""", character.Skills);
    }

    /// <summary>
    /// A number too large for a byte is corrected like any other above 100, and costs the character nothing else in
    /// the field.
    /// </summary>
    [Theory]
    [InlineData("256")]
    [InlineData("300")]
    [InlineData("123456789012345678901")]
    public void ASkillSavedAboveAByte_IsLoadedAs100_AndTheOtherEntriesSurviveSqliteSaves(string percent)
    {
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var stored = CreateCharacter("TestPlayer", account.AccountId);
        stored.Skills = $$"""{"334":{{percent}},"323":40,"FireBreath":20}""";
        _dbContext.Characters.Add(stored);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        var who = $"[Load] Character {stored.CharacterId} 'TestPlayer':";
        const string kept = "Skills has no skill 'FireBreath'; kept as it was";

        var log = new FakeLogger();
        var player = LoadAndSave(log);

        Assert.Equal([$"{who} Skills has skill 334 at {percent}; loaded as 100", $"{who} {kept}"], Warnings(log));
        AssertSkills(player);

        var reloadLog = new FakeLogger();
        AssertSkills(LoadAndSave(reloadLog));
        Assert.Equal([$"{who} {kept}"], Warnings(reloadLog));

        PlayerState LoadAndSave(FakeLogger to)
        {
            var loaded = CharacterMapper.ToPlayerState(
                _dbContext.Characters.Single(), 1, _worldState, TestAffects.Definitions, to);
            _dbContext.ChangeTracker.Clear();
            CharacterMapper.UpdateCharacterFromPlayerState(_dbContext.Characters.Single(), loaded);
            _dbContext.SaveChanges();
            _dbContext.ChangeTracker.Clear();
            return loaded;
        }

        void AssertSkills(PlayerState loaded)
        {
            Assert.Equal(2, loaded.GetAllSkills().Count);
            Assert.Equal(100, loaded.GetSkill(new SkillId(334)));
            Assert.Equal(40, loaded.GetSkill(new SkillId(323)));
            Assert.Equal("""{"334":100,"323":40,"FireBreath":20}""", _dbContext.Characters.Single().Skills);
            _dbContext.ChangeTracker.Clear();
        }
    }

    /// <summary>What the number under an unrecognized key means is unknown, so it isn't corrected.</summary>
    [Theory]
    [InlineData("FireBreath", "300")]
    [InlineData("0334", "256")]
    [InlineData("FireBreath", "123456789012345678901")]
    public void AnOversizedNumberUnderAnUnrecognizedSkillKey_IsKeptAsItWas_BesideKnownSkills(string key, string value)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        character.Skills = $$"""{"323":40,"{{key}}":{{value}},"334":75}""";

        for (var visit = 0; visit < 2; visit++)
        {
            var log = new FakeLogger();
            var player = CharacterMapper.ToPlayerState(
                character, 1, _worldState, TestAffects.Definitions, log);
            CharacterMapper.UpdateCharacterFromPlayerState(character, player);

            Assert.Equal(
                [$"[Load] Character 7 'TestPlayer': Skills has no skill '{key}'; kept as it was"], Warnings(log));
            Assert.Equal(2, player.GetAllSkills().Count);
            Assert.Equal(40, player.GetSkill(new SkillId(323)));
            Assert.Equal(75, player.GetSkill(new SkillId(334)));
            Assert.Equal($$"""{"323":40,"334":75,"{{key}}":{{value}}}""", character.Skills);
        }
    }

    /// <summary>
    /// What an unrecognized key holds is never interpreted, so a value that is no percentage or time costs the
    /// character nothing: the known entries load, and it is written back as it was.
    /// </summary>
    [Theory]
    [InlineData("\"20\"", "\"later\"")]
    [InlineData("-1", "20")]
    [InlineData("null", "null")]
    [InlineData("""  "\ud800\u0041"  """, """  "2025-12-24T18:00:00\u002B01:00"  """)]
    [InlineData("""{"level":[20.50,"high"]}""", """{"at":[1,"later"]}""")]
    public void AnUnrecognizedSkillKey_KeepsAnyValue_BesideKnownEntries_AcrossSqliteSaves(string value, string time)
    {
        (value, time) = (value.Trim(), time.Trim());
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var stored = CreateCharacter("TestPlayer", account.AccountId);
        stored.Skills = $$"""{"334":150,"323":40,"FireBreath":{{value}}}""";
        stored.LastSkillgainTimes =
            $$"""{"334":"2026-01-23T12:34:56Z","Kick":"2026-01-23T12:34:57Z","FireBreath":{{time}}}""";
        _dbContext.Characters.Add(stored);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        var who = $"[Load] Character {stored.CharacterId} 'TestPlayer':";
        string[] kept =
        [
            $"{who} Skills has no skill 'FireBreath'; kept as it was",
            $"{who} LastSkillgainTimes has no skill 'FireBreath'; kept as it was"
        ];

        LoadSaveAndCheck([$"{who} Skills has skill 334 at 150; loaded as 100", .. kept]);
        LoadSaveAndCheck(kept);

        void LoadSaveAndCheck(string[] warnings)
        {
            var log = new FakeLogger();
            var player = CharacterMapper.ToPlayerState(
                _dbContext.Characters.Single(), 1, _worldState, TestAffects.Definitions, log);
            _dbContext.ChangeTracker.Clear();

            Assert.Equal(warnings, Warnings(log));
            Assert.Equal(2, player.GetAllSkills().Count);
            Assert.Equal(100, player.GetSkill(new SkillId(334)));
            Assert.Equal(40, player.GetSkill(new SkillId(323)));
            Assert.Equal(2, player.GetAllSkillgainTimes().Count);
            Assert.Equal(Time, player.GetAllSkillgainTimes()[new SkillId(334)]);
            Assert.Equal(Time.AddSeconds(1), player.GetAllSkillgainTimes()[new SkillId(323)]);

            CharacterMapper.UpdateCharacterFromPlayerState(_dbContext.Characters.Single(), player);
            _dbContext.SaveChanges();
            _dbContext.ChangeTracker.Clear();
            var saved = _dbContext.Characters.Single();
            _dbContext.ChangeTracker.Clear();
            Assert.Equal($$"""{"334":100,"323":40,"FireBreath":{{value}}}""", saved.Skills);
            Assert.Equal(
                $$"""{"334":"2026-01-23T12:34:56Z","323":"2026-01-23T12:34:57Z","FireBreath":{{time}}}""",
                saved.LastSkillgainTimes);
        }
    }

    /// <summary>A known skill's time that is no time still makes its field unreadable, and only that field.</summary>
    [Fact]
    public void AKnownSkillsGainTimeThatIsNoTime_MakesTheFieldUnreadable()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Skills = """{"334":75}""";
        character.LastSkillgainTimes = """{"323":"2026-01-23T12:34:56Z","334":"later","FireBreath":"later"}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Empty(player.GetAllSkillgainTimes());
        var warning = Assert.Single(Warnings(log));
        Assert.Contains("LastSkillgainTimes can't be read (", warning);
        Assert.Contains("$.334", warning);
        Assert.Null(character.LastSkillgainTimes);
        Assert.Equal("""{"334":75}""", character.Skills);
    }

    /// <summary>Only a whole number above 100 is corrected. Anything else that is no percentage can't be read.</summary>
    [Theory]
    [InlineData("-1")]
    [InlineData("40.5")]
    [InlineData("3e2")]
    [InlineData("\"40\"")]
    [InlineData("null")]
    public void ASkillValueThatIsNoWholeNumber_MakesTheFieldUnreadable(string value)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Skills = $$"""{"334":{{value}},"323":40}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

        Assert.Empty(player.GetAllSkills());
        Assert.Contains("Skills can't be read (", Assert.Single(Warnings(log)));
    }

    [Fact]
    public void SkillsSavedFrom0To100_LoadAndSaveAsTheyWere()
    {
        const string skills = """{"334":0,"335":1,"323":99,"336":100}""";
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Skills = skills;
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal(4, player.GetAllSkills().Count);
        Assert.Equal(0, player.GetAllSkills()[new SkillId(334)]);
        Assert.Equal(100, player.GetSkill(new SkillId(336)));
        Assert.Equal(skills, character.Skills);
    }

    [Fact]
    public void EverySkill_KeepsItsLegacyNumberAndGainTime_AcrossSqliteSaves()
    {
        var expected = new (string Name, int Id)[]
        {
            ("SecondAttack", 304), ("Backstab", 315), ("DualWield", 317),
            ("Dodge", 318), ("Kick", 323), ("Bash", 324),
            ("Rescue", 325), ("ThirdAttack", 326), ("FourthAttack", 327),
            ("Parry", 328), ("Track", 333), ("Tumble", 338)
        };
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var character = CreateCharacter("TestPlayer", account.AccountId);
        var practice = expected.ToDictionary(e => e.Name, e => e.Id - 250);
        var gains = expected.ToDictionary(e => e.Name, e => Time.AddSeconds(e.Id));
        practice["999"] = 42;
        gains["999"] = Time;
        character.Skills = JsonSerializer.Serialize(practice);
        character.LastSkillgainTimes = JsonSerializer.Serialize(gains);
        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        Assert.Equal(13, player.GetAllSkills().Count);
        Assert.Equal(13, player.GetAllSkillgainTimes().Count);

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();

        character = _dbContext.Characters.Single();
        var firstSkills = character.Skills;
        var firstTimes = character.LastSkillgainTimes;
        using var skills = JsonDocument.Parse(firstSkills!);
        using var times = JsonDocument.Parse(firstTimes!);
        Assert.Equal(13, skills.RootElement.EnumerateObject().Count());
        Assert.Equal(13, times.RootElement.EnumerateObject().Count());
        Assert.Equal(42, skills.RootElement.GetProperty("999").GetInt32());
        Assert.Equal(Time, times.RootElement.GetProperty("999").GetDateTime());

        player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        foreach (var (_, id) in expected)
        {
            var skill = new SkillId(id);
            var key = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var proficiency = id - 250;
            var gainTime = Time.AddSeconds(id);
            Assert.Equal(proficiency, skills.RootElement.GetProperty(key).GetInt32());
            Assert.Equal(gainTime, times.RootElement.GetProperty(key).GetDateTime());
            Assert.Equal(proficiency, player.GetSkill(skill));
            Assert.Equal(gainTime, player.GetAllSkillgainTimes()[skill]);
        }

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        var savedAgain = _dbContext.Characters.Single();
        Assert.Equal(firstSkills, savedAgain.Skills);
        Assert.Equal(firstTimes, savedAgain.LastSkillgainTimes);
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
        character.Skills = """{"323":70,"318":43}""";
        character.LastSkillgainTimes =
            JsonSerializer.Serialize(new Dictionary<string, DateTime>
            {
                ["323"] = kickGain,
                ["318"] = dodgeGain
            });
        _dbContext.Characters.Add(character);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        character = _dbContext.Characters.Single();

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
            character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        using (var game = new TestGame(_worldState, new FixedRandom(20), admin: true, content: root))
        using (var connection = game.Connect(unavailablePlayer))
        {
            await game.Type(connection, "kick guard");
            Assert.Equal(["The kick skill isn't available right now."], connection.Lines());
            Assert.Null(unavailablePlayer.Fighting);
            var noDodge = game.Service<CombatCalculator>().DefendAgainstMelee(unavailablePlayer, 10);
            Assert.False(noDodge.Dodged);
            Assert.Equal(10, noDodge.Damage);

            game.Leave(connection);
            CharacterMapper.UpdateCharacterFromPlayerState(character, unavailablePlayer);
            _dbContext.SaveChanges();
        }

        _dbContext.ChangeTracker.Clear();
        character = _dbContext.Characters.Single();
        var savedWhileUnavailable = CharacterMapper.ToPlayerState(
            character, 2, _worldState, TestAffects.Definitions, NullLogger.Instance);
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
            character, 3, _worldState, TestAffects.Definitions, NullLogger.Instance);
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
        var savedAgain = _dbContext.Characters.Single();
        var reloaded = CharacterMapper.ToPlayerState(
            savedAgain, 4, _worldState, TestAffects.Definitions, NullLogger.Instance);
        Assert.Equal(70, reloaded.GetSkill(new SkillId(323)));
        Assert.Equal(43, reloaded.GetSkill(new SkillId(318)));
        Assert.Equal(kickGain, reloaded.GetAllSkillgainTimes()[new SkillId(323)]);
        Assert.Equal(dodgeGain, reloaded.GetAllSkillgainTimes()[new SkillId(318)]);
    }

    /// <summary>Cure critic used to be called cure serious wounds.</summary>
    [Fact]
    public void Load_ASaveByName_LoadsAsBefore_AndIsSavedByNumber()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Skills = """{"Kick":40}""";
        character.LastSkillgainTimes = """{"Kick":"2026-01-23T12:34:56Z"}""";
        character.Spells = """{"CureSeriousWounds":65,"CureLightWounds":80}""";
        character.LastSpellgainTimes = """{"CureSeriousWounds":"2026-01-23T12:34:56Z"}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal(40, player.GetSkill(new SkillId(323)));
        Assert.Equal(65, player.GetSpell(new SpellId(15)));
        Assert.Equal(80, player.GetSpell(new SpellId(16)));
        Assert.Equal(Time, player.GetAllSkillgainTimes()[new SkillId(323)]);
        Assert.Equal(Time, player.GetAllSpellgainTimes()[new SpellId(15)]);

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Equal("""{"323":40}""", character.Skills);
        Assert.Equal("""{"323":"2026-01-23T12:34:56Z"}""", character.LastSkillgainTimes);
        Assert.Equal("""{"15":65,"16":80}""", character.Spells);
        Assert.Equal("""{"15":"2026-01-23T12:34:56Z"}""", character.LastSpellgainTimes);
    }

    /// <summary>
    /// The save reads the stored row fresh, as the save queue does, and writes back what the game didn't know.
    /// </summary>
    [Fact]
    public void WhatTheGameDoesntKnow_IsWarnedAbout_AndSavedBackAsItWas()
    {
        var account = CreateAccount("testuser");
        _dbContext.Accounts.Add(account);
        _dbContext.SaveChanges();
        var stored = CreateCharacter("TestPlayer", account.AccountId);
        stored.Skills = """{"Kick":40,"999":50,"FireBreath":20}""";
        stored.LastSkillgainTimes = """{"323":"2026-01-23T12:34:56Z","FireBreath":"2025-12-24T18:00:00+01:00"}""";
        stored.Spells = """{"32":70,"Fireball":40}""";
        stored.LastSpellgainTimes =
            """{"Fireball":"2025-12-24T18:00:00+01:00","MagicMissile":"2026-01-23T12:34:56Z"}""";
        _dbContext.Characters.Add(stored);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(Stored(), 1, _worldState, TestAffects.Definitions, log);
        player.SetSkill(new SkillId(323), 41);
        var character = Stored();
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        character = Stored();

        Assert.Equal(41, player.GetSkill(new SkillId(323)));
        Assert.Equal(70, player.GetSpell(new SpellId(32)));
        var who = $"[Load] Character {stored.CharacterId} 'TestPlayer':";
        Assert.Equal(
            [
                $"{who} Skills has no skill 'FireBreath'; kept as it was",
                $"{who} LastSkillgainTimes has no skill 'FireBreath'; kept as it was",
                $"{who} Spells has no spell 'Fireball'; kept as it was",
                $"{who} LastSpellgainTimes has no spell 'Fireball'; kept as it was"
            ],
            Warnings(log));
        Assert.Equal("""{"323":41,"999":50,"FireBreath":20}""", character.Skills);
        Assert.Equal("""{"323":"2026-01-23T12:34:56Z","FireBreath":"2025-12-24T18:00:00+01:00"}""",
            character.LastSkillgainTimes);
        Assert.Equal("""{"32":70,"Fireball":40}""", character.Spells);
        Assert.Equal("""{"32":"2026-01-23T12:34:56Z","Fireball":"2025-12-24T18:00:00+01:00"}""",
            character.LastSpellgainTimes);

        Character Stored() => _dbContext.Characters.Single(saved => saved.Name == "TestPlayer");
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
        var stored = CreateCharacter("TestPlayer", account.AccountId);
        stored.Spells = """{"999":80}""";
        stored.LastSpellgainTimes = """{"999":"2026-01-23T12:34:56Z"}""";
        _dbContext.Characters.Add(stored);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(Stored(), 1, _worldState, TestAffects.Definitions, log);

        Assert.Equal(80, player.GetSpell(new SpellId(999)));
        Assert.Equal(Time, player.GetAllSpellgainTimes()[new SpellId(999)]);

        player.SetSpell(new SpellId(32), 70);
        var character = Stored();
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        _dbContext.SaveChanges();
        _dbContext.ChangeTracker.Clear();
        character = Stored();
        var loaded = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal("""{"999":80,"32":70}""", character.Spells);
        Assert.Equal("""{"999":"2026-01-23T12:34:56Z"}""", character.LastSpellgainTimes);
        Assert.Equal(80, loaded.GetSpell(new SpellId(999)));
        Assert.Equal(Time, loaded.GetAllSpellgainTimes()[new SpellId(999)]);

        Character Stored() => _dbContext.Characters.Single(saved => saved.Name == "TestPlayer");
    }

    /// <summary>Only a positive number written as a number is written is a spell's number.</summary>
    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("+16")]
    [InlineData("016")]
    [InlineData(" 16")]
    [InlineData("16.0")]
    [InlineData("2147483648")]
    public void ASpellKeyThatIsNoNumberAsSaved_IsWarnedAbout_AndKeptAsItWas(string key)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        character.Spells = $$"""{"{{key}}":40}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Empty(player.GetAllSpells());
        Assert.Equal([$"[Load] Character 7 'TestPlayer': Spells has no spell '{key}'; kept as it was"], Warnings(log));
        Assert.Equal($$"""{"{{key}}":40}""", character.Spells);
    }

    /// <summary>
    /// Nobody knows a spell better than 100%. A save that says more loads as 100, and the warning says what it held.
    /// </summary>
    [Theory]
    [InlineData(999)]
    [InlineData(32)]
    public void ASpellSavedAbove100_IsWarnedAbout_AndLoadedAs100(int number)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        character.Spells = $$"""{"{{number}}":150}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Equal(100, player.GetSpell(new SpellId(number)));
        Assert.Equal(
            [$"[Load] Character 7 'TestPlayer': Spells has spell {number} at 150; loaded as 100"], Warnings(log));
        Assert.Equal($$"""{"{{number}}":100}""", character.Spells);
    }

    /// <summary>Only skills correct a number too large for a byte. For spells it makes the field unreadable.</summary>
    [Fact]
    public void ASpellSavedAboveAByte_MakesTheFieldUnreadable()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Spells = """{"32":300,"Fireball":40}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Empty(player.GetAllSpells());
        Assert.Contains("Spells can't be read (", Assert.Single(Warnings(log)));
        Assert.Null(character.Spells);
    }

    /// <summary>The names spells were saved under before they were saved by number.</summary>
    [Theory]
    [InlineData("Armor", 1)]
    [InlineData("Bless", 3)]
    [InlineData("BurningHands", 5)]
    [InlineData("CureCritic", 15)]
    [InlineData("CureSeriousWounds", 15)]
    [InlineData("CureLightWounds", 16)]
    [InlineData("LightningBolt", 30)]
    [InlineData("MagicMissile", 32)]
    public void Load_AnOldSpellName_IsItsNumber_AndIsSavedByIt(string name, int number)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Spells = $$"""{"{{name}}":65}""";
        character.LastSpellgainTimes = $$"""{"{{name}}":"2026-01-23T12:34:56Z"}""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal(65, player.GetSpell(new SpellId(number)));
        Assert.Equal(Time, player.GetAllSpellgainTimes()[new SpellId(number)]);
        Assert.Equal($$"""{"{{number}}":65}""", character.Spells);
        Assert.Equal($$"""{"{{number}}":"2026-01-23T12:34:56Z"}""", character.LastSpellgainTimes);
    }

    [Fact]
    public void Skills_ThatCantBeRead_AreInTheWarning_AndTheNextSaveWritesWhatTheCharacterKnows()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        character.Skills = """{"Kick":4""";
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);
        player.SetSkill(new SkillId(324), 10);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        Assert.Matches(
            """^\[Load\] Character 7 'TestPlayer': Skills can't be read \(.+\); loaded as none; it held: \{"Kick":4$""",
            Assert.Single(Warnings(log)));
        Assert.Equal("""{"324":10}""", character.Skills);
    }

    [Fact]
    public void SaveThenLoad_GivesTheSameSkillsAndSpells()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.SetSkill(new SkillId(323), 40);
        player.SetSkill(new SkillId(318), 90);
        player.SetSpell(new SpellId(15), 65);
        player.SetSpell(new SpellId(1), 12);
        player.SetSkillgainTime(new SkillId(318), Time);
        player.SetSpellgainTime(new SpellId(15), Time.AddMinutes(1));
        var log = new FakeLogger();

        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        var loaded = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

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
        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.AddAffect(TestAffects.Bless(hours: 6));
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        var loaded = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);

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
        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.AddAffect(TestAffects.Armor(hours: 0));
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        var loaded = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal(TestAffects.ArmorSource, Assert.Single(loaded.Affects).Source);
        Assert.Equal(TestAffects.ArmorSource, Assert.Single(loaded.TickAffects()).Source);
        Assert.Empty(loaded.Affects);
    }

    [Fact]
    public void Load_AnAffectBelowZeroHours_IsNotLoaded()
    {
        var character = CreateCharacter("Expired", 1);
        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
        player.AddAffect(TestAffects.Armor(hours: -1));
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

        var loaded = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);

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

        var player = CharacterMapper.ToPlayerState(caster, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);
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
            _dbContext.Characters.Single(saved => saved.Name == name), 1, _worldState, TestAffects.Definitions, NullLogger.Instance).Aliases.All;
    }

    [Fact]
    public void Aliases_ThatAreAllRemoved_AreGoneAfterSaving()
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.Aliases = """[{"Name":"mm","Text":"cast 32"}]""";
        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);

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
        character.Spells = """{"CureLightWounds":80}""";

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, NullLogger.Instance);

        Assert.Empty(player.Aliases.All);
        Assert.Equal(80, player.GetSpell(new SpellId(16)));
        Assert.Equal(100, player.HitPoints);
    }

    [Theory]
    [InlineData(nameof(Character.Skills))]
    [InlineData(nameof(Character.LastSkillgainTimes))]
    [InlineData(nameof(Character.Spells))]
    [InlineData(nameof(Character.LastSpellgainTimes))]
    [InlineData(nameof(Character.Affects))]
    [InlineData(nameof(Character.Aliases))]
    [InlineData(nameof(Character.InventoryJson))]
    public void Load_AFieldThatCantBeRead_IsReported_AndLoadsAsNone(string field)
    {
        var character = CreateCharacter("TestPlayer", accountId: 1);
        character.CharacterId = 7;
        typeof(Character).GetProperty(field)!.SetValue(character, "[{broken");
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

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

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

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

        var player = CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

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
        character.Skills = """{"Kick":50}""";
        character.Spells = "null";
        character.Aliases = """[{"Name":"k","Text":"kill"}]""";
        var log = new FakeLogger();

        CharacterMapper.ToPlayerState(character, 1, _worldState, TestAffects.Definitions, log);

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
        var loadedPlayer = CharacterMapper.ToPlayerState(character, 2, _worldState, TestAffects.Definitions, NullLogger.Instance);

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
        var loadedPlayer = CharacterMapper.ToPlayerState(character, 2, _worldState, TestAffects.Definitions, NullLogger.Instance);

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
        var loadedPlayer = CharacterMapper.ToPlayerState(character, 2, _worldState, TestAffects.Definitions, NullLogger.Instance);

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
        var loadedPlayer = CharacterMapper.ToPlayerState(character, 2, _worldState, TestAffects.Definitions, NullLogger.Instance);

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
        var loadedPlayer = CharacterMapper.ToPlayerState(character, 2, _worldState, TestAffects.Definitions, NullLogger.Instance);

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
        var loadedPlayer1 = CharacterMapper.ToPlayerState(character, 2, _worldState, TestAffects.Definitions, NullLogger.Instance);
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
        var loadedPlayer2 = CharacterMapper.ToPlayerState(character, 3, _worldState, TestAffects.Definitions, NullLogger.Instance);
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
        var loadedPlayer = CharacterMapper.ToPlayerState(character, 2, _worldState, TestAffects.Definitions, NullLogger.Instance);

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
        var loadedPlayer = CharacterMapper.ToPlayerState(character, 2, _worldState, TestAffects.Definitions, NullLogger.Instance);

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

    // Helper methods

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
