using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// A stat, for players and mobs alike, read with <see cref="StatReader.Read{T}"/>. Declare it as a partial type in
/// EliteMud.Application and it is found when the game builds (EliteMud.Generators), listed in the StatCatalog by its
/// <see cref="Key"/> and given its <see cref="Resolve"/>. It gets its value in exactly one way: a static
/// <c>int Calculate(Effective&lt;A&gt; a, ...)</c> from other stats' effective values,
/// <see cref="IModifiableStat"/>, or <see cref="IAdaptedStat"/>. A stat is read-only unless it is modifiable.
/// </summary>
public interface IStat
{
    /// <summary>
    /// Its name in content and the catalog, written as a constant so the build can read it. It can't be "none", which
    /// content writes for no saving throw.
    /// </summary>
    static abstract string Key { get; }

    /// <summary>Generated: the stat's effective value. Don't write it.</summary>
    static abstract int Resolve(StatReader stats, ICombatant combatant);
}

/// <summary>
/// A stat that gear and affects change: its base, plus their <see cref="StatModifier{T}"/>s, once, kept within its
/// limits (<see cref="StatReader.Modified{T}"/>). Only a modifiable stat can take a modifier.
/// </summary>
public interface IModifiableStat : IStat
{
    static abstract int Base(PlayerState player);

    static abstract int Base(MobInstance mob);

    /// <summary>Base plus modifiers, kept within the stat's limits for that character.</summary>
    static abstract int Limit(int value, ICombatant combatant, RulesContent rules);
}

/// <summary>
/// A saving throw: a percent chance, higher is better, rolled by <see cref="EliteMud.Application.World.EffectiveStats.Saves"/>.
/// What a spell saves against is a <see cref="SavingThrow{T}"/>, so naming any other stat there doesn't compile.
/// </summary>
public interface ISavingThrow : IModifiableStat;

/// <summary>
/// A stat whose value is still worked out the existing way, by one of the <see cref="LegacyReads"/>, which read no
/// stat by its type.
/// </summary>
public interface IAdaptedStat : IStat
{
    static abstract int Read(LegacyReads legacy, ICombatant combatant);
}

/// <summary>Where a character's modifiers come from: worn gear and active affects, as typed modifiers.</summary>
public interface IStatContributions
{
    IEnumerable<StatModifier<T>> Of<T>(ICombatant combatant) where T : IModifiableStat;
}
