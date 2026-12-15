using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>A stat's effective value for one character: after gear, affects and its limits.</summary>
public readonly record struct Effective<T>(int Value) where T : IStat;

/// <summary>
/// An amount gear or an affect adds to a stat, and where it comes from; only a modifiable stat takes one.
/// </summary>
/// <remarks>
/// The one <see cref="IStatModifier"/>: <c>new StatModifier&lt;ToHit&gt;(3)</c> or <c>new StatModifier&lt;string&gt;(3)</c>
/// doesn't compile (CS0311), so no modifier names a stat that can't take one. Content gets one by key from the
/// catalog (<see cref="StatInfo.Modifier"/>).
/// </remarks>
public readonly record struct StatModifier<T>(int Amount, ModifierSource? Source = null) : IStatModifier
    where T : IModifiableStat;

/// <summary>
/// A stat as the catalog lists it: its key and its type. A read-only stat takes no modifier; a modifiable one is a
/// <see cref="ModifiableStatInfo{T}"/>.
/// </summary>
public record StatInfo(string Key, Type Stat)
{
    /// <summary>Whether gear and affects can change the stat.</summary>
    public virtual bool Modifiable => false;

    /// <summary>A modifier of this stat by that amount; null when the stat takes none.</summary>
    public virtual IStatModifier? Modifier(int amount) => null;
}

/// <summary>A modifiable stat as the catalog lists it, which makes its modifiers.</summary>
public sealed record ModifiableStatInfo<T>(string Key) : StatInfo(Key, typeof(T)) where T : IModifiableStat
{
    public override bool Modifiable => true;

    public override IStatModifier Modifier(int amount) => new StatModifier<T>(amount);
}

/// <summary>Where a modifier comes from, for a breakdown.</summary>
public abstract record ModifierSource;

/// <summary>An item worn in a slot: two identical rings are two sources.</summary>
public sealed record WornItem(EquipmentSlot Slot, ObjectInstance Item) : ModifierSource;

/// <summary>An active affect, such as a spell's.</summary>
public sealed record ActiveAffect(Affect Affect) : ModifierSource;

/// <summary>
/// A modifiable stat worked out step by step (<see cref="StatReader.Breakdown{T}"/>): its base, every modifier with
/// where it comes from, and the value within its limits, which is what <see cref="StatReader.Read{T}"/> gives.
/// </summary>
public sealed record StatBreakdown(int Base, IReadOnlyList<(ModifierSource? Source, int Amount)> Modifiers, int Value)
{
    /// <summary>What worn items add, before limits.</summary>
    public int Gear => Modifiers.Where(modifier => modifier.Source is WornItem).Sum(modifier => modifier.Amount);

    /// <summary>What active affects add, before limits.</summary>
    public int Affects => Modifiers.Where(modifier => modifier.Source is ActiveAffect).Sum(modifier => modifier.Amount);
}
