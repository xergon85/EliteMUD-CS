using EliteMud.Data;
using EliteMud.Data.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EliteMud.Tests.Session;

/// <summary>
/// The migration to names compared ignoring case, and from IsDeleted to DeletedAt: every row survives it, a clash
/// of names stops it with nothing changed, and it can't be undone.
/// </summary>
public sealed class UniqueNamesMigrationTests : IDisposable
{
    private const string Target = "20261224120000_NamesIgnoreCase";
    private const string Previous = "20261218120000_ResetLegacySkillIds";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly EliteMudDbContext _db;

    public UniqueNamesMigrationTests()
    {
        _connection.Open();
        _db = new EliteMudDbContext(new DbContextOptionsBuilder<EliteMudDbContext>().UseSqlite(_connection).Options);
        MigrateTo(Previous);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    /// <summary>The migration, its designer file and the snapshot are written by hand.</summary>
    [Fact]
    public void TheModel_HasNoChangesTheSnapshotLacks() => Assert.False(_db.Database.HasPendingModelChanges());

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
    public void Up_KeepsEveryRow_AndHoldsADeletedCharactersNameFromNow()
    {
        AddAccount(1, "xergon");
        AddOldCharacter(1, "Thor", deleted: false, gold: 184);
        AddOldCharacter(2, "Loki", deleted: true, gold: 77);
        Execute("INSERT INTO CharacterEquipment (CharacterId, Slot, ObjectDefinitionId) VALUES (1, 'Head', 3010)");

        // The migration writes whole seconds
        var before = DateTime.UtcNow.AddSeconds(-1);
        MigrateTo(Target);
        var after = DateTime.UtcNow;

        Assert.Equal("xergon", _db.Accounts.Single(a => a.Username == "XERGON").Username);
        var thor = _db.Characters.Include(c => c.Equipment).Single(c => c.Name == "thor");
        Assert.Equal((1, 1, "Thor", 184), (thor.CharacterId, thor.AccountId, thor.Name, thor.Gold));
        Assert.Null(thor.DeletedAt);
        Assert.Equal(3010, Assert.Single(thor.Equipment).ObjectDefinitionId);
        var loki = _db.Characters.Single(c => c.Name == "LOKI");
        Assert.Equal((2, 1, "Loki", 77), (loki.CharacterId, loki.AccountId, loki.Name, loki.Gold));
        Assert.InRange(loki.DeletedAt!.Value, before, after);
        Assert.Empty(Query("SELECT \"table\" AS Value FROM pragma_foreign_key_check"));
    }

    [Fact]
    public void Up_LeavesUniqueNames_ToLivingCharactersInAnyCase()
    {
        AddAccount(1, "xergon");
        AddOldCharacter(1, "Thor", deleted: true);
        MigrateTo(Target);

        AddNewCharacter("THOR");

        Assert.Throws<DbUpdateException>(() => AddNewCharacter("thor"));
        _db.ChangeTracker.Clear();
        _db.Accounts.Add(new Account { Username = "XERGON", PasswordHash = "x" });
        Assert.Throws<DbUpdateException>(() => _db.SaveChanges());
    }

    [Fact]
    public void Up_WithTwoAccountsOfOneName_StopsWithEverythingAsItWas()
    {
        AddAccount(1, "xergon");
        AddAccount(2, "Xergon");
        AddOldCharacter(1, "Thor", deleted: false);
        AddOldCharacter(2, "Loki", deleted: true);

        AssertClashStops(Target);

        Assert.Equal(new[] { "xergon", "Xergon" }, Query("SELECT Username AS Value FROM Accounts ORDER BY AccountId"));
        Assert.Equal(new[] { "Thor 0", "Loki 1" }, OldCharacters());
    }

    [Fact]
    public void Up_WithTwoLivingCharactersOfOneName_StopsWithEverythingAsItWas()
    {
        AddAccount(1, "xergon");
        AddOldCharacter(1, "McGregor", deleted: false);
        AddOldCharacter(2, "mcgregor", deleted: false);

        AssertClashStops(Target);

        Assert.Equal(new[] { "xergon" }, Query("SELECT Username AS Value FROM Accounts"));
        Assert.Equal(new[] { "McGregor 0", "mcgregor 0" }, OldCharacters());
    }

    [Fact]
    public void Down_RequiresABackup_AndLeavesDataAndHistoryAsTheyWere()
    {
        // Nothing here clashes under the old rules: it is refused whatever the names
        AddAccount(1, "xergon");
        AddOldCharacter(1, "Thor", deleted: false);
        AddOldCharacter(2, "Loki", deleted: true);
        MigrateTo(Target);
        var history = _db.Database.GetAppliedMigrations().ToArray();
        var characters = NewCharacters();

        var error = Assert.Throws<NotSupportedException>(() => MigrateTo(Previous));

        Assert.Contains("Restore the database backup", error.Message);
        Assert.Equal(history, _db.Database.GetAppliedMigrations());
        Assert.Equal(characters, NewCharacters());
        Assert.Equal("xergon", _db.Accounts.Single(a => a.Username == "XERGON").Username);
    }

    private void AssertClashStops(string migration)
    {
        var history = _db.Database.GetAppliedMigrations().ToArray();

        var error = Assert.Throws<SqliteException>(() => MigrateTo(migration));

        Assert.Contains("UNIQUE constraint failed", error.Message);
        Assert.Equal(history, _db.Database.GetAppliedMigrations());
    }

    private void MigrateTo(string migration) => _db.GetService<IMigrator>().Migrate(migration);

    private void AddAccount(int id, string name) => _db.Database.ExecuteSql(
        $"INSERT INTO Accounts (AccountId, Username, PasswordHash, CreatedAt) VALUES ({id}, {name}, 'x', '2026-01-25 12:00:00')");

    // Not through the model, which has DeletedAt
    private void AddOldCharacter(int id, string name, bool deleted, int gold = 0) =>
        _db.Database.ExecuteSql($"""
            INSERT INTO Characters (
                CharacterId, AccountId, Name, Race, CharacterClass, CreatedAt, RoomId, Gold, IsDeleted, Position, GainCount,
                WimpyLevel, Strength, Intelligence, Wisdom, Dexterity, Constitution, Charisma,
                HitPoints, MaxHitPoints, Mana, MaxMana, Movement, MaxMovement, ArmorClass, Hitroll, Damroll)
            VALUES (
                {id}, 1, {name}, 'human', 'ranger', '2026-01-25 12:00:00', 1, {gold}, {deleted}, 'Standing', 0,
                0, 0, 0, 0, 0, 0, 0,
                0, 0, 0, 0, 0, 0, 0, 0, 0)
            """);

    private void AddNewCharacter(string name)
    {
        _db.Characters.Add(new Character { AccountId = 1, Name = name, Race = "human", CharacterClass = "ranger" });
        _db.SaveChanges();
    }

    private List<string> OldCharacters() =>
        Query("SELECT Name || ' ' || IsDeleted AS Value FROM Characters ORDER BY CharacterId");

    private List<string> NewCharacters() =>
        Query("SELECT Name || ' ' || coalesce(DeletedAt, 'living') AS Value FROM Characters ORDER BY CharacterId");

    private List<string> Query(string sql) => _db.Database.SqlQueryRaw<string>(sql).ToList();

    private void Execute(string sql) => _db.Database.ExecuteSqlRaw(sql);
}
