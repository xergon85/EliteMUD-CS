using EliteMud.Application.Affects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>What every affect made by content has in common, whether an effect writes it whole or it has a file of its own.</summary>
internal static class AffectParts
{
    private static readonly StatField Stat = new("stat", "stat it changes");

    /// <summary>Worked out again when a saved affect is restored, so it may not roll.</summary>
    private static readonly NumberField<LevelInputs> Amount =
        new("modifier", "amount it changes the stat by, at the level it is given at", Randomness.Forbidden);

    /// <summary>The stats an affect changes, and by how much.</summary>
    public static readonly ListField<AffectBonus> Modifiers = new("modifiers", "stats it changes",
        new ObjectField<AffectBonus>("bonus", "stat and the amount it changes",
            bonus => Bonus(bonus.Get(Stat), bonus.Get(Amount)), Stat, Amount))
    {
        // Each stat once, so what the affect gives a stat is written in one place
        AtLeastOne = true, UniqueBy = (Stat, bonus => bonus.Stat.Key)
    };

    /// <summary>
    /// Puts a fresh affect on anyone, players and mobs alike, in one step. One of its source that is on already is renewed:
    /// the time is what <paramref name="renew"/> makes of the hours left and the fresh ones, and the rest is the fresh one's.
    /// </summary>
    /// <returns>The hours the one that was on had left; null if none was</returns>
    public static int? Give(ICombatant target, Affect fresh, Func<int, int, int> renew)
    {
        var left = target.Affects.FirstOrDefault(on => on.Source == fresh.Source)?.DurationHours;
        if (left is { } hours)
        {
            fresh.DurationHours = renew(hours, fresh.DurationHours);
        }

        target.AddAffect(fresh);
        return left;
    }

    /// <summary>A bonus to the stat the content names: the catalog's stat makes it, by the level given.</summary>
    private static AffectBonus Bonus(StatInfo stat, BoundNumber<LevelInputs> amount) =>
        stat.Bonus(level => amount.At(new LevelInputs(level)))
        ?? throw new InvalidOperationException($"Stat '{stat.Key}' takes no modifier, so no affect can change it.");
}
