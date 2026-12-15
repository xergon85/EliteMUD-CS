using EliteMud.Application.Spells;
using EliteMud.Game;

namespace EliteMud.Application.Affects;

/// <summary>The affects the game can give and restore, by source.</summary>
public sealed class AffectDefinitions
{
    private readonly Dictionary<AffectSource, IAffectDefinition> _definitions;

    public AffectDefinitions(IEnumerable<IAffectDefinition> definitions)
    {
        _definitions = definitions.ToDictionary(definition => definition.Source);
    }

    /// <summary>The affects of the spells that can be cast.</summary>
    public static AffectDefinitions Of(SpellRegistry spells) =>
        new(spells.GetAllSpells().Select(spell => spell.Affect).OfType<IAffectDefinition>());

    public IAffectDefinition? Find(AffectSource source) => _definitions.GetValueOrDefault(source);
}
