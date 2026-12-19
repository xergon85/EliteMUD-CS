using System.Text.Json;
using EliteMud.Application.Affects;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.Session.Authentication;
using EliteMud.Application.Spells;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Scripting;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Session;

/// <summary>
/// Character creation and selection use the race and class content: menus with the legacy letters, only the
/// race's allowed classes, ids stored on the character.
/// </summary>
public sealed class CharacterCreationRulesTests : IDisposable
{
    private static readonly RulesContent Rules =
        RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly EliteMudDbContext _db;
    private readonly AuthenticationHandler _handler;
    private readonly PromptCatalog _prompts = new(Rules);
    private readonly int _accountId;

    public CharacterCreationRulesTests()
    {
        _connection.Open();
        _db = new EliteMudDbContext(new DbContextOptionsBuilder<EliteMudDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        var account = new Account { Username = "test", PasswordHash = "x" };
        _db.Accounts.Add(account);
        _db.SaveChanges();
        _accountId = account.AccountId;

        _handler = Handler(Rules);
    }

    private AuthenticationHandler Handler(RulesContent rules) => new(
        new AccountRepository(_db), new CharacterRepository(_db), new PlainPasswords(), new IpBanService(),
        new PromptCatalog(rules), rules, NullLogger<AuthenticationHandler>.Instance);

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public void RacePrompt_ListsCreationRacesWithLegacyLetters()
    {
        var prompt = _prompts.GetRacePrompt();

        Assert.Contains("[a] Human", prompt);
        Assert.Contains("[b] Troll", prompt);
        Assert.Contains("[m] Draconian", prompt);
        Assert.DoesNotContain("Vampire", prompt);
        Assert.DoesNotContain("Avatar", prompt);
        Assert.Equal(13, Rules.CreationRaces.Count);
    }

    [Fact]
    public async Task PickingARace_ShowsOnlyItsAllowedClasses()
    {
        var (state, message, _) = await _handler.ProcessInputAsync("d", NewSession(ConnectionState.SelectRace));

        Assert.Equal(ConnectionState.SelectClass, state);
        Assert.Contains("[d] Warrior", message);
        Assert.Contains("[f] Monk", message);
        Assert.Contains("[j] Druid", message);
        Assert.Contains("[o] Mariner", message);
        Assert.DoesNotContain("Magic-User", message);
    }

    [Fact]
    public async Task UnknownRaceLetter_AsksAgain()
    {
        var (state, _, session) = await _handler.ProcessInputAsync("z", NewSession(ConnectionState.SelectRace));

        Assert.Equal(ConnectionState.SelectRace, state);
        Assert.Null(session.PendingRace);
    }

    [Fact]
    public async Task ClassNotAllowedForTheRace_IsRefused()
    {
        var session = NewSession(ConnectionState.SelectClass);
        session.PendingRace = "dwarf";

        var (state, _, _) = await _handler.ProcessInputAsync("a", session); // magic-user

        Assert.Equal(ConnectionState.SelectClass, state);
        Assert.Empty(_db.Characters);
    }

    [Fact]
    public async Task CreatedCharacter_StoresContentIds()
    {
        var session = NewSession(ConnectionState.SelectClass);
        session.PendingRace = "half-elf";

        var (state, _, _) = await _handler.ProcessInputAsync("i", session); // wizard

        Assert.Equal(ConnectionState.ShowMotd, state);
        var character = Assert.Single(_db.Characters);
        Assert.Equal("half-elf", character.Race);
        Assert.Equal("wizard", character.CharacterClass);
    }

    [Fact]
    public async Task CreatingAndEnteringAsARangerDoesNotGrantPlannedHunt()
    {
        using var fixture = new BuffFixture();
        using var game = new TestGame(fixture.World, admin: true);
        var catalog = game.Service<SkillMetadataRegistry>().Catalog;
        Assert.True(catalog.TryResolve("hunt", out var hunt));
        Assert.Equal(334, hunt.Value);

        var session = NewSession(ConnectionState.SelectRace);
        var (state, _, _) = await _handler.ProcessInputAsync("a", session); // human
        Assert.Equal(ConnectionState.SelectClass, state);
        session.State = state;
        (state, _, _) = await _handler.ProcessInputAsync("l", session); // ranger
        Assert.Equal(ConnectionState.ShowMotd, state);
        session.State = state;
        (state, _, _) = await _handler.ProcessInputAsync("", session);
        Assert.Equal(ConnectionState.MainMenu, state);
        session.State = state;
        (state, _, _) = await _handler.ProcessInputAsync("1", session);
        Assert.Equal(ConnectionState.Playing, state);
        Assert.NotNull(session.SelectedCharacterId);

        _db.ChangeTracker.Clear();
        var character = await new CharacterRepository(_db).GetByIdAsync(session.SelectedCharacterId.Value);
        Assert.NotNull(character);
        Assert.Equal("ranger", character.CharacterClass);
        using var storedSkills = JsonDocument.Parse(character.Skills ?? "{}");
        Assert.False(storedSkills.RootElement.TryGetProperty("334", out _));

        var player = CharacterMapper.ToPlayerState(character, 1, fixture.World,
            AffectDefinitions.Of(game.Service<SpellRegistry>()), NullLogger.Instance);
        using var connection = game.Connect(player);
        Assert.Equal(0, player.GetSkill(hunt));
        await game.Type(connection, "skills");
        Assert.DoesNotContain(connection.Lines(), line => line.Contains("hunt"));
        await game.Type(connection, "setskill hunt 75");
        Assert.Contains("Unknown skill: hunt", connection.Lines());
        Assert.Equal(0, player.GetSkill(hunt));
    }

    [Fact]
    public async Task SavedWizardReconnectsAndGainsTheSameLevelAfterBothMoves()
    {
        var selecting = NewSession(ConnectionState.SelectClass);
        selecting.PendingRace = "half-elf";
        Assert.Equal(ConnectionState.ShowMotd, (await _handler.ProcessInputAsync("i", selecting)).Item1);
        var character = Assert.Single(_db.Characters);
        var characterId = character.CharacterId;
        character.Level = 20;
        character.Experience = Rules.Classes["wizard"].XpCurve.XpNeeded(20);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        using var content = new SpellContent();
        var root = content.Folder(SpellTree.Shipped());
        var original = Path.Combine(root, "rules/classes/wizard.json");
        var moved = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "rules/classes/arcane/schools")).FullName, "blue.json");
        var renamed = Path.Combine(Path.GetDirectoryName(moved)!, "renamed.json");
        foreach (var (before, after) in new[] { (original, moved), (moved, renamed) })
        {
            File.Move(before, after);
            var loaded = ServerBootstrap.BuildRules(root);
            ServerBootstrap.StopOnBrokenRules(loaded);
            var handler = Handler(loaded.Rules);
            var menu = NewSession(ConnectionState.SelectRace);
            var (selectClass, choices, _) = await handler.ProcessInputAsync("g", menu);
            Assert.Equal(ConnectionState.SelectClass, selectClass);
            Assert.Contains("[i] Wizard", choices);

            var login = NewSession(ConnectionState.CharacterSelection);
            login.Characters = [new(characterId, character.Name, character.Level, "wizard", "half-elf")];
            var (state, _, _) = await handler.ProcessInputAsync("1", login);
            Assert.Equal(ConnectionState.ShowMotd, state);
            Assert.Equal(characterId, login.SelectedCharacterId);

            var repository = new CharacterRepository(_db);
            var saved = await repository.GetByIdAsync(characterId);
            Assert.Equal("wizard", saved!.CharacterClass);
            var affects = AffectDefinitions.Of(loaded.SpellRegistry);
            var player = CharacterMapper.ToPlayerState(saved, 1, RealWorld.State, affects, NullLogger.Instance);
            var baseline = CharacterMapper.ToPlayerState(saved, 1, RealWorld.State, affects, NullLogger.Instance);
            Assert.True(Progression(Rules).GainExperience(baseline, 1).LeveledUp);
            Assert.True(Progression(loaded.Rules).GainExperience(player, 1).LeveledUp);
            Assert.Equal(baseline.Title, player.Title);
            Assert.Equal(baseline.MaxHitPoints, player.MaxHitPoints);
            Assert.Equal(baseline.MaxMana, player.MaxMana);
            Assert.Equal(baseline.MaxMovement, player.MaxMovement);
            Assert.Equal(baseline.Strength, player.Strength);
            Assert.Equal(baseline.Intelligence, player.Intelligence);
            Assert.Equal(baseline.Wisdom, player.Wisdom);
            Assert.Equal(baseline.Dexterity, player.Dexterity);
            Assert.Equal(baseline.Constitution, player.Constitution);
            Assert.Equal(baseline.Charisma, player.Charisma);
            // Re-read the same saved starting point after the next filename change.
            _db.ChangeTracker.Clear();
        }
    }

    [Fact]
    public async Task CreationAndRebuildKeepTheSharedBaselineAndDoNotGrantImplementedBackstab()
    {
        var session = NewSession(ConnectionState.SelectClass);
        session.PendingRace = "halfling";
        Assert.Equal(ConnectionState.ShowMotd, (await _handler.ProcessInputAsync("k", session)).Item1);
        var stored = Assert.Single(_db.Characters);
        _db.ChangeTracker.Clear();
        var repository = new CharacterRepository(_db);
        var character = await repository.GetByIdAsync(stored.CharacterId);
        var loaded = ServerBootstrap.BuildRules(Path.Combine(RealWorld.RepositoryRoot, "content"));
        Assert.True(loaded.SkillRegistry.TryGetActiveSkill(new(315), out _));
        var affects = AffectDefinitions.Of(loaded.SpellRegistry);
        var player = CharacterMapper.ToPlayerState(character!, 1, RealWorld.State, affects, NullLogger.Instance);
        AssertBaseline();

        player.Strength = 17;
        Progression(loaded.Rules).SetLevel(player, 1);
        AssertBaseline();
        CharacterMapper.UpdateCharacterFromPlayerState(character!, player);
        await repository.UpdateAsync(character!);
        _db.ChangeTracker.Clear();
        character = await repository.GetByIdAsync(stored.CharacterId);
        player = CharacterMapper.ToPlayerState(character!, 1, RealWorld.State, affects, NullLogger.Instance);
        AssertBaseline();

        void AssertBaseline()
        {
            Assert.Equal(new[] { 11, 11, 11, 11, 11, 11 },
                new int[] { player.Strength, player.Intelligence, player.Wisdom, player.Dexterity, player.Constitution, player.Charisma });
            Assert.Equal(0, player.GetSkill(new SkillId(315)));
        }
    }

    private static PlayerProgression Progression(RulesContent rules)
    {
        var random = new Random(102);
        return new PlayerProgression(new ExperienceService(rules, new FormulaEvaluator(random), random),
            rules, NullLogger<PlayerProgression>.Instance);
    }

    [Fact]
    public async Task CharacterWithUnknownClass_IsRefusedAtSelection()
    {
        var session = NewSession(ConnectionState.CharacterSelection);
        session.Characters = new List<CharacterListItem> { new(1, "Odd", 10, "necromancer", "human") };

        var (state, message, updated) = await _handler.ProcessInputAsync("1", session);

        Assert.Equal(ConnectionState.CharacterSelection, state);
        Assert.Contains("unknown class 'necromancer'", message);
        Assert.Null(updated.SelectedCharacterId);
    }

    [Fact]
    public void CharacterList_ShowsClassNames()
    {
        var menu = _prompts.GetCharacterSelectionMenu(new List<CharacterListItem> { new(1, "Xergon", 30, "magic-user", "human") });

        Assert.Contains("Xergon (Level 30 Magic-User)", menu);
    }

    private SessionData NewSession(ConnectionState state) => new()
    {
        State = state,
        AccountId = _accountId,
        PendingCharacterName = "Tester",
        PendingSex = Sex.Male
    };

    private sealed class PlainPasswords : IPasswordService
    {
        public string HashPassword(string password) => password;

        public bool VerifyPassword(string password, string passwordHash) => password == passwordHash;
    }
}
