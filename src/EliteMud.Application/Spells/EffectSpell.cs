using System.Diagnostics.CodeAnalysis;
using EliteMud.Application.Affects;
using EliteMud.Application.Effects;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>
/// A spell the content makes of effects, with no class of its own. For now that is one effect, written for a
/// SingleAlly spell, or adapted by the loader from content written before effects for a Self or SingleAlly one.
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

    /// <summary>The affect its effect gives, bound with it, if any.</summary>
    public IAffectDefinition? Affect => Effect.Affect;

    public IEnumerable<FormulaSlot> FormulaSlots => Effect.FormulaSlots;

    /// <summary>
    /// The spell the content's effects make, or every reason it can't be cast, each at its path in the spell. Every
    /// effect is checked first.
    /// </summary>
    public static bool TryBind(
        SpellMetadata metadata, EffectCatalog catalog,
        [NotNullWhen(true)] out EffectSpell? spell, [NotNullWhen(false)] out IReadOnlyList<ContentProblem>? problems)
    {
        spell = null;
        if (metadata.Effects == null)
        {
            problems = [new ContentProblem("", "it has no effects, and no spell class is written for it")];
            return false;
        }

        var owner = new EffectOwner(AffectSource.Spell(new SpellId(metadata.Id)), metadata.Name);
        var bindings = metadata.Effects.Select(effect => catalog.Bind(effect, owner)).ToList();
        var found = bindings.SelectMany(binding => binding.Problems).ToList();
        if (bindings.Count != 1)
        {
            found.Add(new ContentProblem(metadata.WrittenAs("effects"),
                $"a spell has one effect for now, and this one has {bindings.Count}"));
        }

        // Effects are used on whoever the spell helps; one adapted from older content may also be for its caster alone
        string[] targets = metadata.Effects.All(effect => effect.Adapted)
            ? [nameof(SpellTargetType.Self), nameof(SpellTargetType.SingleAlly)]
            : [nameof(SpellTargetType.SingleAlly)];
        if (!targets.Contains(metadata.TargetType, StringComparer.OrdinalIgnoreCase))
        {
            found.Add(new ContentProblem(metadata.WrittenAs("targetType"),
                $"effects are for targetType {string.Join(" or ", targets)} for now, not '{metadata.TargetType}'"));
        }

        if (found.Count > 0)
        {
            problems = found;
            return false;
        }

        problems = null;
        spell = new EffectSpell(metadata, bindings[0].Effect!);
        return true;
    }
}
