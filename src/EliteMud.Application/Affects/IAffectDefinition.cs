using EliteMud.Application.Stats;
using EliteMud.Game;

namespace EliteMud.Application.Affects;

/// <summary>
/// What an affect from one source is: its bonuses and its messages. A fresh affect and a saved one restored are both
/// made from it (<see cref="Give"/> and <see cref="Restore"/>), with the same rule for each amount, so a saved affect
/// holds only its source, time left, level and origin, never its bonuses or messages.
/// </summary>
public interface IAffectDefinition
{
    AffectSource Source { get; }

    /// <summary>Its name, as affects and stat show it, such as "Bless".</summary>
    string Name { get; }

    /// <summary>The legacy affected_by flag it sets (AFF_*), if any; null if it only changes stats.</summary>
    string? Flag => null;

    /// <summary>What the one it lands on is told, if it has a text of its own.</summary>
    string? ToCharMessage { get; }

    /// <summary>What the room sees, if it has a text of its own.</summary>
    string? ToRoomMessage { get; }

    /// <summary>What the one it was on is told when it wears off.</summary>
    string? WearOffMessage { get; }

    /// <summary>How long a fresh one lasts, given at that level.</summary>
    int Duration(int level);

    /// <summary>What it adds to stats, each by its own rule.</summary>
    IReadOnlyList<AffectBonus> Bonuses { get; }

    /// <summary>A fresh affect, given at that level by that origin.</summary>
    Affect Give(int level, AffectOrigin origin) => new()
    {
        Source = Source,
        Name = Name,
        Modifiers = Bonuses.Select(bonus => bonus.At(level)
            ?? throw new InvalidOperationException($"{Name} has no amount at level {level}")).ToList(),
        DurationHours = Duration(level),
        InvocationLevel = level,
        Origin = origin,
        Flag = Flag,
        WearOffMessage = WearOffMessage
    };

    /// <summary>
    /// A saved affect as it is now, with nothing told and nothing spent: its bonuses by today's rules at the level it
    /// was given at. A bonus whose rule needs a level the save doesn't have keeps the amount the save held for it
    /// (<paramref name="savedAmounts"/>); null if the save holds neither.
    /// </summary>
    Affect? Restore(int hours, int? level, AffectOrigin? origin, IReadOnlyList<IStatModifier> savedAmounts)
    {
        var modifiers = new List<IStatModifier>();
        var kept = new List<IStatModifier>();
        foreach (var bonus in Bonuses)
        {
            if (bonus.At(level) is { } modifier)
            {
                modifiers.Add(modifier);
            }
            else if (savedAmounts.FirstOrDefault(bonus.Stat.Makes) is { } saved)
            {
                modifiers.Add(saved);
                kept.Add(saved);
            }
            else
            {
                return null;
            }
        }

        return new Affect
        {
            Source = Source,
            Name = Name,
            Modifiers = modifiers,
            DurationHours = hours,
            InvocationLevel = level,
            Origin = origin,
            SavedAmounts = kept,
            Flag = Flag,
            WearOffMessage = WearOffMessage
        };
    }
}

/// <summary>
/// One bonus of an affect: its stat, and its amount for the level the affect was given at. Made only by
/// <see cref="Of{T}"/>, so its stat is one that takes modifiers: a read-only stat or another type doesn't compile, and
/// there is no constructor, settable property or <c>with</c> to give it another.
/// </summary>
public sealed class AffectBonus
{
    private readonly Func<int?, int?> _amount;

    private AffectBonus(StatInfo stat, Func<int?, int?> amount) => (Stat, _amount) = (stat, amount);

    /// <summary>The stat it changes, as the catalog lists it.</summary>
    public StatInfo Stat { get; }

    /// <param name="amount">The amount at a level; with no level (null), null if it depends on one</param>
    public static AffectBonus Of<T>(Func<int?, int?> amount) where T : IModifiableStat =>
        new(new ModifiableStatInfo<T>(T.Key), amount);

    /// <summary>The modifier at that level; null if it depends on a level and there is none.</summary>
    public IStatModifier? At(int? level) => _amount(level) is { } amount ? Stat.Modifier(amount) : null;
}
