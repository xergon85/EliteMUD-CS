namespace EliteMud.Application.Stats;

/// <summary>A stat's effective value for one character: after gear, affects and its limits.</summary>
public readonly record struct Effective<T>(int Value) where T : IStat;

/// <summary>An amount gear or an affect adds to a stat; only a modifiable stat takes one.</summary>
public readonly record struct StatModifier<T>(int Amount) where T : IModifiableStat;

/// <summary>A stat as the catalog lists it: its key, its type, and whether gear and affects can change it.</summary>
public sealed record StatInfo(string Key, Type Stat, bool Modifiable);
