using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>
/// What someone typed for a thing: "sword", "2.sword", "all.sword" or "all". A thing is found by a whole keyword, in any
/// case, and never by the text players see. Legacy: get_number(), get_obj_in_list() and generic_find() in handler.c
/// </summary>
public sealed record ThingName
{
    private ThingName(string keyword, int number, bool several)
    {
        Keyword = keyword;
        Number = number;
        Several = several;
    }

    /// <summary>The word without its number or "all."; empty for "all".</summary>
    public string Keyword { get; }

    /// <summary>Which of those with the keyword: 1 for "sword", 2 for "2.sword". It says nothing when it is several.</summary>
    public int Number { get; }

    /// <summary>"all" and "all.sword".</summary>
    public bool Several { get; }

    /// <summary>"all", whatever it is called.</summary>
    public bool Everything => Keyword.Length == 0;

    /// <summary>Null for what can't name anything: "x.sword", "0.sword", ".sword", "all." and a number too large to hold.</summary>
    public static ThingName? Parse(string typed)
    {
        var name = typed.Trim();
        if (name.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return new ThingName(string.Empty, 1, several: true);
        }

        var (number, keyword) = TargetParser.ParseTarget(name);
        return number == 0 || keyword.Length == 0 || name[0] == '.'
            ? null
            : new ThingName(keyword, Math.Max(number, 1), several: number < 0);
    }

    /// <summary>Whether it is "all." with nothing after it, which <see cref="Parse"/> gives no name for.</summary>
    public static bool IsAllOfNothing(string typed) => typed.Trim().Equals("all.", StringComparison.OrdinalIgnoreCase);

    /// <summary>The first keyword of a thing, such as "bag". Legacy: fname()</summary>
    public static string FirstKeywordOf(ObjectInstance thing) =>
        thing.Definition.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(string.Empty);

    /// <summary>
    /// What it means in the first of the places that has a match, each counted from 1; empty if none has. It is a copy, so
    /// the things can be moved while it is gone through.
    /// </summary>
    public IReadOnlyList<ObjectInstance> In(params IReadOnlyList<ObjectInstance>[] places)
    {
        foreach (var place in places)
        {
            var found = FoundIn(place);
            if (found.Count > 0)
            {
                return found;
            }
        }

        return [];
    }

    /// <summary>The one thing it means there. Null for "all" and "all.sword", which don't name one.</summary>
    public ObjectInstance? OneIn(params IReadOnlyList<ObjectInstance>[] places) =>
        Several ? null : In(places).FirstOrDefault();

    private List<ObjectInstance> FoundIn(IReadOnlyList<ObjectInstance> place)
    {
        if (Everything)
        {
            return place.ToList();
        }

        var named = place.Where(IsNamed);
        return (Several ? named : named.Skip(Number - 1).Take(1)).ToList();
    }

    // One keyword, so "long sword" isn't a thing whose keywords happen to follow each other
    private bool IsNamed(ObjectInstance thing) =>
        !Keyword.Any(char.IsWhiteSpace) && NameRule.IsName(Keyword, thing.Definition.Name);
}
