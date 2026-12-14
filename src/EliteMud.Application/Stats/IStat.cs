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
    /// <summary>Its name in content and the catalog, written as a constant so the build can read it.</summary>
    static abstract string Key { get; }

    /// <summary>Generated: the stat's effective value. Don't write it.</summary>
    static abstract int Resolve(StatReader stats, ICombatant combatant);
}

/// <summary>
/// A stat that gear and affects change: its base, plus what they add, once, kept within its limits
/// (<see cref="StatReader.Modified{T}"/>). Only a modifiable stat can take a <see cref="StatModifier{T}"/>.
/// </summary>
public interface IModifiableStat : IStat
{
    /// <summary>The location code its gear and affects carry today (legacy APPLY_*).</summary>
    static abstract AffectLocation Location { get; }

    static abstract int Base(PlayerState player);

    static abstract int Base(MobInstance mob);

    /// <summary>Base plus modifiers, kept within the stat's limits for that character.</summary>
    static abstract int Limit(int value, ICombatant combatant, RulesContent rules);
}

/// <summary>A stat whose value is still worked out by an existing <see cref="EffectiveStats"/> read.</summary>
public interface IAdaptedStat : IStat
{
    static abstract int Read(EffectiveStats stats, ICombatant combatant);
}
