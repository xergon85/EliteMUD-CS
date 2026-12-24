namespace EliteMud.Data.Entities;

/// <summary>
/// One skill or spell a character knows. A character has at most one row for each kind and number, and the database
/// refuses values that can't be (see <see cref="EliteMudDbContext"/>).
/// </summary>
public class CharacterAbility
{
    /// <summary>The <see cref="Kind"/> of a skill.</summary>
    public const string Skill = "skill";

    /// <summary>The <see cref="Kind"/> of a spell.</summary>
    public const string Spell = "spell";

    public int CharacterId { get; set; }

    /// <summary><see cref="Skill"/> or <see cref="Spell"/>: a skill and a spell may have the same number.</summary>
    public required string Kind { get; set; }

    /// <summary>The skill's or spell's number, whether or not the content defines it.</summary>
    public required int Number { get; set; }

    /// <summary>How well the character knows it, 0 to 100.</summary>
    public byte Proficiency { get; set; }

    /// <summary>When it last improved (UTC, though SQLite gives it back without saying so), or null if it never did.</summary>
    public DateTime? ImprovedAt { get; set; }

    // Navigation property
    public Character Character { get; set; } = null!;
}
