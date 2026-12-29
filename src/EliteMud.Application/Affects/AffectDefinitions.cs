using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Game;

namespace EliteMud.Application.Affects;

/// <summary>The affects the game can give and restore, by source.</summary>
public sealed class AffectDefinitions
{
    private readonly Dictionary<AffectSource, IAffectDefinition> _definitions;
    private readonly IReadOnlyDictionary<AffectSource, string> _names;

    /// <param name="names">What sources are called, also those that give no affect now</param>
    public AffectDefinitions(
        IEnumerable<IAffectDefinition> definitions, IReadOnlyDictionary<AffectSource, string>? names = null)
    {
        _definitions = definitions.ToDictionary(definition => definition.Source);
        _names = names ?? new Dictionary<AffectSource, string>();
    }

    /// <summary>The affects of the spells that can be cast, and those with a file of their own.</summary>
    /// <param name="files">The affects with a file of their own: none unless given</param>
    public static AffectDefinitions Of(SpellRegistry spells, AffectCatalog? files = null)
    {
        files ??= AffectCatalog.Empty;
        return new AffectDefinitions(
            spells.GetAllSpells().Select(spell => spell.Affect).OfType<IAffectDefinition>().Concat(files.Definitions),
            spells.Names.Select(spell => KeyValuePair.Create(AffectSource.Spell(spell.Key), spell.Value))
                .Concat(files.Names).ToDictionary());
    }

    public IAffectDefinition? Find(AffectSource source) => _definitions.GetValueOrDefault(source);

    /// <summary>A source for the log, with its name if the content has one: "spell 3 'bless'".</summary>
    public string Describe(AffectSource source) =>
        _names.GetValueOrDefault(source) is { } name ? $"{source} '{name}'" : source.ToString();
}
