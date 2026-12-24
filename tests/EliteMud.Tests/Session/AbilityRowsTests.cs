using EliteMud.Application.Session;
using EliteMud.Application.Skills;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Session;

/// <summary>
/// What Thor knows, saved by the game's own save queue to a migrated database file and loaded again
/// (docs/intents/41-ability-rows.md).
/// </summary>
public sealed class AbilityRowsTests : IDisposable
{
    private static readonly SkillId Dodge = new(318);
    private static readonly SkillId Track = new(333);
    private static readonly SpellId MagicMissile = new(32);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-ability-rows-");
    private readonly BuffFixture _fixture = new();
    private readonly OtherWriter _meanwhile = new();
    private readonly TestGame _game;
    private readonly int _thor;

    public AbilityRowsTests()
    {
        using var database = Database();
        database.Database.Migrate();
        var thor = new Character
        {
            Account = new Account { Username = "owner", PasswordHash = "x" },
            Name = "Thor", Race = "human", CharacterClass = "cleric", Sex = "Male", Level = 30,
            RoomId = BuffFixture.Yard, HitPoints = 100, MaxHitPoints = 100, Mana = 100, MaxMana = 100, Movement = 100,
            MaxMovement = 100, CreatedAt = DateTime.UtcNow
        };
        database.Characters.Add(thor);
        database.SaveChanges();
        _thor = thor.CharacterId;

        _game = new TestGame(_fixture.World, new Ai.FixedRandom(50), admin: true, configure: services => services
            .AddDbContext<EliteMudDbContext>(options => options.UseSqlite(Source).AddInterceptors(_meanwhile))
            .AddScoped<ICharacterRepository>(provider =>
                new CharacterRepository(provider.GetRequiredService<EliteMudDbContext>())));
    }

    public void Dispose()
    {
        _game.Dispose();
        _fixture.Dispose();
        _folder.Delete(recursive: true);
    }

    [Fact]
    public async Task WhatIsKnown_IsTheSameAfterQuittingAndLoggingIn()
    {
        var player = Load();
        player.SetProficiency(Track, 75);
        player.SetProficiency(MagicMissile, 60);
        player.SetProficiency(Dodge, 0);
        var improved = DateTime.UtcNow;
        player.Abilities.SetImprovedAt(Track, improved);
        var (skills, spells) = await ListedAsync(player);
        Assert.Contains(skills, line => line.Contains("track") && line.Contains("75%"));
        Assert.Contains(spells, line => line.Contains("magic missile"));

        await SaveAsync(player);
        var back = Load();

        Assert.Equal((75, 60, 0),
            (back.GetProficiency(Track), back.GetProficiency(MagicMissile), back.GetProficiency(Dodge)));
        Assert.Equal(3, back.Abilities.Proficiencies.Count);
        var time = Assert.Single(back.Abilities.ImprovedAt).Value;
        Assert.Equal(improved, time);
        Assert.Equal(DateTimeKind.Utc, time.Kind);
        var (skillsAfter, spellsAfter) = await ListedAsync(back);
        Assert.Equal(skills, skillsAfter);
        Assert.Equal(spells, spellsAfter);

        // At 1% nearly every try would succeed, were it not for the cooldown
        back.SetProficiency(Track, 1);
        Assert.DoesNotContain(Enumerable.Range(0, 200), _ => back.TryImprove(Track));
    }

    [Fact]
    public async Task ASave_WritesOnlyTheAbilityRowsThatChanged()
    {
        var player = Load();
        foreach (var skill in new[] { 304, 315, 317, 318, 323, 325, 326, 327, 328, 333 })
        {
            player.SetProficiency(new SkillId(skill), 40);
        }

        foreach (var spell in new[] { 1, 2, 3, 5, 15, 16, 30, 32, 33, 34 })
        {
            player.SetProficiency(new SpellId(spell), 60);
        }

        player.Abilities.SetImprovedAt(MagicMissile, DateTime.UtcNow);
        await SaveAsync(player);
        player = Load();
        Assert.Equal(20, player.Abilities.Proficiencies.Count);
        LogWrittenRows();

        player.SetProficiency(Track, 41);
        player.Abilities.SetImprovedAt(Track, DateTime.UtcNow);
        await SaveAsync(player);
        Assert.Equal(["changed skill 333"], Written());

        await SaveAsync(player);
        Assert.Empty(Written());

        using var freya = _game.Connect(
            new PlayerState(1000, "Freya", BuffFixture.Yard, level: 5, "cleric", "human", sex: 1));
        using var thor = _game.Connect(player);
        await _game.Type(freya, "skillset thor bash 50");
        await SaveAsync(player);
        Assert.Equal(["added skill 324"], Written());
        Assert.Equal(50, Load().GetProficiency(new SkillId(324)));
    }

