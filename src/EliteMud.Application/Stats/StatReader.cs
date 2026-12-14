using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// Reads any stat by its type, for players and mobs alike. It knows stats only through <see cref="IStat"/> and
/// <see cref="IModifiableStat"/>: each stat says where its base comes from and what its limits are.
/// </summary>
public sealed class StatReader
{
    private readonly RulesContent _rules;
    private readonly EffectiveStats _existing;

    internal StatReader(RulesContent rules, EffectiveStats existing)
    {
        _rules = rules;
        _existing = existing;
    }

    public Effective<T> Read<T>(ICombatant combatant) where T : IStat => new(T.Resolve(this, combatant));

    /// <summary>A modifiable stat: its base, plus what current gear and active affects add, within its limits.</summary>
    public int Modified<T>(ICombatant combatant) where T : IModifiableStat
    {
        var value = Base<T>(combatant) + LocationContributions.Of<T>(combatant).Sum(modifier => modifier.Amount);
        return T.Limit(value, combatant, _rules);
    }

    /// <summary>An adapted stat: the existing read it names.</summary>
    public int Adapted<T>(ICombatant combatant) where T : IAdaptedStat => T.Read(_existing, combatant);

    private static int Base<T>(ICombatant combatant) where T : IModifiableStat => combatant switch
    {
        PlayerState player => T.Base(player),
        MobInstance mob => T.Base(mob),
        _ => 0
    };
}
