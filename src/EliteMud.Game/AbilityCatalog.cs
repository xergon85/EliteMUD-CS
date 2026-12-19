namespace EliteMud.Game;

public enum AbilityStatus
{
    Active,
    Planned,
    Disabled
}

public sealed record AbilityIdentity<TId>(TId Id, string Slug, string Name, AbilityStatus Status)
    where TId : struct;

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
