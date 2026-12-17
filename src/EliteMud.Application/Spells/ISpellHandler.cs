using EliteMud.Application.Affects;
using EliteMud.Application.Effects;
using EliteMud.Game;

namespace EliteMud.Application.Spells;

/// <summary>
/// A spell to cast: what the content says about casting it, and the effect it has. What every spell has in common, such
/// as who may cast it and whether it fails, is in <see cref="SpellCasting"/>.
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

    /// <summary>What it does to its target, which says what casting it takes.</summary>
    IBoundEffect Effect { get; }

    /// <summary>
    /// Whether casting it at someone takes an <see cref="EliteMud.Application.Combat.Attack"/> (legacy
    /// spell_info.offensive).
    /// </summary>
    bool IsHarmful => Effect is IBoundEffect<HostileUse>;

    /// <summary>The affect it gives, if any.</summary>
    IAffectDefinition? Affect => Effect.Affect;
}
