using System.Globalization;
using EliteMud.Application.Affects;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>
/// Who uses an effect, on whom, at what level, and through which spell, so the effect can tell what happened.
/// Casting supplies the caster's level.
/// </summary>
public sealed record EffectUse(ISpellHandler Spell, ICombatant Actor, ICombatant Target, int Level);

/// <summary>
/// What an effect from the content belongs to, as it binds: the source of the affect it may give, such as spell 3, and
/// its name in the content, which problems and formulas are named by, such as "bless".
/// </summary>
public sealed record EffectOwner(AffectSource Source, string Name)
{
    /// <summary>The name as affects and stat show it: "bless" is Bless.</summary>
    public string DisplayName => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Name);
}

/// <summary>
/// An effect from the content, checked and bound to its handler when the content loads. Using it is all a caller does.
/// </summary>
public interface IBoundEffect : IFormulaSource
{
    /// <summary>
    /// The concrete effect for this use, every number worked out, with nothing changed yet: a formula that fails
    /// fails here, before anyone pays for the use.
    /// </summary>
    /// <exception cref="EliteMud.Scripting.FormulaEvaluationException">If a formula fails for this use</exception>
    PreparedEffect Prepare(EffectUse use);

    /// <summary>Prepares it and applies it at once.</summary>
    IEffectOutcome Apply(EffectUse use) => Prepare(use).Apply();

    /// <summary>The affect it gives, bound with it, so a saved one can be restored before anyone uses it; null if none.</summary>
    IAffectDefinition? Affect { get; }
}

/// <summary>An effect worked out for one use, which changes nothing until it is applied, once.</summary>
public sealed class PreparedEffect(Func<IEffectOutcome> apply)
{
    private Func<IEffectOutcome>? _apply = apply;

    /// <exception cref="InvalidOperationException">If it was applied already</exception>
    public IEffectOutcome Apply() => (Interlocked.Exchange(ref _apply, null)
        ?? throw new InvalidOperationException(
            "This effect was applied already; prepare it again for another use."))();
}

/// <summary>Applies one kind of concrete effect, such as a <see cref="Heal"/>, to anyone, and says what it did.</summary>
public interface IEffectHandler<TEffect, TResult>
{
    TResult Apply(TEffect effect, ICombatant target);
}

/// <summary>What an effect did, told to those who see it.</summary>
public interface IEffectOutcome
{
    IReadOnlyList<SkillMessage> Messages { get; }
}

/// <summary>What an effect did, as its own result, such as <see cref="Healed"/>, and as messages.</summary>
public sealed record EffectOutcome<TResult>(TResult Result, IReadOnlyList<SkillMessage> Messages) : IEffectOutcome;
