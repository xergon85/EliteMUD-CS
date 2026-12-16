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
    private readonly LegacyReads _legacy;
    private readonly IReadOnlyList<IStatContributions> _contributions;

    internal StatReader(RulesContent rules, LegacyReads legacy, IReadOnlyList<IStatContributions> contributions)
    {
        _rules = rules;
        _legacy = legacy;
        _contributions = contributions;
    }

    public Effective<T> Read<T>(ICombatant combatant) where T : IStat => new(T.Resolve(this, combatant));

    /// <summary>A modifiable stat: its base, plus what current gear and active affects add, within its limits.</summary>
    public int Modified<T>(ICombatant combatant) where T : IModifiableStat
    {
        long modifiers = 0;
        foreach (var source in _contributions)
        {
            foreach (var modifier in source.Of<T>(combatant))
            {
                modifiers += modifier.Amount;
            }
        }

        return Limited<T>(combatant, Base<T>(combatant) + modifiers);
    }

    /// <summary>The same value as <see cref="Read{T}"/>, with the base and every modifier that makes it.</summary>
    public StatBreakdown Breakdown<T>(ICombatant combatant) where T : IModifiableStat
    {
        var modifiers = _contributions
            .SelectMany(source => source.Of<T>(combatant))
            .Select(modifier => (modifier.Source, modifier.Amount))
            .ToList();
        var value = Base<T>(combatant);
        return new StatBreakdown(value, modifiers,
            Limited<T>(combatant, value + modifiers.Sum(modifier => (long)modifier.Amount)));
    }

    /// <summary>An adapted stat: the existing read it names.</summary>
    public int Adapted<T>(ICombatant combatant) where T : IAdaptedStat => T.Read(_legacy, combatant);

    private int Limited<T>(ICombatant combatant, long value) where T : IModifiableStat =>
        T.Limit((int)value, combatant, _rules);

    private static int Base<T>(ICombatant combatant) where T : IModifiableStat => combatant switch
    {
        PlayerState player => T.Base(player),
        MobInstance mob => T.Base(mob),
        _ => 0
    };
}
