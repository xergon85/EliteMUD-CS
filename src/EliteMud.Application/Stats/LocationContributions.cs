using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// What worn gear and active affects add to a modifiable stat. They name the stat they change by a location code
/// (<see cref="AffectLocation"/>), as saves and items still do; this is the one place that reads those codes for one.
/// </summary>
internal static class LocationContributions
{
    public static IEnumerable<StatModifier<T>> Of<T>(ICombatant combatant) where T : IModifiableStat =>
        combatant.Affects.Select(affect => (affect.Location, affect.Modifier))
            .Concat(combatant.Equipment.Values
                .SelectMany(item => item.Definition.Affects)
                .Select(affect => (affect.Location, affect.Modifier)))
            .Where(contribution => contribution.Location == T.Location)
            .Select(contribution => new StatModifier<T>(contribution.Modifier));
}
