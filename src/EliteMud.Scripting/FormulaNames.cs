using System.Text.RegularExpressions;

namespace EliteMud.Scripting;

/// <summary>
/// Finds the variable names a formula reads, without running it, so a name in a branch that a sample run
/// doesn't take is still checked (e.g. "return level == 1 and 1 or typo").
/// </summary>
public static partial class FormulaNames
{
    private static readonly HashSet<string> LuaKeywords = new(StringComparer.Ordinal)
    {
        "and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in",
        "local", "nil", "not", "or", "repeat", "return", "then", "true", "until", "while"
    };

    /// <summary>Names the formula reads that aren't in <paramref name="allowed"/> and that it doesn't define itself.</summary>
    public static IReadOnlyList<string> FindUnknown(string formula, IReadOnlySet<string> allowed)
    {
        var code = Strip(formula, keepIndexes: false);
        var defined = DefinedNames(code);

        return Identifier().Matches(code)
            .Select(match => match.Value)
            .Where(name => !LuaKeywords.Contains(name) && !allowed.Contains(name) && !defined.Contains(name))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Whether the formula names random or randomseed outside its comments and strings: as random, math.random, or as
    /// an index (math["random"]). Text that isn't an index, such as #"random", doesn't count; a name built or kept in a
    /// variable is refused when the formula runs.
    /// </summary>
    public static bool ReadsRandom(string formula) => Random().IsMatch(Strip(formula, keepIndexes: true));

    /// <summary>Names a formula introduces: locals, function parameters, loop variables and assignment targets.</summary>
    private static HashSet<string> DefinedNames(string code)
    {
        var defined = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in Definitions().Matches(code))
        {
            foreach (var name in match.Groups["names"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                defined.Add(name);
            }
        }

        return defined;
    }

    /// <summary>
    /// The formula without its comments, read left to right as Lua does, so "--" in a string starts no comment and a
    /// quote in a comment starts no string. Strings become "", but with <paramref name="keepIndexes"/> one right after
    /// "[" keeps its text, since it names what it indexes.
    /// </summary>
    private static string Strip(string formula, bool keepIndexes)
    {
        var code = new System.Text.StringBuilder(formula.Length);
        var at = 0;
        while (at < formula.Length)
        {
            if (formula.AsSpan(at).StartsWith("--"))
            {
                var comment = LongBracket(formula, at + 2);
                var line = formula.IndexOf('\n', at);
                at = comment > 0 ? comment : line >= 0 ? line : formula.Length;
                code.Append(' ');
                continue;
            }

            var end = formula[at] is '"' or '\'' ? QuotedEnd(formula, at) : LongBracket(formula, at);
            if (end > 0)
            {
                var index = keepIndexes && code.ToString().TrimEnd().EndsWith('[');
                code.Append(' ').Append(index ? formula[at..end] : "\"\"").Append(' ');
                at = end;
                continue;
            }

            code.Append(formula[at++]);
        }

        return code.ToString();
    }

    /// <summary>Where a quoted string that starts at <paramref name="start"/> ends: after its closing quote.</summary>
    private static int QuotedEnd(string formula, int start)
    {
        var at = start + 1;
        while (at < formula.Length && formula[at] != formula[start] && formula[at] != '\n')
        {
            at += formula[at] == '\\' ? 2 : 1;
        }

        return Math.Min(at + 1, formula.Length);
    }

    /// <summary>
    /// Where a long bracket ([[...]], [==[...]==]) that starts at <paramref name="start"/> ends; 0 if none starts there.
    /// </summary>
    private static int LongBracket(string formula, int start)
    {
        if (start >= formula.Length || formula[start] != '[')
        {
            return 0;
        }

        var level = 0;
        while (start + 1 + level < formula.Length && formula[start + 1 + level] == '=')
        {
            level++;
        }

        if (start + 1 + level >= formula.Length || formula[start + 1 + level] != '[')
        {
            return 0;
        }

        var close = "]" + new string('=', level) + "]";
        var end = formula.IndexOf(close, start + 2 + level, StringComparison.Ordinal);
        return end < 0 ? formula.Length : end + close.Length;
    }

    // A name that isn't a field access (math.floor, obj:method); \b keeps "1e5" from matching "e5"
    [GeneratedRegex(@"(?<![.:]\s*)\b[A-Za-z_]\w*\b")]
    private static partial Regex Identifier();

    // local a, b | function name(a, b) | function(a, b) | for i = | for k, v in | name = (not ==)
    [GeneratedRegex(@"\blocal\s+(?:function\s+)?(?<names>[A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)"
                    + @"|\bfunction\b[^(]*\((?<names>[^)]*)\)"
                    + @"|\bfor\s+(?<names>[A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)\s*(?:=|\bin\b)"
                    + @"|(?<![.:]\s*)(?<names>\b[A-Za-z_]\w*)\s*=(?!=)")]
    private static partial Regex Definitions();

    [GeneratedRegex(@"\brandom(?:seed)?\b")]
    private static partial Regex Random();
}
