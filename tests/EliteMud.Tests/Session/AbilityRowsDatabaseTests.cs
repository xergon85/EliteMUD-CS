using System.Data.Common;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Data.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EliteMud.Tests.Session;

/// <summary>
/// What the database itself does with ability rows: the values it refuses, saves that meet, and finding a character's
/// name (docs/intents/41-ability-rows.md). Every repository has a context of its own, on one migrated file.
/// </summary>
public sealed class AbilityRowsDatabaseTests : IDisposable
{
    private const int Head = 3010;

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-ability-rows-");
    private readonly List<EliteMudDbContext> _contexts = [];
    private readonly int _owner;
    private readonly int _thor;

    public AbilityRowsDatabaseTests()
    {
        var db = Open();
        db.Database.Migrate();
        var thor = NewCharacter("Thor").WithSkill(333, 75).WithSkill(318, 0);
        thor.Account = new Account { Username = "owner", PasswordHash = "x" };
        thor.Equipment.Add(new CharacterEquipmentItem { Slot = "Head", ObjectDefinitionId = Head });
        db.Characters.Add(thor);
        db.SaveChanges();
        (_owner, _thor) = (thor.AccountId, thor.CharacterId);
    }

    public void Dispose()
    {
        _contexts.ForEach(context => context.Dispose());
        _folder.Delete(recursive: true);
    }

    [Theory]
    [InlineData("'skill', 334, 150, NULL")]
    [InlineData("'skill', 334, -1, NULL")]
    [InlineData("'skill', 334, 'well', NULL")]
    [InlineData("'skill', 334, NULL, NULL")]
    [InlineData("'song', 334, 50, NULL")]
    [InlineData("'Skill', 334, 50, NULL")]
    [InlineData("NULL, 334, 50, NULL")]
    [InlineData("'skill', 0, 50, NULL")]
    [InlineData("'spell', -5, 50, NULL")]
    [InlineData("'skill', 'track', 50, NULL")]
    [InlineData("'skill', 333, 50, NULL")] // a second row for Track
    [InlineData("'skill', 334, 50, 'later'")]
    [InlineData("'skill', 334, 50, 'now'")] // SQLite itself refuses to work this out in a check
    public void ABadRow_IsRefused_AndTheRowsThereAreUnchanged(string values)
    {
        Assert.Throws<SqliteException>(() => Execute(
            $"INSERT INTO CharacterAbilities (CharacterId, Kind, Number, Proficiency, ImprovedAt) VALUES ({_thor}, {values})"));

        Assert.Equal("skill 318 0%, skill 333 75%", Stored().AbilityRows());
    }

    [Theory]
    [InlineData("Proficiency = 101")]
    [InlineData("Kind = 'song'")]
    [InlineData("Number = 0")]
    [InlineData("Number = 318")]
    public void ChangingARowToABadOne_IsRefused(string change)
    {
        Assert.Throws<SqliteException>(() => Execute($"UPDATE CharacterAbilities SET {change} WHERE Number = 333"));

        Assert.Equal("skill 318 0%, skill 333 75%", Stored().AbilityRows());
    }

    /// <summary>So that the refusals above are for what is bad in them.</summary>
    [Fact]
    public void TheLimits_AndSpell333BesideSkill333_AreAccepted()
    {
        Execute("INSERT INTO CharacterAbilities (CharacterId, Kind, Number, Proficiency, ImprovedAt) VALUES " +
                $"({_thor}, 'skill', 1, 100, '2026-12-24 18:10:00'), ({_thor}, 'spell', 333, 0, NULL)");

        Assert.Equal("skill 1 100% 2026-12-24 18:10:00, skill 318 0%, skill 333 75%, spell 333 0%", Stored().AbilityRows());
    }

    /// <summary>SQLite can read many of these as a time, but the game can't, or not as the same one.</summary>
    [Theory]
    [InlineData("'0000-01-01 00:00:00'")]
    [InlineData("'-001-01-01 00:00:00'")]
    [InlineData("'10000-01-01 00:00:00'")]
    [InlineData("'2026-02-30 12:00:00'")]
    [InlineData("'2027-02-29 12:00:00'")]
    [InlineData("'2026-13-01 12:00:00'")]
    [InlineData("'2026-12-24 24:00:00'")]
    [InlineData("'2026-12-24 18:10:60'")]
    [InlineData("'18:10:00'")]
    [InlineData("'2026-12-24'")]
    [InlineData("'2026-12-24 18:10'")]
    [InlineData("'2026-12-24T18:10:00'")]
    [InlineData("'2026-12-24 18:10:00Z'")]
    [InlineData("'2026-12-24 18:10:00+01:00'")]
    [InlineData("'2026-12-24 18:10:00.'")]
    [InlineData("'2026-12-24 18:10:00.12x'")]
    [InlineData("'2026-12-24 18:10:00.12345678'")]
    [InlineData("'2026-12-24 18:10:00' || char(0) || 'x'")]
    [InlineData("'2026-12-24 18:10:00.5' || char(0) || 'x'")]
    [InlineData("CAST('2026-12-24 18:10:00' AS BLOB)")]
    [InlineData("0")]
    [InlineData("2461033.5")]
    [InlineData("''")]
    public void ATimeTheGameCantReadBack_IsRefused(string time)
    {
        var added = Assert.Throws<SqliteException>(() => Execute(
            "INSERT INTO CharacterAbilities (CharacterId, Kind, Number, Proficiency, ImprovedAt) " +
            $"VALUES ({_thor}, 'skill', 334, 50, {time})"));
        var changed = Assert.Throws<SqliteException>(() => Execute(
            $"UPDATE CharacterAbilities SET ImprovedAt = {time} WHERE Number = 333"));

        Assert.Contains("CK_CharacterAbilities_ImprovedAt", added.Message);
        Assert.Contains("CK_CharacterAbilities_ImprovedAt", changed.Message);
        Assert.Equal("skill 318 0%, skill 333 75%", Stored().AbilityRows());
    }