    [Fact]
    public async Task Skill333AndSpell333_AreSavedLoadedAndChangedSeparately()
    {
        var spell = new SpellId(333);
        var player = Load();
        player.SetProficiency(Track, 75);
        player.SetProficiency(spell, 40);
        player.Abilities.SetImprovedAt(spell, new DateTime(2026, 12, 24, 18, 10, 0, DateTimeKind.Utc));
        await SaveAsync(player);
        Assert.Equal("skill 333 75%, spell 333 40% 2026-12-24 18:10:00", Rows());

        player = Load();
        LogWrittenRows();
        player.SetProficiency(spell, 41);
        await SaveAsync(player);

        Assert.Equal(["changed spell 333"], Written());
        var back = Load();
        Assert.Equal((75, 41), (back.GetProficiency(Track), back.GetProficiency(spell)));
    }

    [Fact]
    public async Task AnAbilityTheContentNoLongerHas_IsKept_AndCantBeUsed()
    {
        var unknown = new SkillId(999);
        var player = Load();
        player.SetProficiency(unknown, 80);
        await SaveAsync(player);

        for (var visit = 0; visit < 2; visit++)
        {
            player = Load();
            Assert.Equal(80, player.GetProficiency(unknown));
            await SaveAsync(player);
            Assert.Equal("skill 999 80%", Rows());
        }

        Assert.False(_game.Service<SkillRegistry>().IsAvailable(unknown));
        Assert.False(_game.Service<SkillRegistry>().TryGetActiveSkill(unknown, out _));
        Assert.Equal(["These are the skills you know:"], (await ListedAsync(player)).Skills);
    }

    /// <summary>
    /// Another writer removes Dodge before the save, and Track after the save has read Thor again. Both requests are made
    /// before the first one's snapshot, so the second would be skipped if that snapshot counted as stored.
    /// </summary>
    [Fact]
    public async Task ASaveWhoseSecondTryFails_AnswersFalse_AndTheWaitingRequestStillSaves()
    {
        var player = await KnowingTrackAndDodgeAsync();
        _meanwhile.BeforeEachSave.Enqueue(() => Forget(Dodge.Value));
        _meanwhile.BeforeEachSave.Enqueue(() =>
        {
            Forget(Track.Value);
            player.SetProficiency(MagicMissile, 60); // learned after the failing save's snapshot
        });
        var queue = _game.Service<CharacterSaveQueue>();
        Task<bool> failing, waiting;
        using (await _game.Service<GameStateGate>().EnterAsync(CancellationToken.None))
        {
            failing = queue.QueueSaveAndWaitAsync(_thor, player);
            waiting = queue.QueueSaveAndWaitAsync(_thor, player);
        }

        Assert.False(await failing);
        Assert.True(await waiting);

        Assert.Empty(_meanwhile.BeforeEachSave);
        Assert.Single(SaveErrors());
        Assert.Equal("skill 318 1%, skill 333 76%, spell 32 60%", Rows());
    }

    [Fact]
    public async Task ACharacterDeletedBeforeTheSecondTryFails_IsNoError_AndStaysDeleted()
    {
        var player = await KnowingTrackAndDodgeAsync();
        _meanwhile.BeforeEachSave.Enqueue(() => Forget(Dodge.Value));
        _meanwhile.BeforeEachSave.Enqueue(() =>
        {
            Forget(Track.Value);
            Execute("UPDATE Characters SET DeletedAt = '2026-12-24 12:00:00'");
        });

        await SaveAsync(player);

        Assert.Empty(_meanwhile.BeforeEachSave);
        Assert.Empty(SaveErrors());
        using var database = Database();
        Assert.NotNull(database.Characters.Single().DeletedAt);
    }

