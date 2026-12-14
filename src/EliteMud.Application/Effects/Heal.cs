using EliteMud.Application.Formulas;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Effects;

/// <summary>Restore this many hit points: what a heal comes to for one use.</summary>
public readonly record struct Heal(int Amount);

/// <summary><c>heal</c> in the content (legacy mag_points, magic.c:415).</summary>
public static class HealEffect
{
    public const string Kind = "heal";

    public const string Purpose = "restores hit points, up to the target's maximum";

    /// <summary>Hit points, at the level whoever uses it supplies: a caster's own.</summary>
    public static readonly NumberFormula<LevelInputs> Amount = new("amount", "hit points to restore");
}

/// <summary>Applies a heal to anyone, players and mobs alike.</summary>
public sealed class HealHandler(EffectiveStats stats)
{
    /// <summary>
    /// Heals the target up to their maximum. Returns the hit points it restored. A heal below 0 restores nothing: hurting
    /// someone takes an attack.
    /// </summary>
    public int Apply(Heal heal, ICombatant target)
    {
        // A mob's maximum can be more than hit points can hold
        var maximum = Math.Min(stats.Get(target, AffectLocation.MaxHit), short.MaxValue);
        var before = target.HitPoints;
        target.HitPoints = (short)Math.Min((long)before + Math.Max(heal.Amount, 0), maximum);
        return target.HitPoints - before;
    }
}
