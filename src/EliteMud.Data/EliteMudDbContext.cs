using Microsoft.EntityFrameworkCore;
using EliteMud.Data.Entities;

namespace EliteMud.Data;

public class EliteMudDbContext : DbContext
{
    /// <summary>SQLite's comparison ignoring case, for A to Z only: the letters a name may have.</summary>
    private const string IgnoreCase = "NOCASE";

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Character> Characters => Set<Character>();
    public DbSet<CharacterEquipmentItem> CharacterEquipment => Set<CharacterEquipmentItem>();

    public EliteMudDbContext(DbContextOptions<EliteMudDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Account configuration
        modelBuilder.Entity<Account>(entity =>
        {
            entity.HasKey(e => e.AccountId);
            entity.HasIndex(e => e.Username).IsUnique();
            entity.Property(e => e.Username).HasMaxLength(16).IsRequired().UseCollation(IgnoreCase);
            entity.Property(e => e.PasswordHash).IsRequired();
            entity.Property(e => e.CreatedAt).IsRequired();
            entity.Property(e => e.IsActive).HasDefaultValue(true);

            // One-to-many relationship with Characters
            entity.HasMany(e => e.Characters)
                .WithOne(e => e.Account)
                .HasForeignKey(e => e.AccountId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Character configuration
        modelBuilder.Entity<Character>(entity =>
        {
            entity.HasKey(e => e.CharacterId);
            // Living characters only: CharacterNameRule decides about the names of deleted ones
            entity.HasIndex(e => e.Name).IsUnique().HasFilter("\"DeletedAt\" IS NULL");
            entity.HasIndex(e => e.AccountId);
            entity.Property(e => e.Name).HasMaxLength(16).IsRequired().UseCollation(IgnoreCase);
            entity.Property(e => e.Race).IsRequired();
            entity.Property(e => e.CharacterClass).IsRequired();
            entity.Property(e => e.Level).HasDefaultValue(1);
            entity.Property(e => e.Experience).HasDefaultValue(0);
            entity.Property(e => e.Gold).HasDefaultValue(0);
            entity.Property(e => e.BankGold).HasDefaultValue(0);
            entity.Property(e => e.Alignment).HasDefaultValue(0);
            entity.Property(e => e.PlayTimeMinutes).HasDefaultValue(0);
            entity.Property(e => e.CreatedAt).IsRequired();

            // One-to-many relationship with Equipment
            entity.HasMany(e => e.Equipment)
                .WithOne(e => e.Character)
                .HasForeignKey(e => e.CharacterId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // CharacterEquipmentItem configuration
        modelBuilder.Entity<CharacterEquipmentItem>(entity =>
        {
            entity.HasKey(e => e.EquipmentId);
            entity.HasIndex(e => new { e.CharacterId, e.Slot }).IsUnique();
            entity.Property(e => e.Slot).IsRequired();
        });
    }
}
