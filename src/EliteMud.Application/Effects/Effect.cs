using System.Globalization;
using EliteMud.Application.Affects;
using EliteMud.Application.Combat;
using EliteMud.Application.Skills;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>
/// One use of an effect: who uses it on whom, at what level, and what gave it, such as a cast of spell 3 or a use of
/// skill 323. There are two, and a kind of effect takes one of them: <see cref="FriendlyUse"/> or
/// <see cref="HostileUse"/>.
/// </summary>
public interface IEffectUse
{
    /// <summary>Whether it takes an <see cref="Attack"/>, so a spell made of such an effect is cast at an enemy.</summary>
    static abstract bool Hostile { get; }

    /// <summary>Whoever uses it supplies the level; casting the caster's own.</summary>
    int Level { get; }

    AffectOrigin Origin { get; }
}

/// <summary>Using an effect on someone it helps, oneself included. The attack rules have no say in it.</summary>
public sealed class FriendlyUse(ICombatant actor, ICombatant target, int level, AffectOrigin origin) : IEffectUse
{
    public static bool Hostile => false;

    public ICombatant Actor => actor;

    public ICombatant Target => target;

    public int Level => level;

    public AffectOrigin Origin => origin;
}

/// <summary>
/// Using an effect against someone: the attack the rules let through says who does it to whom, and nothing else does.
/// Like the attack, it is only valid right now.
/// </summary>
public sealed class HostileUse(Attack attack, int level, AffectOrigin origin) : IEffectUse
{
    public static bool Hostile => true;

    public Attack Attack { get; } = attack ?? throw new ArgumentNullException(nameof(attack));

    public int Level => level;

    public AffectOrigin Origin => origin;
}

/// <summary>
/// What an effect from the content belongs to, as it binds: the source of the affect it may give, such as spell 3, and
/// its name in the content, such as "bless", which what it does is told by, and problems and formulas are named by.
/// </summary>
public sealed record EffectOwner(AffectSource Source, string Name)
{
    /// <summary>
    /// What is read when it hurts or kills someone, if what it belongs to has texts of its own, as a skill has. Null when
    /// the kind of effect tells it by the name.
    /// </summary>
    public SkillTexts? Texts { get; init; }

    /// <summary>Whether it is what a miss does, which is told as a miss before any effect.</summary>
    public bool Missed { get; init; }

    /// <summary>The name as affects and stat show it: "bless" is Bless.</summary>
    public string DisplayName => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Name);
}

/// <summary>
/// An effect from the content, checked and bound to its handler when the content loads. Using it takes what its kind
/// asks for (<see cref="IBoundEffect{TUse}"/>).
/// </summary>
public interface IBoundEffect : IFormulaSource
{
    /// <summary>The affect it gives, bound with it, so a saved one can be restored before anyone uses it; null if none.</summary>
    IAffectDefinition? Affect { get; }

    /// <summary>
    /// The skill it names, looked up at the use; null if none. Whether there is such a skill isn't known before every
    /// skill is bound, so whoever binds them asks then.
    /// </summary>
    SkillReference? OtherSkill => null;
}

/// <summary>A skill that an effect in the content names.</summary>
/// <param name="Path">Where it is named, for problems, such as "onHit[0].skill"</param>
public sealed record SkillReference(string Slug, string Path);

/// <summary>A bound effect and the use it takes, so one that needs an attack can't be used without.</summary>
public interface IBoundEffect<TUse> : IBoundEffect where TUse : IEffectUse
{
    /// <summary>
    /// The concrete effect for this use, every number worked out, with nothing changed yet: a formula that fails
    /// fails here, before anyone pays for the use.
    /// </summary>
    /// <exception cref="EliteMud.Scripting.FormulaEvaluationException">If a formula fails for this use</exception>
    PreparedEffect Prepare(TUse use);

    /// <summary>Prepares it and applies it at once.</summary>
    IEffectOutcome Apply(TUse use) => Prepare(use).Apply();
}

/// <summary>
/// An effect worked out for one use, which changes nothing until it is applied. That happens once, whether or not it
/// succeeds: one that failed halfway isn't tried again.
/// </summary>
/// <param name="onTarget">Whether it does something to the one it is used on, and not only to whoever uses it</param>
public sealed class PreparedEffect(Func<IEffectOutcome> apply, bool onTarget = true)
{
    private Func<IEffectOutcome>? _apply = apply;

    /// <summary>Whether it needs the one it is used on, so that it can't be applied when they have died or left.</summary>
    public bool OnTarget => onTarget;

    /// <exception cref="InvalidOperationException">If it was applied already</exception>
    public IEffectOutcome Apply() => (Interlocked.Exchange(ref _apply, null)
        ?? throw new InvalidOperationException(
            "This effect was applied already; prepare it again for another use."))();
}

/// <summary>
/// Applies one kind of concrete effect, such as a <see cref="Heal"/>, to whoever its use says, and says what it did.
/// </summary>
public interface IEffectHandler<TUse, TEffect, TResult> where TUse : IEffectUse
{
    TResult Apply(TEffect effect, TUse use);
}

/// <summary>What an effect did, told to those who see it.</summary>
public interface IEffectOutcome
{
    IReadOnlyList<SkillMessage> Messages { get; }

    /// <summary>
    /// Whether the messages only add to a hit, and don't tell it: damage tells the hit, with how much it was, and an affect
    /// that lands says only that.
    /// </summary>
    bool OnlyAdds => false;
}

/// <summary>What an effect did, as its own result, such as <see cref="Healed"/>, and as messages.</summary>
public sealed record EffectOutcome<TResult>(TResult Result, IReadOnlyList<SkillMessage> Messages) : IEffectOutcome
{
    public bool OnlyAdds { get; init; }
}
