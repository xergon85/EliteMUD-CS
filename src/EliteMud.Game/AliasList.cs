namespace EliteMud.Game;

/// <summary>A short name for something a player often types.</summary>
public sealed record Alias(string Name, string Text);

/// <summary>
/// One character's own aliases and their rules, in the order they were made. Legacy: do_alias() in modify.c:792 and
/// alias_interpreter() in interpreter.c:795
/// </summary>
public sealed class AliasList
{
    private const int MaxCount = 32;
    private const int MaxNameLength = 8;
    private const int MaxTextLength = 60;
    private const int MaxLineLength = 255;

    private readonly List<Alias> _aliases = new();

    public IReadOnlyList<Alias> All => _aliases;

    /// <summary>Adds an alias, or changes the one by that name. Returns why not, or null if it worked.</summary>
    public string? Set(string name, string text)
    {
        if (name.Length > MaxNameLength || text.Length > MaxTextLength)
        {
            return "Alias too long.";
        }

        // It would hide the command that removes it
        if (name.Equals("alias", StringComparison.OrdinalIgnoreCase))
        {
            return "You can't use that name.";
        }

        // & stands for ; in an alias, so the line it is typed on isn't cut there (legacy process_alias_replace)
        text = text.Replace('&', ';');
        if (CallsItself(name, text))
        {
            return "Recursive aliases are not allowed!";
        }

        var index = IndexOf(name);
        if (index >= 0)
        {
            _aliases[index] = new Alias(name, text);
            return null;
        }

        if (_aliases.Count == MaxCount)
        {
            return $"Only {MaxCount} aliases possible.";
        }

        _aliases.Add(new Alias(name, text));
        return null;
    }

    /// <summary>The alias by that name, or null if there is none.</summary>
    public Alias? Find(string name)
    {
        var index = IndexOf(name);
        return index < 0 ? null : _aliases[index];
    }

    /// <summary>False if there is none by that name.</summary>
    public bool Remove(string name)
    {
        var index = IndexOf(name);
        if (index < 0)
        {
            return false;
        }

        _aliases.RemoveAt(index);
        return true;
    }

    public void Clear() => _aliases.Clear();

    /// <summary>
    /// The line with its first word translated, once, if that is an alias: the rest goes at each %, or at the end
    /// without one. Null if that makes the line too long.
    /// </summary>
    public string? Expand(string line)
    {
        var words = line.Trim().Split(' ', 2);
        var index = IndexOf(words[0]);
        if (index < 0)
        {
            return line;
        }

        var text = _aliases[index].Text;
        var rest = words.Length > 1 ? words[1].TrimStart() : string.Empty;
        if (rest.Length > MaxLineLength)
        {
            return null;
        }

        var expanded = text.Contains('%') ? text.Replace("%", rest) : $"{text} {rest}".TrimEnd();
        return expanded.Length > MaxLineLength ? null : expanded;
    }

    /// <summary>
    /// Whether a command after its first starts with its own name, also once % is gone, as when nothing follows the alias:
    /// it would run again and again; legacy lets it run until the player types something. The first is translated only
    /// once, so "alias say say %" is fine.
    /// </summary>
    private static bool CallsItself(string name, string text) =>
        text.Split(';').Skip(1).Any(command =>
            command.Replace("%", "").Trim().Split(' ', 2)[0].Equals(name, StringComparison.OrdinalIgnoreCase));

    private int IndexOf(string name) =>
        _aliases.FindIndex(alias => alias.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
