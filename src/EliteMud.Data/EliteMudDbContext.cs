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
    public DbSet<CharacterAbility> CharacterAbilities => Set<CharacterAbility>();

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
            // Deleted ones too, for asking whether a name is free
            entity.HasIndex(e => e.Name, "IX_Characters_Name_All");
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

            // One-to-many relationship with Abilities
            entity.HasMany(e => e.Abilities)
                .WithOne(e => e.Character)
                .HasForeignKey(e => e.CharacterId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // CharacterAbility configuration
        modelBuilder.Entity<CharacterAbility>(entity =>
        {
            entity.HasKey(e => new { e.CharacterId, e.Kind, e.Number });
            entity.Property(e => e.Kind).ValueGeneratedNever();
            entity.Property(e => e.Number).ValueGeneratedNever();

            // SQLite keeps text in a number's column, and counts it as more than any number, so the type is checked too.
            // One time that can't be read would fail the whole character's login, so only the form EF Core writes is
            // taken: yyyy-MM-dd HH:mm:ss, with up to seven decimals. '+0 days' makes SQLite work the date out, so that
            // 30 February comes back as another day. IS, since a check that comes to NULL passes. The two lengths
            // differ for text with a NUL character in it
            entity.ToTable("CharacterAbilities", table =>
            {
                table.HasCheckConstraint("CK_CharacterAbilities_Kind", "\"Kind\" IN ('skill', 'spell')");
                table.HasCheckConstraint("CK_CharacterAbilities_Number",
                    "typeof(\"Number\") = 'integer' AND \"Number\" BETWEEN 1 AND 2147483647");
                table.HasCheckConstraint("CK_CharacterAbilities_Proficiency",
                    "typeof(\"Proficiency\") = 'integer' AND \"Proficiency\" BETWEEN 0 AND 100");
                table.HasCheckConstraint("CK_CharacterAbilities_ImprovedAt",
                    "\"ImprovedAt\" IS NULL OR (typeof(\"ImprovedAt\") = 'text' AND length(\"ImprovedAt\") = length(CAST(\"ImprovedAt\" AS BLOB)) AND substr(\"ImprovedAt\", 1, 4) >= '0001' AND datetime(substr(\"ImprovedAt\", 1, 19), '+0 days') IS substr(\"ImprovedAt\", 1, 19) AND (length(\"ImprovedAt\") = 19 OR (length(\"ImprovedAt\") BETWEEN 21 AND 27 AND substr(\"ImprovedAt\", 20, 1) = '.' AND substr(\"ImprovedAt\", 21) NOT GLOB '*[^0-9]*')))");
            });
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
