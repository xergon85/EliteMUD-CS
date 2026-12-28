namespace EliteMud.Application.World.Validation;

/// <summary>Finds what a builder most likely meant by a misspelled name.</summary>
internal static class ClosestName
{
    /// <summary>
    /// " (did you mean 'slash'?)" with the name closest to what was written, or "" if none is close enough. Upper and
    /// lower case don't matter.
    /// </summary>
    public static string Suggestion(string written, IEnumerable<string> names)
    {
        var closest = names
            .Select(name => (Name: name, Distance: Distance(name.ToLowerInvariant(), written.ToLowerInvariant())))
            .Where(candidate => candidate.Distance <= 2)
            .OrderBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.Name, StringComparer.Ordinal)
            .Select(candidate => candidate.Name)
            .FirstOrDefault();
        return closest is null ? "" : $" (did you mean '{closest}'?)";
    }

    /// <summary>The number of letters to add, remove or change to turn one word into the other.</summary>
    private static int Distance(string from, string to)
    {
        var previous = Enumerable.Range(0, to.Length + 1).ToArray();
        for (var i = 1; i <= from.Length; i++)
        {
            var current = new int[to.Length + 1];
            current[0] = i;
            for (var j = 1; j <= to.Length; j++)
            {
                var change = from[i - 1] == to[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + change);
            }

            previous = current;
        }

        return previous[to.Length];
    }
}
