using System.Globalization;

namespace EliteMud.Game;

/// <summary>
/// Every skill and spell the content defines, planned and disabled ones included, by what someone types for it: its
/// number, its slug or its full name, whatever the case. The start of a name, a command's alias and an ability only a
/// save remembers aren't found. Builders' references go through <see cref="AbilityCatalog{TId}"/>.
/// </summary>
/// <remarks>
/// No two abilities share a number, slug or name, or the server doesn't start (docs/content-schema.md, Ability
/// identities). Should two do so anyway, that text finds neither: no kind goes before the other.
/// </remarks>
public sealed class AbilityLookup
{
    private readonly Dictionary<string, AbilityIdentity<AbilityId>> _byText;

    public AbilityLookup(AbilityCatalog<SkillId> skills, AbilityCatalog<SpellId> spells)
    {
        var known = skills.Entries
            .Select(skill => (Number: skill.Id.Value,
                Ability: new AbilityIdentity<AbilityId>(skill.Id, skill.Slug, skill.Name, skill.Status)))
            .Concat(spells.Entries.Select(spell => (Number: spell.Id.Value,
                Ability: new AbilityIdentity<AbilityId>(spell.Id, spell.Slug, spell.Name, spell.Status))));

        _byText = known
            .SelectMany(entry => Texts(entry.Number, entry.Ability.Slug, entry.Ability.Name).OfType<string>()
                .Select(text => (Text: text, entry.Ability)))
            .GroupBy(entry => entry.Text, entry => entry.Ability, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Distinct().Count() == 1)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The ability with that number, slug or full name, or null if there is none.</summary>
    public AbilityIdentity<AbilityId>? Find(string typed) => _byText.GetValueOrDefault(typed.Trim());

    /// <summary>
    /// What finds an ability: its number, its slug and its name, in that order, each null if it has none. The check for
    /// abilities that clash reads the same, so it can't allow what the lookup can't tell apart.
    /// </summary>
    public static IReadOnlyList<string?> Texts(int? number, string? slug, string? name) =>
    [
        number is >= 1 ? number.Value.ToString(CultureInfo.InvariantCulture) : null,
        string.IsNullOrWhiteSpace(slug) ? null : slug.Trim(),
        string.IsNullOrWhiteSpace(name) ? null : name.Trim()
    ];
}
