using System.Diagnostics.CodeAnalysis;
using EliteMud.Application.Effects;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>
/// A spell the content makes of effects, with no class of its own. For now that is one effect, cast at the target it
/// takes: SingleEnemy for one that needs an attack, else SingleAlly, or Self too for one the loader adapted from content
/// written before effects.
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
            problems = [new ContentProblem("", "it has no effects, so it does nothing")];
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

        found.AddRange(metadata.Effects.Zip(bindings)
            .Where(pair => pair.Second.ForSkillsOnly)
            .Select(pair => new ContentProblem(pair.First.Locate("kind"),
                $"{pair.First.At} ({pair.First.Kind}) is for skills; a spell can't have it")));

        // What an effect is used with says whom it is for, whether or not the rest of it binds
        found.AddRange(metadata.Effects.Zip(bindings, (effect, binding) => binding.Hostile switch
            {
                true => WrongEnemy(metadata, effect),
                false => WrongAlly(metadata, effect),
                null => null // no kind there is, which is told
            })
            .OfType<string>().Distinct().Select(why => new ContentProblem(metadata.WrittenAs("targetType"), why)));

        if (found.Count > 0)
        {
            problems = found;
            return false;
        }

        problems = null;
        spell = new EffectSpell(metadata, bindings[0].Effect!);
        return true;
    }

    /// <summary>An effect that takes an attack is for an enemy, and the content must say so.</summary>
    private static string? WrongEnemy(SpellMetadata metadata, SpellEffect effect) =>
        IsFor(metadata, SpellTargetType.SingleEnemy)
            ? null
            : $"{metadata.TargetTypeLeftOut ?? $"is '{metadata.TargetType}'"}; {effect.Kind} is for targetType {SpellTargetType.SingleEnemy}";

    /// <summary>Any other is for whoever the spell helps; one adapted from older content may also be for its caster alone.</summary>
    private static string? WrongAlly(SpellMetadata metadata, SpellEffect effect)
    {
        SpellTargetType[] targets = effect.Adapted
            ? [SpellTargetType.Self, SpellTargetType.SingleAlly]
            : [SpellTargetType.SingleAlly];
        return targets.Any(target => IsFor(metadata, target))
            ? null
            : $"effects are for targetType {string.Join(" or ", targets)} for now, not '{metadata.TargetType}'";
    }

    private static bool IsFor(SpellMetadata metadata, SpellTargetType target) =>
        string.Equals(metadata.TargetType, target.ToString(), StringComparison.OrdinalIgnoreCase);
}
