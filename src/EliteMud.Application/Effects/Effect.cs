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
/// An effect from the content, checked and bound to its handler when the content loads. Using it is all a caller does.
/// </summary>
public interface IBoundEffect : IFormulaSource
{
    IEffectOutcome Apply(EffectUse use);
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
