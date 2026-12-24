namespace EliteMud.Data.Entities;

public class Character
{
    public int CharacterId { get; set; }
    public int AccountId { get; set; }
    public required string Name { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Sex { get; set; }
    public required string Race { get; set; }
    public required string CharacterClass { get; set; }
    public int Level { get; set; } = 1;
    public int Experience { get; set; } = 0;

    // Stats
    public int Strength { get; set; }
    public int Intelligence { get; set; }
    public int Wisdom { get; set; }
    public int Dexterity { get; set; }
    public int Constitution { get; set; }
    public int Charisma { get; set; }

    // Vitals
    public int HitPoints { get; set; }
    public int MaxHitPoints { get; set; }
    public int Mana { get; set; }
    public int MaxMana { get; set; }
    public int Movement { get; set; }
    public int MaxMovement { get; set; }

    // Combat
    public int ArmorClass { get; set; }
    public int Hitroll { get; set; }
    public int Damroll { get; set; }
    public int Alignment { get; set; } = 0;
    public int WimpyLevel { get; set; } = 0;

    // Position & Regeneration
    public string Position { get; set; } = "Standing";  // Position enum as string for DB
    public int GainCount { get; set; } = 0;  // Accumulator for position-based regen

    // Skills - stored as JSON string by skill number: {"323":75,"318":90} (older saves by name: {"Kick":75})
    public string? Skills { get; set; }
    
    // Skillgain cooldown - stored as JSON string by skill number: {"323":"2026-01-23T12:34:56Z"}
    public string? LastSkillgainTimes { get; set; }
    
    // Spells - stored as JSON string by spell number: {"32":75,"16":90} (older saves by name: {"MagicMissile":75})
    public string? Spells { get; set; }
    
    // Spellgain cooldown - stored as JSON string by spell number: {"32":"2026-01-23T12:34:56Z"}
    public string? LastSpellgainTimes { get; set; }
    
    // Affects (buffs/debuffs) - stored as JSON string: [{"Type":"Armor","Location":"ArmorClass","Modifier":-20,"DurationHours":25}]
    public string? Affects { get; set; }

    // The character's own aliases, in the order they were made - stored as JSON string: [{"Name":"k","Text":"kill"}]
    public string? Aliases { get; set; }
    
    // Inventory - stored as JSON tree structure: [{"ObjectDefinitionId":3010,"Quantity":1,"State":{"IsClosed":false},"Contents":[...]}]
    public string? InventoryJson { get; set; }

    // Location & Resources
    public int RoomId { get; set; }
    public int Gold { get; set; } = 0;
    public int BankGold { get; set; } = 0;

    // Metadata
    public DateTime CreatedAt { get; set; }
    public DateTime? LastPlayed { get; set; }
    public int PlayTimeMinutes { get; set; } = 0;
    /// <summary>When the character was deleted (UTC), or null while it lives.</summary>
    public DateTime? DeletedAt { get; set; }

    // Navigation properties
    public Account Account { get; set; } = null!;
    public ICollection<CharacterEquipmentItem> Equipment { get; set; } = new List<CharacterEquipmentItem>();
}
