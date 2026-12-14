using EliteMud.Application.Skills;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>
/// One kind of effect the content can name, such as <c>heal</c>: its fields, how it comes to a concrete effect for one
/// use, and how what it did is told. Its handler applies the concrete effect.
/// </summary>
/// <typeparam name="TEffect">What one use comes to, such as <c>Heal(7)</c></typeparam>
/// <typeparam name="TResult">What its handler did, such as <c>Healed(2)</c></typeparam>
public abstract class EffectKind<TEffect, TResult>
{
    /// <summary>Its name in the content, e.g. "heal"</summary>
    public abstract string Kind { get; }

    /// <summary>What it does, for builders</summary>
    public abstract string Purpose { get; }

    /// <summary>Every field it takes; each is required, and no other is allowed.</summary>
    protected abstract IReadOnlyList<IEffectField> Fields { get; }

    /// <summary>The concrete effect for this use, with its formulas worked out at the use's level.</summary>
    protected abstract TEffect Resolve(BoundFields fields, EffectUse use);

    /// <summary>What those who see it are told.</summary>
    protected abstract IEnumerable<SkillMessage> Tell(TResult result, EffectUse use);

    /// <summary>The content's effect, bound to its handler, or every reason it can't be.</summary>
    internal EffectBinding Bind(
        SpellEffect content, string owner, FormulaEvaluator formulas, IEffectHandler<TEffect, TResult> handler)
    {
        var problems = content.Fields.Keys
            .Where(name => Fields.All(field => field.Name != name))
            .Select(name => $"{content.At} ({Kind}) has '{name}', which {Kind} doesn't take")
            .Concat(Fields
                .Where(field => string.IsNullOrWhiteSpace(content.Fields.GetValueOrDefault(field.Name)))
                .Select(field => $"{content.At} ({Kind}) has no {field.Name}, the {field.Purpose}"))
            .ToList();
        if (problems.Count > 0)
        {
            return new EffectBinding(null, problems);
        }

        var fields = new BoundFields(formulas, Fields.ToDictionary(
            field => field,
            field => (content.Fields[field.Name], $"{owner}.{content.Locate(field.Name)}")));
        return new EffectBinding(new Bound(this, fields, handler), []);
    }

    private sealed class Bound(
        EffectKind<TEffect, TResult> kind, BoundFields fields, IEffectHandler<TEffect, TResult> handler) : IBoundEffect
    {
        public IEffectOutcome Apply(EffectUse use)
        {
            var result = handler.Apply(kind.Resolve(fields, use), use.Target);
            return new EffectOutcome<TResult>(result, kind.Tell(result, use).ToList());
        }

        public IEnumerable<FormulaSlot> FormulaSlots => fields.Slots;
    }
}