    [Fact]
    public void EveryTimeTheGameWrites_IsAccepted_AndReadBackTheSame()
    {
        var second = new DateTime(2026, 12, 24, 18, 10, 0, DateTimeKind.Utc);
        var times = new List<DateTime>
        {
            DateTime.MinValue, DateTime.MinValue.AddTicks(1), DateTime.MaxValue, DateTime.UtcNow, second,
            new(2028, 2, 29, 23, 59, 59, DateTimeKind.Utc), new(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc)
        };
        // One to seven decimals
        for (var ticks = TimeSpan.TicksPerSecond / 10; ticks > 0; ticks /= 10)
        {
            times.Add(second.AddTicks(ticks));
        }

        var db = Open();
        db.CharacterAbilities.AddRange(times.Select((time, index) => new CharacterAbility
        {
            CharacterId = _thor, Kind = CharacterAbility.Spell, Number = index + 1, Proficiency = 50, ImprovedAt = time
        }));
        db.SaveChanges();

        Assert.Equal(14, times.Count);
        Assert.Equal(
            times.Select(time => (DateTime?)time),
            Stored().Abilities.Where(row => row.Kind == CharacterAbility.Spell).OrderBy(row => row.Number)
                .Select(row => row.ImprovedAt));
    }

    /// <summary>Both add Bash. The first save has it stored when the second comes to add it.</summary>
    [Fact]
    public async Task TwoSavesThatAddTheSameAbility_LeaveOneRow_AndTheLastSaveWins()
    {
        var (first, second) = (Repository(), Repository());
        var asFirstRead = (await first.GetByIdAsync(_thor))!;
        var asSecondRead = (await second.GetByIdAsync(_thor))!;
        asFirstRead.SetAbilities([Skill(333, 76), Skill(318, 0), Skill(324, 10)]);
        asSecondRead.SetAbilities([Skill(333, 77), Skill(318, 0), Skill(324, 50), Skill(325, 5)]);
        asSecondRead.Gold = 184;

        await first.UpdateAsync(asFirstRead);
        await second.UpdateAsync(asSecondRead);

        var stored = Stored();
        Assert.Equal("skill 318 0%, skill 324 50%, skill 325 5%, skill 333 77%", stored.AbilityRows());
        Assert.Equal(184, stored.Gold);
        Assert.Equal(Head, Assert.Single(stored.Equipment).ObjectDefinitionId);
    }

    /// <summary>
    /// The first save replaced the equipment and forgot Dodge, so rows the second one read are gone: it has to read the
    /// character again.
    /// </summary>
    [Fact]
    public async Task ASaveThatReadsTheCharacterAgain_StoresWhatIsKnownNow()
    {
        var (first, second) = (Repository(), Repository());
        var asFirstRead = (await first.GetByIdAsync(_thor))!;
        var asSecondRead = (await second.GetByIdAsync(_thor))!;
        Wear(asFirstRead, 1);
        asFirstRead.SetAbilities([Skill(333, 75), Skill(335, 9)]);
        Wear(asSecondRead, 2);
        asSecondRead.SetAbilities([Skill(333, 76), Skill(318, 1), Skill(324, 50)]);

        await first.UpdateAsync(asFirstRead);
        await second.UpdateAsync(asSecondRead);

        var stored = Stored();
        Assert.Equal("skill 318 1%, skill 324 50%, skill 333 76%", stored.AbilityRows());
        Assert.Equal(2, Assert.Single(stored.Equipment).ObjectDefinitionId);
    }

