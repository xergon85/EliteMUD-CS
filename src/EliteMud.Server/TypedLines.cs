namespace EliteMud.Server;

/// <summary>
/// What a player typed that hasn't run yet (legacy d->input). The session adds to it, the input pulse takes from it.
/// </summary>
internal sealed class TypedLines
{
    /// <summary>Legacy has no limit on lines; this keeps a flooding client from filling the memory.</summary>
    public const int Max = 50;

    private readonly List<string> _lines = [];
    private readonly Lock _lock = new();

    /// <summary>Adds the line, or returns false when <see cref="Max"/> lines already wait.</summary>
    public bool TryAdd(string line)
    {
        lock (_lock)
        {
            if (_lines.Count >= Max)
            {
                return false;
            }

            _lines.Add(line);
            return true;
        }
    }

    /// <summary>Takes the line that was typed first, or null if there is none.</summary>
    public string? TakeFirst()
    {
        lock (_lock)
        {
            if (_lines.Count == 0)
            {
                return null;
            }

            var line = _lines[0];
            _lines.RemoveAt(0);
            return line;
        }
    }

    /// <summary>Takes every line that matches, in the order they were typed; the others keep waiting.</summary>
    public List<string> TakeAll(Func<string, bool> match)
    {
        lock (_lock)
        {
            var taken = new List<string>();
            _lines.RemoveAll(line =>
            {
                if (!match(line))
                {
                    return false;
                }

                taken.Add(line);
                return true;
            });
            return taken;
        }
    }
}
