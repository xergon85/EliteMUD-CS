using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EliteMud.Generators;

/// <summary>What the generator needs of one stat, as plain values so unchanged stats aren't worked out again.</summary>
internal sealed record StatModel(
    string Name,
    string FullName,
    string? Namespace,
    string Keyword,
    bool CanComplete,
    string? Key,
    Place? KeyPlace,
    Place Place,
    bool Modifiable,
    bool SavingThrow,
    bool Adapted,
    bool Calculated,
    bool CalculateValid,
    bool WritesResolve,
    EquatableArray<Input> Inputs)
{
    public IEnumerable<string> Ways()
    {
        if (Calculated) yield return "a Calculate method";
        if (Modifiable) yield return "IModifiableStat";
        if (Adapted) yield return "IAdaptedStat";
    }
}

internal enum InputKind
{
    Stat,
    Missing,
    Unsupported
}

/// <summary>One parameter of a stat's Calculate method.</summary>
internal sealed record Input(string Name, InputKind Kind, string Type, string TypeName, Place Place);

/// <summary>A source location kept as values.</summary>
internal sealed record Place(string Path, TextSpan Span, LinePositionSpan Lines)
{
    public static Place From(Location location)
    {
        var lines = location.GetLineSpan();
        return new Place(lines.Path, location.SourceSpan, lines.Span);
    }

    public Location ToLocation() => Location.Create(Path, Span, Lines);
}

/// <summary>An immutable array compared by its items.</summary>
internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
{
    private readonly ImmutableArray<T> _items;

    public EquatableArray(ImmutableArray<T> items) => _items = items;

    private ImmutableArray<T> Items => _items.IsDefault ? ImmutableArray<T>.Empty : _items;

    public bool Equals(EquatableArray<T> other) => Items.SequenceEqual(other.Items);

    public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

    public override int GetHashCode() => Items.Aggregate(17, (hash, item) => hash * 31 + (item?.GetHashCode() ?? 0));

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)Items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
