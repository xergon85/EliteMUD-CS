using EliteMud.Application.Effects;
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

    /// <summary>What content/spells/spells.json says about this spell.</summary>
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
    AffectLocation? DamageSave => null;

    /// <summary>The heal it gives at the level supplied, or null if it doesn't heal. Each call rolls afresh.</summary>
    Heal? HealAt(int level) => null;

    /// <summary>The affects it gives, if any.</summary>
    List<Affect> CreateAffects(ICombatant caster, ICombatant target) => [];
}
