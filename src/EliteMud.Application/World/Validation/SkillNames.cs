using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>
/// The skills other content can name, by the slugs of their files in content/rules/skills, also those the game can't use
/// yet. A file that is left out for a mistake of its own still has its name, so that one mistake isn't told again at
/// every mob that knows the skill.
/// </summary>
public sealed class SkillNames
{
    private readonly Dictionary<string, SkillId?> _bySlug = new(StringComparer.Ordinal);

    /// <param name="leftOut">Slugs of files that aren't in the catalog, with their number if it can be told</param>
    public SkillNames(AbilityCatalog<SkillId> catalog, IEnumerable<KeyValuePair<string, SkillId?>>? leftOut = null)
    {
        foreach (var skill in catalog.Entries)
        {
            _bySlug[skill.Slug] = skill.Id;
        }

        foreach (var (slug, id) in leftOut ?? [])
        {
            _bySlug.TryAdd(slug, id);
        }
    }

    /// <summary>
    /// Whether the content has any skill. Without one no name can be judged, and that there is none is told where the
    /// skills are read.
    /// </summary>
    public bool AreThere => _bySlug.Count > 0;

    /// <param name="id">Null for a skill whose file doesn't say which number it has</param>
    /// <returns>Whether a skill has the name</returns>
    public bool TryFind(string slug, out SkillId? id) => _bySlug.TryGetValue(slug, out id);

    /// <summary>The name of the skill with legacy's number, or null.</summary>
    public string? NameOf(SkillId id) => _bySlug.FirstOrDefault(skill => skill.Value == id).Key;

    /// <summary>" (did you mean 'dodge'?)", or "" when no name is near.</summary>
    internal string Suggestion(string written) => ClosestName.Suggestion(written, _bySlug.Keys);
}
