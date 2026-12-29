using System.Text.Json;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>
/// Reads the "training" of a class file: the skills and the spells its members can learn, each by its slug. A slug is
/// known when a file has it, also a planned or disabled one, and one left out for a mistake of its own: that mistake is
/// told there, and the class isn't wrong. Without any skill file no skill's slug is judged, and the same for spells.
/// </summary>
internal sealed class ClassTraining(
    IEnumerable<ContentLoader.AbilityFileIdentity> skills, IEnumerable<ContentLoader.AbilityFileIdentity> spells)
{
    private const string Field = "training";

    private readonly Kind _skills = new("skill", "skills", Slugs(skills), id => new SkillId(id));
    private readonly Kind _spells = new("spell", "spells", Slugs(spells), id => new SpellId(id));

    /// <summary>
    /// The rows without a mistake whose skill or spell has a number, the skills first. A class without training, or
    /// without one of the lists, learns nothing of it.
    /// </summary>
    /// <param name="training">The field's value; undefined when the class file has none</param>
    /// <param name="error">Told of each mistake: where it is, such as "training.skills[1].minLevel", and what</param>
    public IReadOnlyList<Taught> Read(JsonElement training, Action<string, string> error)
    {
        if (training.ValueKind == JsonValueKind.Undefined)
        {
            return [];
        }

        if (training.ValueKind != JsonValueKind.Object)
        {
            error(Field, $"is {ContentProblem.Written(training)}; it takes an object with skills and spells");
            return [];
        }

        var lists = new ContentLoader.JsonFields(training, Field, Field, error);
        IReadOnlyList<Taught> taught = [.. ReadList(lists, _skills, _spells), .. ReadList(lists, _spells, _skills)];
        lists.Unknown();
        return taught;
    }

    private static List<Taught> ReadList(ContentLoader.JsonFields training, Kind kind, Kind other)
    {
        var taught = new List<Taught>();
        var at = training.At(kind.List);
        if (training.Typed(kind.List, JsonValueKind.Array, $"a list of {kind.List}", orNull: false) is not { } list)
        {
            return taught;
        }

        var firstAt = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (entry, index) in list.EnumerateArray().Select((entry, index) => (entry, index)))
        {
            var rowAt = $"{at}[{index}]";
            if (entry.ValueKind != JsonValueKind.Object)
            {
                training.Error(rowAt, $"is {ContentProblem.Written(entry)}; " +
                                      $"it takes an object with {kind.Name}, minLevel, maxProficiency and practiceFactor");
                continue;
            }

            var row = training.Inner(entry, rowAt, $"a row of {Field}.{kind.List}");
            var slug = ReadSlug(row, kind, other);
            if (slug is not null && !firstAt.TryAdd(slug, rowAt))
            {
                row.Error(row.At(kind.Name), $"is '{slug}' a second time; {firstAt[slug]} has it");
                slug = null;
            }

            var minLevel = ReadNumber(row, "minLevel", "a whole number, 1 or more", int.MaxValue);
            var maxProficiency = ReadNumber(row, "maxProficiency", "a whole number from 1 to 100", 100);
            var practiceFactor = ReadNumber(row, "practiceFactor", "a whole number, 1 or more", int.MaxValue);
            row.Unknown();

            if (slug is not null && kind.Slugs.GetValueOrDefault(slug) is { } id &&
                minLevel is { } level && maxProficiency is { } most && practiceFactor is { } factor)
            {
                taught.Add(new Taught(kind.Id(id), level, most, factor));
            }
        }

        return taught;
    }

    /// <summary>The slug the row names, or null when that is a mistake, which is told.</summary>
    private static string? ReadSlug(ContentLoader.JsonFields row, Kind kind, Kind other)
    {
        var takes = $"the slug of a {kind.Name}";
        if (row.Text(kind.Name) is not { } slug)
        {
            // Text tells of a value of another type, but not of none
            if (row.Kind(kind.Name) is JsonValueKind.Undefined or JsonValueKind.Null)
            {
                row.Error(row.At(kind.Name),
                    $"is {(row.Has(kind.Name) ? "null" : "missing")}; it takes {takes}");
            }

            return null;
        }

        if (kind.Slugs.Count == 0 || kind.Slugs.ContainsKey(slug))
        {
            return slug;
        }

        row.Error(row.At(kind.Name), other.Slugs.ContainsKey(slug)
            ? $"is '{slug}', which is a {other.Name}; it goes in {Field}.{other.List}"
            : $"is '{slug}', but no {kind.Name} has that slug");
        return null;
    }

    private static int? ReadNumber(ContentLoader.JsonFields row, string name, string takes, int most)
    {
        if (!row.Has(name))
        {
            row.Error(row.At(name), $"is missing; it takes {takes}");
            row.Value(name);
            return null;
        }

        var number = row.Number(name);
        if (number is null || number >= 1 && number <= most)
        {
            return number;
        }

        row.Error(row.At(name), $"is {number}; it takes {takes}");
        return null;
    }

    /// <summary>
    /// Every slug a file has, with its number; null for one whose files don't give one number. Files of another version,
    /// which don't claim their slug, only count when no other file has it.
    /// </summary>
    private static Dictionary<string, int?> Slugs(IEnumerable<ContentLoader.AbilityFileIdentity> claims) => claims
        .Where(claim => !string.IsNullOrWhiteSpace(claim.WrittenSlug))
        .GroupBy(claim => claim.WrittenSlug!, StringComparer.Ordinal)
        .ToDictionary(
            group => group.Key,
            group => OnlyId(group.Any(claim => claim.Slug is not null) ? group.Where(claim => claim.Slug is not null) : group),
            StringComparer.Ordinal);

    private static int? OnlyId(IEnumerable<ContentLoader.AbilityFileIdentity> claims) =>
        claims.Select(claim => claim.Id).Distinct().ToList() is [>= 1 and var id] ? id : null;

    /// <summary>One of the two lists, and what its rows can name.</summary>
    /// <param name="Name">The row's field for the slug: "skill" or "spell"</param>
    /// <param name="List">The list's field: "skills" or "spells"</param>
    private sealed record Kind(
        string Name, string List, IReadOnlyDictionary<string, int?> Slugs, Func<int, AbilityId> Id);
}
