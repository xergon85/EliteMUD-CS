using System.Collections.Immutable;
using EliteMud.Application.Affects;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>
/// One kind of effect the content can name, such as <c>heal</c>: its fields, how it comes to a concrete effect for one
/// use, and how what it did is told. Its handler applies the concrete effect.
/// </summary>
/// <typeparam name="TUse">
/// What using it takes: a <see cref="FriendlyUse"/>, or a <see cref="HostileUse"/>, which takes an attack
/// </typeparam>
/// <typeparam name="TEffect">What one use comes to, such as <c>Heal(7)</c></typeparam>
/// <typeparam name="TResult">What its handler did, such as <c>Healed(2)</c></typeparam>
public abstract class EffectKind<TUse, TEffect, TResult> where TUse : IEffectUse
{
    /// <summary>Its name in the content, e.g. "heal"</summary>
    public abstract string Kind { get; }

    /// <summary>What it does, for builders</summary>
    public abstract string Purpose { get; }

    /// <summary>Every field it takes, and no other: each is required unless it has a default.</summary>
    public abstract IReadOnlyList<EffectField> Fields { get; }

    /// <summary>
    /// Whether only a skill can have it: it needs the fight that a skill's hit starts before its effects, and the skill's
    /// texts to tell it. Casting a spell does neither.
    /// </summary>
    public virtual bool ForSkillsOnly => false;

    /// <summary>
    /// Whether what it says only adds to what it belongs to, so that a hit still needs a text of its own
    /// (<see cref="IEffectOutcome.OnlyAdds"/>).
    /// </summary>
    protected virtual bool OnlyAdds => false;

    /// <summary>The field that names another skill by its slug; null for a kind without one.</summary>
    protected virtual EffectField<string>? SkillField => null;

    /// <summary>The concrete effect for this use, with its numbers worked out at the use's level.</summary>
    protected abstract TEffect Resolve(BoundFields fields, TUse use);

    /// <summary>
    /// The affect the effect gives, made once from its fields for the one it belongs to when the content binds; null
    /// for a kind that gives none. That one definition gives it at each use
    /// (<see cref="Resolve(BoundFields, TUse, IAffectDefinition)"/>) and restores it from a save, which needs no use.
    /// </summary>
    protected virtual IAffectDefinition? Affect(BoundFields fields, EffectOwner owner) => null;

    /// <summary>The concrete effect for this use of a kind that gives an affect: the one <see cref="Affect"/> made.</summary>
    protected virtual TEffect Resolve(BoundFields fields, TUse use, IAffectDefinition affect) =>
        Resolve(fields, use);

    /// <summary>
    /// Whether this concrete effect does something to the one it is used on. A kind that can be only about whoever uses it
    /// says so here, and is then applied also when the other has died or left.
    /// </summary>
    protected virtual bool OnTarget(TEffect effect) => true;

    /// <summary>What those who see it are told, by the name of what the effect belongs to.</summary>
    protected abstract IEnumerable<SkillMessage> Tell(TResult result, TUse use, EffectOwner owner);

    /// <summary>The content's effect, bound to its handler, or every reason it can't be.</summary>
    /// <param name="declared">The kind as the catalog read and checked it when it was added</param>
    /// <remarks>An effect with any problem isn't bound, so no part of it is ever used.</remarks>
    internal EffectBinding Bind(
        SpellEffect content, EffectOwner owner, EffectDeclaration declared, FormulaEvaluator formulas,
        IReadOnlyList<StatInfo> stats, IEffectHandler<TUse, TEffect, TResult> handler)
    {
        var reader = new FieldReader(declared.Kind, owner.Name, content.Locate, formulas, stats);
        var fields = reader.Object(content.Fields, "", declared.Fields);
        if (reader.Problems.Count > 0)
        {
            return new EffectBinding(null, reader.Problems, TUse.Hostile, ForSkillsOnly);
        }

        var otherSkill = SkillField is { } field
            ? new SkillReference(fields.Get(field), content.Locate(field.Name))
            : null;
        return new EffectBinding(
            new Bound(this, fields, owner, Affect(fields, owner), otherSkill, reader.Slots, handler), [], TUse.Hostile,
            ForSkillsOnly);
    }

    private sealed class Bound(
        EffectKind<TUse, TEffect, TResult> kind, BoundFields fields, EffectOwner owner, IAffectDefinition? affect,
        SkillReference? otherSkill, IReadOnlyList<FormulaSlot> formulas, IEffectHandler<TUse, TEffect, TResult> handler)
        : IBoundEffect<TUse>
    {
        public IAffectDefinition? Affect => affect;

        public SkillReference? OtherSkill => otherSkill;

        public PreparedEffect Prepare(TUse use)
        {
            var effect = affect is null ? kind.Resolve(fields, use) : kind.Resolve(fields, use, affect);
            return new PreparedEffect(() =>
            {
                var result = handler.Apply(effect, use);
                return new EffectOutcome<TResult>(result, kind.Tell(result, use, owner).ToList())
                {
                    OnlyAdds = kind.OnlyAdds
                };
            }, kind.OnTarget(effect));
        }

        public IEnumerable<FormulaSlot> FormulaSlots => formulas;
    }
}

/// <summary>
/// A kind as the catalog read it once, when it was added: its fields copied, so the declaration its defaults were
/// checked against is the one that binds.
/// </summary>
internal sealed record EffectDeclaration(string Kind, string Purpose, ImmutableArray<EffectField> Fields);
