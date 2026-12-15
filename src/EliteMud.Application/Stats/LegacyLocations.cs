using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The compatibility adapter for location codes (<see cref="AffectLocation"/>), which active affects, saved characters
/// and old callers still use. Its list says which stat each code stands for; it turns active affects carrying a code
/// into that stat's modifiers, and a read by code into that stat's typed read. Worn items don't come through here: their
/// modifiers are bound to stats when they are loaded (<see cref="WornItems"/>). A stat without a code isn't on it.
/// </summary>
internal sealed class LegacyLocations : IStatContributions
{
    private static readonly Entry[] Stats =
    [
        Entry.Of<Strength>(AffectLocation.Strength),
        Entry.Of<Dexterity>(AffectLocation.Dexterity),
        Entry.Of<Intelligence>(AffectLocation.Intelligence),
        Entry.Of<Wisdom>(AffectLocation.Wisdom),
        Entry.Of<Constitution>(AffectLocation.Constitution),
        Entry.Of<Charisma>(AffectLocation.Charisma),
        Entry.Of<MaxMana>(AffectLocation.MaxMana),
        Entry.Of<MaxHit>(AffectLocation.MaxHit),
        Entry.Of<MaxMovement>(AffectLocation.MaxMovement),
        Entry.Of<ArmorClass>(AffectLocation.ArmorClass),
        Entry.Of<ArmorClass>(AffectLocation.Armor),
        Entry.Of<Hitroll>(AffectLocation.Hitroll),
        Entry.Of<Damroll>(AffectLocation.Damroll),
        Entry.Of<SavingPhysical>(AffectLocation.SavingPhysical),
        Entry.Of<SavingMental>(AffectLocation.SavingMental),
        Entry.Of<SavingMagic>(AffectLocation.SavingMagic),
        Entry.Of<SavingPoison>(AffectLocation.SavingPoison),
        Entry.Of<MagicResistance>(AffectLocation.MagicResistance)
    ];

    public IEnumerable<StatModifier<T>> Of<T>(ICombatant combatant) where T : IModifiableStat
    {
        foreach (var affect in combatant.Affects)
        {
            if (Find(affect.Location)?.Stat == typeof(T))
            {
                yield return new StatModifier<T>(affect.Modifier, new ActiveAffect(affect));
            }
        }
    }

    /// <summary>The typed read of the stat a code stands for; false when the code is on no stat.</summary>
    public static bool TryRead(StatReader stats, ICombatant combatant, AffectLocation code, out int value)
    {
        var entry = Find(code);
        value = entry?.Read(stats, combatant) ?? 0;
        return entry is not null;
    }

    /// <summary>The breakdown of the stat a code stands for; null when the code is on no stat.</summary>
    public static StatBreakdown? Breakdown(StatReader stats, ICombatant combatant, AffectLocation code) =>
        Find(code)?.Breakdown(stats, combatant);

    private static Entry? Find(AffectLocation code)
    {
        foreach (var entry in Stats)
        {
            if (entry.Code == code)
            {
                return entry;
            }
        }

        return null;
    }

    private sealed record Entry(
        AffectLocation Code,
        Type Stat,
        Func<StatReader, ICombatant, int> Read,
        Func<StatReader, ICombatant, StatBreakdown> Breakdown)
    {
        public static Entry Of<T>(AffectLocation code) where T : IModifiableStat =>
            new(code, typeof(T), (stats, combatant) => stats.Read<T>(combatant).Value,
                (stats, combatant) => stats.Breakdown<T>(combatant));
    }
}
