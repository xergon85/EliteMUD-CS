using EliteMud.Application.Affects;
using EliteMud.Application.Effects;
using EliteMud.Application.Stats;
using EliteMud.Game;

namespace EliteMud.Application.Spells;

/// <summary>
/// Result of a spell cast.
/// </summary>
public sealed record SpellCastResult(
    bool Success,
    string? Message,
    int? Damage = null,
    int? Healing = null,
    bool ImprovedSpell = false);

/// <summary>
/// What one spell does to its target. What every spell has in common, such as who may cast it and whether it fails, is
/// in <see cref="SpellCasting"/>.
/// </summary>
public interface ISpellHandler
{
    SpellId Id { get; }

    /// <summary>What the spell's file under content/rules/spells says about it.</summary>
    SpellMetadata Metadata { get; }

    string Name => Metadata.Name;

    int ManaCost => Metadata.ManaCost;

    /// <summary>The lowest position to cast it in (legacy spell_info.minimum_position).</summary>
    Position MinimumPosition => Metadata.MinimumPosition;

    /// <summary>Combat rounds the caster must wait afterwards (legacy spell_info.beats).</summary>
    int WaitStateRounds => Metadata.WaitStateRounds;

    SpellTargetType TargetType => Enum.Parse<SpellTargetType>(Metadata.TargetType, ignoreCase: true);

    /// <summary>
    /// Whether casting it at someone takes an <see cref="EliteMud.Application.Combat.Attack"/> (legacy
    /// spell_info.offensive).
    /// </summary>
    bool IsHarmful => TargetType == SpellTargetType.SingleEnemy;

    /// <summary>The damage it does, or null if it isn't a damage spell. 0 is a hit that hurts nobody.</summary>
    int? CalculateDamage(ICombatant caster, ICombatant target) => null;

    /// <summary>The save that halves its damage, if any (legacy mag_damage savetype).</summary>
    SavingThrow? DamageSave => null;

    /// <summary>The effect the content made it of, or null for a spell written as a class.</summary>
    IBoundEffect? Effect => null;

    /// <summary>The affect it gives, if any.</summary>
    IAffectDefinition? Affect => null;
}

/// <summary>
/// A spell written as a class for one spell number. The number is the class's own, so a class whose definition the
/// content lacks is left out before it is made.
/// </summary>
public interface IWrittenSpell : ISpellHandler
{
    static abstract SpellId Number { get; }

    /// <summary>
    /// What it is cast at. The definition must say the same, or the registry leaves the spell out: the class is written
    /// for that target alone.
    /// </summary>
    static abstract SpellTargetType Target { get; }
}
