using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The modifiers of a character's active affects, each typed by its definition when the affect was given or restored
/// (<see cref="StatModifier{T}"/>). Every affect counts on its own, with its source.
/// </summary>
internal sealed class ActiveAffects : IStatContributions
{
    public IEnumerable<StatModifier<T>> Of<T>(ICombatant combatant) where T : IModifiableStat
    {
        foreach (var affect in combatant.Affects)
        {
            foreach (var modifier in affect.Modifiers)
            {
                if (modifier is StatModifier<T> typed)
                {
                    yield return typed with { Source = new ActiveAffect(affect) };
                }
            }
        }
    }
}
