using EliteMud.Application.World.Validation;

namespace EliteMud.Application.Spells;

/// <summary>
/// Something found in the spell content: where, which spell when that is known, and what. Startup logs these and
/// <c>--validate</c> prints and counts them, so both tell the same.
/// </summary>
/// <param name="File">The file, relative to the content folder, e.g. "spells/spells.json"; null if none</param>
/// <param name="Path">Where in it, e.g. "spells[1].effects[0].renewel"; "" for the file itself</param>
/// <param name="Id">The spell's id, when it could be read</param>
/// <param name="Name">The spell's name, when it could be read</param>
public sealed record SpellFinding(
    ContentSeverity Severity, string Category, string? File, string Path, int? Id, string? Name, string Message)
{
    /// <summary>The file can't be read as a spell file, or its envelope is wrong.</summary>
    public const string MalformedFile = "Malformed spell file";

    /// <summary>An entry of the wrong shape or type, or with a field it doesn't take or takes once: it is left out.</summary>
    public const string MalformedSpell = "Malformed spell";

    /// <summary>Two or more entries with one id: all are left out.</summary>
    public const string DuplicateId = "Duplicate spell id";

    /// <summary>A spell that was read but can't be cast, such as one whose effect doesn't bind.</summary>
    public const string CantBeCast = "Spell can't be cast";

    /// <summary>Something left out that may be meant: a spell numbered below 1, or one written in code with no definition.</summary>
    public const string LeftOut = "Spell left out";

    /// <summary>A field the game reads its own way, as it always has, such as a missing minimumPosition.</summary>
    public const string DefaultUsed = "Spell default used";

    /// <summary>"spells/spells.json, spells[1].effects[0].renewel (spell 3 'bless')"</summary>
    public string Location => string.Join(", ", new[] { File, Path }.Where(part => !string.IsNullOrEmpty(part)))
                              + (Id is { } id ? $" (spell {id}{(Name is null ? "" : $" '{Name}'")})"
                                  : Name is null ? "" : $" ('{Name}')");

    /// <summary>One line: where and what, a tab or line break in it escaped.</summary>
    public string Detail => OneLine($"{Location}: {Message}");

    /// <summary>As the report prints it: one line of tab-separated columns, so a tab or line break in it is escaped.</summary>
    public ContentFinding ToContentFinding() => new(Severity, Category, OneLine(Location), OneLine(Message));

    private static string OneLine(string text) =>
        text.Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");
}
