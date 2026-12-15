using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The modifiers of the items a character wears, each bound to its stat when the item was loaded
/// (<see cref="ItemModifier"/>). Every worn item counts on its own, with its slot.
/// </summary>
internal sealed class WornItems : IStatContributions
{
    public IEnumerable<StatModifier<T>> Of<T>(ICombatant combatant) where T : IModifiableStat
    {
        foreach (var (slot, item) in combatant.Equipment)
        {
            foreach (var modifier in item.Definition.Modifiers)
            {
                if (modifier.Stat == typeof(T))
                {
                    yield return new StatModifier<T>(modifier.Amount, new WornItem(slot, item));
                }
            }
        }
    }
}
