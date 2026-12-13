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

    /// <summary>What the content says about a spell, or null if it doesn't define it.</summary>
    public SpellMetadata? Get(SpellId spell)
    {
        return _byId.TryGetValue(spell.Value, out var metadata) ? metadata : null;
    }

    /// <summary>
    /// The spell someone typed, by its number or its name. The start of a name works too; if several fit, the lowest
    /// number wins (legacy search_block, interpreter.c:671).
    /// </summary>
    public SpellMetadata? Find(string typed)
    {
        if (int.TryParse(typed, out var number))
        {
            return Get(new SpellId(number));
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

    /// <summary>Whether the content defines a spell.</summary>
    public bool HasSpell(SpellId spell)
    {
        return _byId.ContainsKey(spell.Value);
    }
}
