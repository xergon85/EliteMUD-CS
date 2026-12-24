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

    // Affects (buffs/debuffs) - stored as JSON string: {"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5,"Level":10,"Origin":{"Kind":"cast","Id":3}}]}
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

    /// <summary>The skills and spells the character knows, one row each. Change them with <see cref="SetAbilities"/>.</summary>
    public ICollection<CharacterAbility> Abilities { get; set; } = new List<CharacterAbility>();

    /// <summary>
    /// Makes these the abilities the character knows. A row that is there already is changed in place, so that a save
    /// writes only the rows that differ.
    /// </summary>
    /// <param name="known">Copied, so they may be another character object's rows</param>
    public void SetAbilities(IEnumerable<CharacterAbility> known)
    {
        var rows = Abilities.ToDictionary(row => (row.Kind, row.Number));
        foreach (var ability in known)
        {
            if (!rows.Remove((ability.Kind, ability.Number), out var row))
            {
                row = new CharacterAbility { CharacterId = CharacterId, Kind = ability.Kind, Number = ability.Number };
                Abilities.Add(row);
            }

            row.Proficiency = ability.Proficiency;
            row.ImprovedAt = ability.ImprovedAt;
        }

        foreach (var forgotten in rows.Values)
        {
            Abilities.Remove(forgotten);
        }
    }
}
