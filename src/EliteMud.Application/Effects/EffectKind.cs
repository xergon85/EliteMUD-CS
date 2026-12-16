using System.Collections.Immutable;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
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

    /// <summary>Every field it takes, and no other: each is required unless it has a default.</summary>
    public abstract IReadOnlyList<EffectField> Fields { get; }

    /// <summary>The concrete effect for this use, with its numbers worked out at the use's level.</summary>
    protected abstract TEffect Resolve(BoundFields fields, EffectUse use);

    /// <summary>What those who see it are told.</summary>
    protected abstract IEnumerable<SkillMessage> Tell(TResult result, EffectUse use);

    /// <summary>The content's effect, bound to its handler, or every reason it can't be.</summary>
    /// <param name="declared">The kind as the catalog read and checked it when it was added</param>
    /// <remarks>An effect with any problem isn't bound, so no part of it is ever used.</remarks>
    internal EffectBinding Bind(
        SpellEffect content, string owner, EffectDeclaration declared, FormulaEvaluator formulas,
        IReadOnlyList<StatInfo> stats, IEffectHandler<TEffect, TResult> handler)
    {
        var reader = new FieldReader(declared.Kind, owner, formulas, stats);
        var fields = reader.Object(content.Fields, content.At, content.Locate, declared.Fields);
        return reader.Problems.Count > 0
            ? new EffectBinding(null, reader.Problems)
            : new EffectBinding(new Bound(this, fields, reader.Slots, handler), []);
    }

    private sealed class Bound(
        EffectKind<TEffect, TResult> kind, BoundFields fields, IReadOnlyList<FormulaSlot> formulas,
        IEffectHandler<TEffect, TResult> handler) : IBoundEffect
    {
        public IEffectOutcome Apply(EffectUse use)
        {
            var result = handler.Apply(kind.Resolve(fields, use), use.Target);
            return new EffectOutcome<TResult>(result, kind.Tell(result, use).ToList());
        }

        public IEnumerable<FormulaSlot> FormulaSlots => formulas;
    }
}

/// <summary>
/// A kind as the catalog read it once, when it was added: its fields copied, so the declaration its defaults were
/// checked against is the one that binds.
/// </summary>
internal sealed record EffectDeclaration(string Kind, string Purpose, ImmutableArray<EffectField> Fields);
