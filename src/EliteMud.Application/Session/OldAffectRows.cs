using System.Text.Json;
using EliteMud.Application.Affects;
using EliteMud.Application.Stats;
using EliteMud.Game;

namespace EliteMud.Application.Session;

/// <summary>
/// Affects as saves wrote them before an affect was one source with one timer: a list of rows, each with its own type,
/// location code, amount and duration, bless being two. The old codes live here and nowhere else. A saved type is not
/// a spell number (type 16 was bless, spell 16 is cure light). The rows of one type are one affect again, whatever
/// their order, restored from today's definition with the longest time any of them had left.
/// </summary>
internal static class OldAffectRows
{
    /// <summary>What each old type was, and the location codes its rows could have, by the stat each stands for.</summary>
    private static readonly Dictionary<int, (AffectSource Source, Dictionary<int, Func<int, IStatModifier>> Locations)>
        Types = new()
        {
            [15] = (AffectSource.Spell(new SpellId(1)), new()
            {
                [15] = amount => new StatModifier<ArmorClass>(amount), // the old flat armor code
                [17] = amount => new StatModifier<ArmorClass>(amount)
            }),
            [16] = (AffectSource.Spell(new SpellId(3)), new()
            {
                [18] = amount => new StatModifier<Hitroll>(amount),
                [22] = amount => new StatModifier<SavingMagic>(amount)
            })
        };

    private sealed record Row(string Raw, IStatModifier Modifier, int Hours);

    /// <summary>
    /// The affects the rows make, and the rows kept as they were: those that can't be read, and those of an affect the
    /// game has no definition for now. Rows below 0 hours have worn off and are dropped.
    /// </summary>
    public static (List<Affect> Affects, List<KeptAffect> Kept) Read(
        IReadOnlyList<JsonElement> rows, string field, AffectDefinitions definitions, Action<string> warn)
    {
        var kept = new List<KeptAffect>();
        var byType = new Dictionary<int, List<Row>>();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (Problem(row, out var type, out var modifier, out var hours) is { } problem)
            {
                // A row whose type was read is its affect's, which a new one of it replaces
                warn($"{field}[{index}] {problem}; kept as it was, granting nothing");
                kept.Add(new KeptAffect(row.GetRawText(), Types.TryGetValue(type, out var known) ? known.Source : null));
            }
            else if (hours >= 0)
            {
                byType.TryAdd(type, []);
                byType[type].Add(new Row(row.GetRawText(), modifier!, hours));
            }
        }

        var affects = new List<Affect>();
        foreach (var (type, group) in byType)
        {
            var (source, locations) = Types[type];
            var name = $"{field}: old type {type} ({source})";
            if (definitions.Find(source) is not { } definition)
            {
                warn($"{name} is an affect the game doesn't have now; kept as it was, granting nothing");
                kept.AddRange(group.Select(row => new KeptAffect(row.Raw, source)));
                continue;
            }

            var stats = locations.Values.Select(make => make(0).GetType()).Distinct().Count();
            var bonuses = group.Select(row => row.Modifier.GetType()).Distinct().Count();
            if (bonuses != stats)
            {
                warn($"{name} has {bonuses} of the {stats} bonuses it had; restored whole");
            }
            else if (group.Count != stats)
            {
                warn($"{name} has {group.Count} rows for its {stats} bonuses; restored whole");
            }

            var hours = group.Max(row => row.Hours);
            if (group.Any(row => row.Hours != hours))
            {
                warn($"{name} has rows with different times left; restored with the longest, {hours} hours");
            }

            var (failure, restored) = SavedAffects.Restore(definition, hours, level: null, origin: null,
                [.. group.Select(row => row.Modifier)]);
            if (restored is not { } affect)
            {
                warn($"{name} {failure}; kept as it was, granting nothing");
                kept.AddRange(group.Select(row => new KeptAffect(row.Raw, source)));
                continue;
            }

            foreach (var saved in affect.SavedAmounts)
            {
                warn($"{name} has no level for a bonus that depends on it; keeps its saved {saved.Amount} " +
                     "until it ends or is given again");
            }

            affects.Add(affect);
        }

        return (affects, kept);
    }

    private static string? Problem(JsonElement row, out int type, out IStatModifier? modifier, out int hours)
    {
        (type, modifier, hours) = (0, null, 0);
        if (row.ValueKind != JsonValueKind.Object)
        {
            return $"is {row.GetRawText()}, not an affect";
        }

        if (WholeNumber(row, "Type", out type) is { } typeProblem)
        {
            type = 0; // read as no type
            return typeProblem;
        }

        if (!Types.TryGetValue(type, out var known))
        {
            return $"has \"Type\" {type}, which no affect had";
        }

        if (WholeNumber(row, "Location", out var location) is { } locationProblem)
        {
            return locationProblem;
        }

        if (!known.Locations.TryGetValue(location, out var make))
        {
            return $"has \"Location\" {location}, which type {type} didn't have";
        }

        if (WholeNumber(row, "Modifier", out var amount) is { } amountProblem)
        {
            return amountProblem;
        }

        modifier = make(amount);
        return WholeNumber(row, "DurationHours", out hours);
    }

    private static string? WholeNumber(JsonElement row, string name, out int value)
    {
        value = 0;
        if (!row.TryGetProperty(name, out var field))
        {
            return $"has no \"{name}\"";
        }

        return field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out value)
            ? null
            : $"has \"{name}\" {field.GetRawText()}, not a whole number";
    }
}
