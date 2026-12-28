namespace EliteMud.Game;

public enum AbilityStatus
{
    Active,
    Planned,
    Disabled
}

public sealed record AbilityIdentity<TId>(TId Id, string Slug, string Name, AbilityStatus Status)
    where TId : struct
{
    /// <summary>The words its file asks for, to use it by when typed: the first is its own name for itself. Often none.</summary>
    public IReadOnlyList<CommandWord> Commands { get; init; } = [];
}

/// <summary>A word an ability asks for as its command, in lower case, and where that is written.</summary>
/// <param name="File">Its file, from the content folder</param>
/// <param name="At">The field, as written in the file</param>
public sealed record CommandWord(string Word, string File, string At);

/// <summary>Builder lookups within one kind of ability, including entries without gameplay.</summary>
public sealed class AbilityCatalog<TId> where TId : struct
{
    private readonly Dictionary<TId, AbilityIdentity<TId>> _byId;
    private readonly Dictionary<string, TId> _bySlug;

    public AbilityCatalog(IEnumerable<AbilityIdentity<TId>> entries)
    {
        _byId = entries.ToDictionary(entry => entry.Id);
        _bySlug = _byId.Values.ToDictionary(entry => entry.Slug, entry => entry.Id, StringComparer.Ordinal);
    }

    public IReadOnlyCollection<AbilityIdentity<TId>> Entries => _byId.Values;
    public bool TryResolve(string slug, out TId id) => _bySlug.TryGetValue(slug, out id);
    public string? SlugOf(TId id) => _byId.GetValueOrDefault(id)?.Slug;
}
