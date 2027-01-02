using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Characters;

/// <summary>
/// How much a player or a mob can carry, by their level and their effective strength and dexterity. What they wear or wield
/// doesn't count. It only answers whether there is room, and the texts belong to whoever asks. Legacy: CAN_CARRY_N and
/// CAN_CARRY_W, utils.h:377
/// </summary>
public sealed class CarryLimits(EffectiveStats stats)
{
    /// <summary>Whether they carry as many things as they can. A bag is one thing, however much is in it.</summary>
    public bool HandsAreFull(ICombatant who) =>
        who.Inventory.Count >= 5 + stats.Read<Dexterity>(who).Value / 2 + who.Level / 2;

    /// <summary>Whether the thing would be too much, with what they carry already. Coins never are.</summary>
    public bool IsTooHeavy(ICombatant who, ObjectInstance thing) =>
        Coins.In(thing) is null
        && WeightCarried(who) + thing.Weight
            > StrengthApply.Carry(stats.Read<Strength>(who).Value, stats.StrengthAdd(who));

    /// <summary>What they carry weighs, in pounds, with what is in it.</summary>
    public int WeightCarried(ICombatant who) => who.Inventory.Sum(thing => thing.Weight);
}
