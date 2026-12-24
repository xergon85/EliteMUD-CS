using EliteMud.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace EliteMud.Tests.Session;

/// <summary>
/// A database from before abilities were rows (docs/intents/41-ability-rows.md), which the game's own model can't read
/// or write any more. It leaves out what other migrations added or removed, IsDeleted and DeletedAt.
/// </summary>
internal sealed class OldDatabase(DbContextOptions<OldDatabase> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<OldCharacter> Characters => Set<OldCharacter>();

    /// <summary>The database in that file.</summary>
    public static OldDatabase In(string file) => new(
        new DbContextOptionsBuilder<OldDatabase>().UseSqlite($"Data Source={file};Pooling=False").Options);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<Character>();
        modelBuilder.Entity<OldCharacter>().HasKey(character => character.CharacterId);
    }
}

/// <summary>A character as it was stored then, with four texts for what it knows.</summary>
internal sealed class OldCharacter
{
    public int CharacterId { get; set; }
    public int AccountId { get; set; }
    public Account Account { get; set; } = null!;
    public required string Name { get; set; }
    public string Race { get; set; } = "Human";
    public string CharacterClass { get; set; } = "Warrior";
    public int Level { get; set; } = 1;
    public int Strength { get; set; }
    public int Intelligence { get; set; }
    public int Wisdom { get; set; }
    public int Dexterity { get; set; }
    public int Constitution { get; set; }
    public int Charisma { get; set; }
    public int HitPoints { get; set; }
    public int MaxHitPoints { get; set; }
    public int Mana { get; set; }
    public int MaxMana { get; set; }
    public int Movement { get; set; }
    public int MaxMovement { get; set; }
    public int ArmorClass { get; set; }
    public int Hitroll { get; set; }
    public int Damroll { get; set; }
    public int WimpyLevel { get; set; }
    public string Position { get; set; } = "Standing";
    public int GainCount { get; set; }
    public int RoomId { get; set; }
    public int Gold { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? Aliases { get; set; }
    public string? Skills { get; set; }
    public string? LastSkillgainTimes { get; set; }
    public string? Spells { get; set; }
    public string? LastSpellgainTimes { get; set; }
}
