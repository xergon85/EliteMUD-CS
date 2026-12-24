using EliteMud.Data;
using EliteMud.Data.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EliteMud.Tests.Session;

/// <summary>
/// The migration to one row per ability: it converts nothing, so it refuses a database with characters, and it can't be
/// undone. What the server says about such a database is in AbilityRowsStartupTests.
/// </summary>
public sealed class AbilityRowsMigrationTests : IDisposable
{
    private const string Target = "20261224180000_AddCharacterAbilities";
    private const string Previous = "20261224120000_NamesIgnoreCase";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-ability-rows-");
    private readonly EliteMudDbContext _db;

    public AbilityRowsMigrationTests()
    {
        _db = new EliteMudDbContext(new DbContextOptionsBuilder<EliteMudDbContext>()
            .UseSqlite($"Data Source={DatabaseFile};Pooling=False").Options);
        MigrateTo(Previous);
    }

    public void Dispose()
    {
        _db.Dispose();
        _folder.Delete(recursive: true);
    }

    /// <summary>Both are written by hand, and the next migration is made from the snapshot.</summary>
    [Fact]
    public void TheMigrationsOwnModel_IsTheSnapshots()
    {
        var migrations = _db.GetService<IMigrationsAssembly>();
        var migration = migrations.CreateMigration(migrations.Migrations[Target], _db.Database.ProviderName!);

        Assert.Equal(
            migrations.ModelSnapshot!.Model.ToDebugString(MetadataDebugStringOptions.LongDefault),
            migration.TargetModel.ToDebugString(MetadataDebugStringOptions.LongDefault));
    }

    [Fact]
    public void Up_WithoutCharacters_ReplacesTheFourColumns_AndKeepsTheAccounts()
    {
        _db.Accounts.Add(new Account { Username = "owner", PasswordHash = "x" });
        _db.SaveChanges();

        MigrateTo(Target);

        var columns = Query("SELECT name AS Value FROM pragma_table_info('Characters')");
        Assert.Contains("Aliases", columns);
        foreach (var gone in new[] { "Skills", "LastSkillgainTimes", "Spells", "LastSpellgainTimes" })
        {
            Assert.DoesNotContain(gone, columns);
        }

        Assert.Equal(
            ["CharacterId", "Kind", "Number", "Proficiency", "ImprovedAt"],
            Query("SELECT name AS Value FROM pragma_table_info('CharacterAbilities') ORDER BY cid"));
        var indexes = Query("SELECT name AS Value FROM pragma_index_list('Characters')");
        Assert.Contains("IX_Characters_Name", indexes);
        Assert.Contains("IX_Characters_Name_All", indexes);
        Assert.Equal("owner", _db.Accounts.Single().Username);
    }

    [Fact]
    public void Up_WithACharacter_StopsWithEverythingAsItWas()
    {
        using var old = OldDatabase.In(DatabaseFile);
        old.Characters.Add(new OldCharacter
        {
            Account = new Account { Username = "owner", PasswordHash = "x" }, Name = "Thor", Skills = """{"333":75}"""
        });
        old.SaveChanges();
        old.ChangeTracker.Clear();
        var history = _db.Database.GetAppliedMigrations().ToArray();

        var error = Assert.Throws<SqliteException>(() => MigrateTo(Target));

        Assert.Contains("it has to be cleared", error.Message);
        Assert.Equal(history, _db.Database.GetAppliedMigrations());
        Assert.Equal("""{"333":75}""", old.Characters.Single().Skills);
    }

    [Fact]
    public void Down_RequiresABackup_AndLeavesDataAndHistoryAsTheyWere()
    {
        MigrateTo(Target);
        _db.Characters.Add(new Character
        {
            Account = new Account { Username = "owner", PasswordHash = "x" }, Name = "Thor", Race = "human",
            CharacterClass = "ranger"
        }.WithSkill(333, 75));
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        var history = _db.Database.GetAppliedMigrations().ToArray();

        var error = Assert.Throws<NotSupportedException>(() => MigrateTo(Previous));

        Assert.Contains("Restore the database backup", error.Message);
        Assert.Equal(history, _db.Database.GetAppliedMigrations());
        Assert.Equal("skill 333 75%", _db.Characters.Include(thor => thor.Abilities).Single().AbilityRows());
    }

    private string DatabaseFile => Path.Combine(_folder.FullName, "elitemud.db");

    private void MigrateTo(string migration) => _db.GetService<IMigrator>().Migrate(migration);

    private List<string> Query(string sql) => _db.Database.SqlQueryRaw<string>(sql).ToList();
}
