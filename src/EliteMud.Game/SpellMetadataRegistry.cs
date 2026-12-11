namespace EliteMud.Game;

/// <summary>
/// Registry for spell metadata loaded from content/spells/spells.json
/// Provides fast lookups by spell number or name.
/// 
/// NOTE: Spell metadata is loaded once at server startup. To reload spell formulas
/// after editing spells.json, restart the server with: dotnet run --project src/EliteMud.Server
/// 
/// Hot reload (without restart) would require:
/// - Making this registry mutable with ReaderWriterLockSlim for thread safety
/// - Adding a Reload() method to atomically replace metadata and rebuild indexes
/// - Creating a new SpellRegistry instance (which uses reflection to instantiate spells)
/// - Implementing an admin command (e.g., /splreload) to trigger the reload
/// - Proper error handling to rollback if new JSON is invalid
/// </summary>
public sealed class SpellMetadataRegistry
{
    private readonly IReadOnlyDictionary<int, SpellMetadata> _byId;

    public SpellMetadataRegistry(IReadOnlyDictionary<int, SpellMetadata> spellsById)
    {
        _byId = spellsById;
    }

    /// <summary>
    /// Get spell metadata by SpellType ID (e.g., 32 for Magic Missile)
    /// </summary>
    public SpellMetadata? GetById(int spellId)
    {
        return _byId.TryGetValue(spellId, out var metadata) ? metadata : null;
    }

    /// <summary>
    /// Get spell metadata by SpellType enum
    /// </summary>
    public SpellMetadata? GetBySpellType(SpellType spellType)
    {
        return GetById((int)spellType);
    }

    /// <summary>
    /// The spell someone typed, by its number or its name. The start of a name works too; if several fit, the lowest
    /// number wins (legacy search_block, interpreter.c:671).
    /// </summary>
    public SpellMetadata? Find(string typed)
    {
        if (int.TryParse(typed, out var number))
        {
            return GetById(number);
        }

        return typed.Length == 0
            ? null
            : GetAll().FirstOrDefault(spell => spell.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Get all spell metadata, by number
    /// </summary>
    public IEnumerable<SpellMetadata> GetAll()
    {
        return _byId.Values.OrderBy(spell => spell.Id);
    }

    /// <summary>
    /// Get count of loaded spells
    /// </summary>
    public int Count => _byId.Count;

    /// <summary>
    /// Check if a spell exists by ID
    /// </summary>
    public bool HasSpell(int spellId)
    {
        return _byId.ContainsKey(spellId);
    }

    /// <summary>
    /// Check if a spell exists by SpellType
    /// </summary>
    public bool HasSpell(SpellType spellType)
    {
        return HasSpell((int)spellType);
    }
}