    [Fact]
    public async Task ACharacterDeletedDuringASaveThatReadsItAgain_StaysDeleted()
    {
        var (first, second) = (Repository(), Repository());
        var asFirstRead = (await first.GetByIdAsync(_thor))!;
        var asSecondRead = (await second.GetByIdAsync(_thor))!;
        Wear(asFirstRead, 1);
        await first.UpdateAsync(asFirstRead);
        await first.DeleteAsync(_thor);
        var deletedAt = Stored().DeletedAt;
        Assert.NotNull(deletedAt);

        Wear(asSecondRead, 2);
        asSecondRead.SetAbilities([Skill(333, 76)]);
        await second.UpdateAsync(asSecondRead);

        Assert.Equal(deletedAt, Stored().DeletedAt);
        Assert.Equal("skill 333 76%", Stored().AbilityRows());
        Assert.Null(await Repository().GetByIdAsync(_thor));
    }

    /// <summary>Equipment and abilities are read apart, so neither multiplies the other.</summary>
    [Fact]
    public async Task ReadingACharacter_GivesEachRowOnce()
    {
        Execute($"INSERT INTO CharacterEquipment (CharacterId, Slot, ObjectDefinitionId) VALUES ({_thor}, 'Feet', 3011)");

        foreach (var thor in new[]
                 {
                     (await Repository().GetByIdAsync(_thor))!, (await Repository().GetByNameAsync("THOR"))!
                 })
        {
            Assert.Equal("skill 318 0%, skill 333 75%", thor.AbilityRows());
            Assert.Equal(["Feet", "Head"], thor.Equipment.Select(item => item.Slot).Order());
        }
    }

    [Fact]
    public async Task WhetherANameIsFree_IsLookedUpInAnIndex_WithTheSameAnswersAsBefore()
    {
        var db = Open();
        var stranger = new Account { Username = "stranger", PasswordHash = "x" };
        db.Accounts.Add(stranger);
        db.Characters.AddRange(
            Deleted("Loki", DateTime.UtcNow.AddDays(-1)), Deleted("Odin", DateTime.UtcNow.AddDays(-91)));
        db.SaveChanges();
        var plan = new QueryPlan();
        var characters = new CharacterRepository(Open(plan));

        foreach (var (name, freeForOwner, freeForStranger) in new[]
                 {
                     ("thor", false, false), ("THOR", false, false), // living
                     ("loki", true, false), ("LOKI", true, false), // deleted, and held for its account
                     ("odin", true, true), // deleted long ago
                     ("Freya", true, true)
                 })
        {
            Assert.Equal(freeForOwner, await characters.IsNameFreeAsync(name, _owner));
            Assert.Equal(freeForStranger, await characters.IsNameFreeAsync(name, stranger.AccountId));
        }

        Assert.NotEmpty(plan.Steps);
        Assert.Contains(plan.Steps, step => step.Contains("IX_Characters_Name_All", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Steps, step => step.StartsWith("SCAN Characters", StringComparison.Ordinal)
                                                  || step.StartsWith("SCAN c", StringComparison.Ordinal));

        Character Deleted(string name, DateTime at)
        {
            var character = NewCharacter(name);
            (character.AccountId, character.DeletedAt) = (_owner, at);
            return character;
        }
    }

    private static Character NewCharacter(string name) =>
        new() { Name = name, Race = "human", CharacterClass = "ranger", CreatedAt = DateTime.UtcNow };

    private static CharacterAbility Skill(int number, byte proficiency) =>
        new() { Kind = CharacterAbility.Skill, Number = number, Proficiency = proficiency };

    /// <summary>Replaces what is worn by one thing, as CharacterMapper does.</summary>
    private static void Wear(Character character, int objectId)
    {
        character.Equipment.Clear();
        character.Equipment.Add(new CharacterEquipmentItem { Slot = "Head", ObjectDefinitionId = objectId });
    }

    private Character Stored() => Open().Characters
        .Include(character => character.Abilities).Include(character => character.Equipment).AsSplitQuery()
        .Single(character => character.CharacterId == _thor);

    private void Execute(string sql) => Open().Database.ExecuteSqlRaw(sql);

    private CharacterRepository Repository() => new(Open());

    private EliteMudDbContext Open(params IInterceptor[] interceptors)
    {
        var context = new EliteMudDbContext(new DbContextOptionsBuilder<EliteMudDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_folder.FullName, "elitemud.db")};Pooling=False")
            .AddInterceptors(interceptors).Options);
        _contexts.Add(context);
        return context;
    }

    /// <summary>Asks SQLite how it will run each query, just before it does.</summary>
    private sealed class QueryPlan : DbCommandInterceptor
    {
        public List<string> Steps { get; } = [];

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            await using var explain = command.Connection!.CreateCommand();
            explain.Transaction = command.Transaction;
            explain.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
            foreach (DbParameter parameter in command.Parameters)
            {
                explain.Parameters.Add(new SqliteParameter(parameter.ParameterName, parameter.Value));
            }

            await using var steps = await explain.ExecuteReaderAsync(cancellationToken);
            while (await steps.ReadAsync(cancellationToken))
            {
                Steps.Add(steps.GetString(steps.GetOrdinal("detail")));
            }

            return result;
        }
    }
}
