using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The compatibility adapter for location codes (<see cref="AffectLocation"/>), which saves, items and affects still
/// use. Its list says which stat each code stands for; it turns gear and affects carrying a code into that stat's
/// modifiers, and a read by code into that stat's typed read. A stat without a code isn't on it.
/// </summary>
internal sealed class LegacyLocations : IStatContributions
{
    private static readonly (AffectLocation Code, Type Stat, Func<StatReader, ICombatant, int> Read)[] Stats =
    [
        (AffectLocation.Strength, typeof(Strength), (stats, combatant) => stats.Read<Strength>(combatant).Value),
        (AffectLocation.Hitroll, typeof(Hitroll), (stats, combatant) => stats.Read<Hitroll>(combatant).Value)
    ];

    public IEnumerable<StatModifier<T>> Of<T>(ICombatant combatant) where T : IModifiableStat
    {
        var code = Stats.Where(entry => entry.Stat == typeof(T)).Select(entry => (AffectLocation?)entry.Code)
            .SingleOrDefault();
        if (code is null)
        {
            return [];
        }

        return combatant.Affects.Select(affect => (affect.Location, affect.Modifier))
            .Concat(combatant.Equipment.Values
                .SelectMany(item => item.Definition.Affects)
                .Select(affect => (affect.Location, affect.Modifier)))
            .Where(contribution => contribution.Location == code)
            .Select(contribution => new StatModifier<T>(contribution.Modifier));
    }

    /// <summary>The typed read of the stat a code stands for; false when the code is on no stat yet.</summary>
    public static bool TryRead(StatReader stats, ICombatant combatant, AffectLocation code, out int value)
    {
        foreach (var entry in Stats)
        {
            if (entry.Code == code)
            {
                value = entry.Read(stats, combatant);
                return true;
            }
        }

        value = 0;
        return false;
    }
}