    /// <summary>Thor, saved with Track at 75% and Dodge at 0%, and since then 1% better at both.</summary>
    private async Task<PlayerState> KnowingTrackAndDodgeAsync()
    {
        var player = Load();
        player.SetProficiency(Track, 75);
        player.SetProficiency(Dodge, 0);
        await SaveAsync(player);
        player.SetProficiency(Track, 76);
        player.SetProficiency(Dodge, 1);
        return player;
    }

    private string[] SaveErrors() => _game.Log.GetSnapshot()
        .Select(line => line.Message).Where(line => line.StartsWith("[SaveQueue] Saving character")).ToArray();

    private void Forget(int number) => Execute($"DELETE FROM CharacterAbilities WHERE Number = {number}");

    private void Execute(string sql)
    {
        using var database = Database();
        Assert.Equal(1, database.Database.ExecuteSqlRaw(sql));
    }

    /// <summary>What someone else writes to the file just before each of the save queue's writes, one for each.</summary>
    private sealed class OtherWriter : SaveChangesInterceptor
    {
        public Queue<Action> BeforeEachSave { get; } = new();

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (BeforeEachSave.TryDequeue(out var write))
            {
                write();
            }

            return ValueTask.FromResult(result);
        }
    }

    /// <summary>What <c>skills</c> and <c>spells</c> show the player, who is in the game only for that.</summary>
    private async Task<(IReadOnlyList<string> Skills, IReadOnlyList<string> Spells)> ListedAsync(PlayerState player)
    {
        using var connection = _game.Connect(player);
        await _game.Type(connection, "skills");
        var skills = connection.Lines().ToArray();
        await _game.Type(connection, "spells");
        var spells = connection.Lines().ToArray();
        _game.Leave(connection);
        return (skills, spells);
    }

    private async Task SaveAsync(PlayerState player) =>
        Assert.True(await _game.Service<CharacterSaveQueue>().QueueSaveAndWaitAsync(_thor, player));

    private PlayerState Load()
    {
        using var database = Database();
        var thor = new CharacterRepository(database).GetByIdAsync(_thor).GetAwaiter().GetResult()!;
        return CharacterMapper.ToPlayerState(thor, _thor, _fixture.World, TestAffects.Definitions, NullLogger.Instance);
    }

    private string Rows()
    {
        using var database = Database();
        return database.Characters.Include(character => character.Abilities).Single().AbilityRows();
    }

    /// <summary>From now on the database itself notes each ability row that is written.</summary>
    private void LogWrittenRows()
    {
        using var database = Database();
        database.Database.ExecuteSqlRaw("""
            CREATE TABLE Written (Id INTEGER PRIMARY KEY, Line TEXT NOT NULL);
            CREATE TRIGGER Added AFTER INSERT ON CharacterAbilities
            BEGIN INSERT INTO Written (Line) VALUES ('added ' || NEW.Kind || ' ' || NEW.Number); END;
            CREATE TRIGGER Changed AFTER UPDATE ON CharacterAbilities
            BEGIN INSERT INTO Written (Line) VALUES ('changed ' || NEW.Kind || ' ' || NEW.Number); END;
            CREATE TRIGGER Removed AFTER DELETE ON CharacterAbilities
            BEGIN INSERT INTO Written (Line) VALUES ('removed ' || OLD.Kind || ' ' || OLD.Number); END;
            """);
    }

    /// <summary>The ability rows written since the last time this was asked.</summary>
    private List<string> Written()
    {
        using var database = Database();
        var lines = database.Database.SqlQueryRaw<string>("SELECT Line AS Value FROM Written ORDER BY Id").ToList();
        database.Database.ExecuteSqlRaw("DELETE FROM Written");
        return lines;
    }

    private string Source => $"Data Source={Path.Combine(_folder.FullName, "elitemud.db")};Pooling=False";

    private EliteMudDbContext Database() =>
        new(new DbContextOptionsBuilder<EliteMudDbContext>().UseSqlite(Source).Options);
}
