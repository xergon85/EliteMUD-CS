using EliteMud.Data;
using EliteMud.Data.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EliteMud.Tests.Session;

/// <summary>
/// The data migration from enum names ("HalfElf", "MagicUser") to content ids ("half-elf", "magic-user").
/// </summary>
public sealed class StoreClassAndRaceAsContentIdsTests : IDisposable
{
    private const string TargetMigration = "20261011173132_StoreClassAndRaceAsContentIds";
    private const string PreviousMigration = "20260125120339_AddEquipmentItemData";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly EliteMudDbContext _db;

    public StoreClassAndRaceAsContentIdsTests()
    {
        _connection.Open();
        _db = new EliteMudDbContext(new DbContextOptionsBuilder<EliteMudDbContext>().UseSqlite(_connection).Options);
        Migrator.Migrate(PreviousMigration);

        var account = new Account { Username = "test", PasswordHash = "x" };
        _db.Accounts.Add(account);
        _db.SaveChanges();
        AddCharacter(account, "Mage", "HalfElf", "MagicUser");
        AddCharacter(account, "Ninja", "Lizardman", "Ninja");
        AddCharacter(account, "Odd", "Human", "Necromancer"); // not an enum name: left alone
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private IMigrator Migrator => _db.GetService<IMigrator>();

    [Fact]
    public void Up_RenamesEnumNamesToContentIds()
    {
        Migrator.Migrate(TargetMigration);

        Assert.Equal(("half-elf", "magic-user"), Stored("Mage"));
        Assert.Equal(("lizard", "ninja"), Stored("Ninja"));
        Assert.Equal(("human", "Necromancer"), Stored("Odd"));
    }

    [Fact]
    public void Down_RestoresEnumNames()
    {
        Migrator.Migrate(TargetMigration);
        Migrator.Migrate(PreviousMigration);

        Assert.Equal(("HalfElf", "MagicUser"), Stored("Mage"));
        Assert.Equal(("Lizardman", "Ninja"), Stored("Ninja"));
        Assert.Equal(("Human", "Necromancer"), Stored("Odd"));
    }

    // Not through the model, which has the columns that later migrations add
    private void AddCharacter(Account account, string name, string race, string characterClass) =>
        _db.Database.ExecuteSql($"""
            INSERT INTO Characters (
                AccountId, Name, Race, CharacterClass, CreatedAt, RoomId,
                Strength, Intelligence, Wisdom, Dexterity, Constitution, Charisma,
                HitPoints, MaxHitPoints, Mana, MaxMana, Movement, MaxMovement, ArmorClass, Hitroll, Damroll)
            VALUES (
                {account.AccountId}, {name}, {race}, {characterClass}, '2026-01-25 12:00:00', 0,
                0, 0, 0, 0, 0, 0,
                0, 0, 0, 0, 0, 0, 0, 0, 0)
            """);

    private (string Race, string CharacterClass) Stored(string name)
    {
        _db.ChangeTracker.Clear();
        var character = _db.Characters.Where(c => c.Name == name).Select(c => new { c.Race, c.CharacterClass }).Single();
        return (character.Race, character.CharacterClass);
    }
}
