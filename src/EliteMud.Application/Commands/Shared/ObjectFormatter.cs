using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>Lists things the way legacy does. Legacy: list_obj_to_char() in act.informative.c:222</summary>
public static class ObjectFormatter
{
    /// <summary>
    /// One row for each thing, in the order they lie, so "2.sword" is the second sword in the list. The same things next to
    /// each other share a row: "( 3) a torch", and "     a torch" for one.
    /// </summary>
    public static IReadOnlyList<string> FormatObjectList(IReadOnlyList<ObjectInstance> objects)
    {
        var rows = new List<string>();
        for (var i = 0; i < objects.Count; i++)
        {
            var count = 1;
            while (i + 1 < objects.Count && objects[i].IsTheSameAs(objects[i + 1]))
            {
                count++;
                i++;
            }

            var shown = objects[i].Definition.ShortDescription?.Trim();
            if (!string.IsNullOrEmpty(shown))
            {
                rows.Add(count > 1 ? $"({count,2}) {shown}" : $"     {shown}");
            }
        }

        return rows;
    }
}
