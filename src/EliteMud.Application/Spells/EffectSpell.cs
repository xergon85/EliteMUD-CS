using System.Diagnostics.CodeAnalysis;
using EliteMud.Application.Effects;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>
/// A spell the content makes of effects, with no class of its own. For now that is one effect, written for a
/// SingleAlly spell, or adapted by the loader from content written before effects, whatever its target.
/// </summary>
public sealed class EffectSpell : ISpellHandler, IFormulaSource
{
    private EffectSpell(SpellMetadata metadata, IBoundEffect effect)
    {
        Metadata = metadata;
        Effect = effect;
    }

    public SpellId Id => new(Metadata.Id);

    public SpellMetadata Metadata { get; }

    public IBoundEffect Effect { get; }

    public IEnumerable<FormulaSlot> FormulaSlots => Effect.FormulaSlots;

    /// <summary>The spell the content's effects make, or why it can't be cast. Every effect is checked first.</summary>
    public static bool TryBind(
        SpellMetadata metadata, EffectCatalog catalog,
        [NotNullWhen(true)] out EffectSpell? spell, [NotNullWhen(false)] out string? why)
    {
        spell = null;
        if (metadata.Effects == null)
        {
            why = "it has no effects, and no spell class is written for it";
            return false;
        }

        var bindings = metadata.Effects.Select(effect => catalog.Bind(effect, metadata.Name)).ToList();
        var problems = bindings.SelectMany(binding => binding.Problems).ToList();
        if (bindings.Count != 1)
        {
            problems.Add($"a spell has one effect for now, and this one has {bindings.Count}");
        }

        if (metadata.Effects.Any(effect => !effect.Adapted)
            && !string.Equals(metadata.TargetType, nameof(SpellTargetType.SingleAlly), StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"effects are for targetType SingleAlly for now, not '{metadata.TargetType}'");
        }

        if (problems.Count > 0)
        {
            why = string.Join("; ", problems);
            return false;
        }

        why = null;
        spell = new EffectSpell(metadata, bindings[0].Effect!);
        return true;
    }
}
