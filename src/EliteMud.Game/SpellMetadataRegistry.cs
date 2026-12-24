namespace EliteMud.Game;

/// <summary>
/// Registry for spell metadata loaded from content/rules/spells
/// Provides fast lookups by spell number or name.
/// 
/// NOTE: Spell metadata is loaded once at server startup. To reload spell formulas
/// after editing a spell file, restart the server with: dotnet run --project src/EliteMud.Server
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

    public AbilityCatalog<SpellId> Catalog { get; }

    /// <summary>What spells are called, for telling of one: also those whose file was left out for an error.</summary>
    public IReadOnlyDictionary<SpellId, string> Names { get; }

    /// <param name="names">What the files call their spells (default: the names of the spells given)</param>
    public SpellMetadataRegistry(IReadOnlyDictionary<int, SpellMetadata> spellsById,
        AbilityCatalog<SpellId>? catalog = null, IReadOnlyDictionary<SpellId, string>? names = null)
    {
        _byId = spellsById;
        Catalog = catalog ?? new AbilityCatalog<SpellId>([]);
        Names = names ?? spellsById.ToDictionary(spell => new SpellId(spell.Key), spell => spell.Value.Name);
    }

    /// <summary>What the content says about a spell, or null if it doesn't define it.</summary>
    public SpellMetadata? Get(SpellId spell)
    {
        return _byId.TryGetValue(spell.Value, out var metadata) ? metadata : null;
    }

    /// <summary>
    /// Get all spell metadata, by number
    /// </summary>
    public IEnumerable<SpellMetadata> GetAll()
    {
        return _byId.Values.OrderBy(spell => spell.Id);
    }

    public IEnumerable<(SpellId Id, string Name, AbilityStatus Status)> PracticeEntries() =>
        _byId.Values.Select(spell => (new SpellId(spell.Id), spell.Name, spell.Status))
            .Concat(Catalog.Entries.Where(entry => entry.Status == AbilityStatus.Planned)
                .Select(entry => (entry.Id, entry.Name, entry.Status)));

    /// <summary>
    /// Get count of loaded spells
    /// </summary>
    public int Count => _byId.Count;
}
