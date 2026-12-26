using EliteMud.Application.Stats;
using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>
/// Binds the bonuses an item's content names to the stats they change, once, when the item is loaded: a key the stat
/// catalog lists as modifiable becomes that stat's modifier (<see cref="StatInfo.Modifier"/>); anything else is skipped with a finding that
/// says where it is (file, item, field) and what was written. Startup and --validate load items the same way, so they
/// see the same findings, and the game the same modifiers.
/// </summary>
public sealed class ItemModifierBinder(IReadOnlyList<StatInfo> catalog)
{
    public const string UnknownStat = "Unknown item modifier";
    public const string ReadOnlyStat = "Read-only item modifier";
    public const string InactiveModifier = "Inactive item modifier";
    public const string MixedFormats = "Mixed item modifier formats";
    public const string IncompleteModifier = "Incomplete item modifier";
    public const string MalformedModifier = "Malformed item modifier";

    /// <summary>Whether the catalog has a stat with that key, modifiable or not.</summary>
    public bool Lists(string key) => catalog.Any(stat => stat.Key == key);

    /// <summary>The modifier for the stat with that key; null, with an error, when no modifiable stat has it.</summary>
    /// <param name="location">The item and field, e.g. "zones/zone_018_The Chessboard.json, object 1820 (a thinking cap), modifiers[0]"</param>
    /// <param name="written">What the content says, for the message: the key, or an old spelling of it</param>
    public IStatModifier? Bind(string location, string written, string key, int amount, ICollection<ContentFinding> findings)
    {
        var stat = catalog.FirstOrDefault(stat => stat.Key == key);
        if (stat?.Modifier(amount) is { } modifier)
        {
            return modifier;
        }

        findings.Add(stat is null
            ? new ContentFinding(ContentSeverity.Error, UnknownStat, location,
                $"'{written}' is not a stat{Suggestion(key)}; skipped")
            : new ContentFinding(ContentSeverity.Error, ReadOnlyStat, location,
                $"'{written}' is a stat items can't change; skipped"));
        return null;
    }

    /// <summary>A bonus to something the game knows but doesn't have yet, such as legacy age: a warning.</summary>
    public static void Inactive(string location, string written, int amount, ICollection<ContentFinding> findings) =>
        findings.Add(new ContentFinding(ContentSeverity.Warning, InactiveModifier, location,
            $"'{written}' {amount:+0;-0} does nothing in this game yet; skipped"));

    /// <summary>An item with bonuses in both the new list and the old one: only the new list counts.</summary>
    public static void Mixed(string location, string newField, string oldField, ICollection<ContentFinding> findings) =>
        findings.Add(new ContentFinding(ContentSeverity.Error, MixedFormats, location,
            $"has both '{newField}' and '{oldField}'; only '{newField}' counts, '{oldField}' is skipped"));

    /// <summary>A bonus with no stat or no amount, which can't be guessed: an error.</summary>
    public static void Incomplete(string location, string missing, ICollection<ContentFinding> findings) =>
        findings.Add(new ContentFinding(ContentSeverity.Error, IncompleteModifier, location,
            $"has no {missing}; skipped"));

    /// <summary>A bonus, or its stat or amount, of the wrong JSON type, such as "3" for 3: an error.</summary>
    public static void Malformed(string location, string problem, ICollection<ContentFinding> findings) =>
        findings.Add(new ContentFinding(ContentSeverity.Error, MalformedModifier, location, $"{problem}; skipped"));

    /// <summary>The modifiable key closest to a misspelled one, if one is close enough.</summary>
    private string Suggestion(string key) =>
        ClosestName.Suggestion(key, catalog.Where(stat => stat.Modifiable).Select(stat => stat.Key));
}
