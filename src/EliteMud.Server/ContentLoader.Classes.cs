using System.Text.Json;
using System.Text.RegularExpressions;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.IO;
using static EliteMud.IO.JsonFields;

namespace EliteMud.Server;

internal static partial class ContentLoader
{
    private const string ClassesTree = "rules/classes";
    private const string ClassFamiliesTree = "rules/class-families";
    internal const string OldClassesMigration = "classes/: move class documents to rules/classes/ and add version 1 " +
        "and the required fields in docs/content-schema.md (Classes, Races and Progression)";

    private static readonly string[] ClassStatIds = ["str", "int", "wis", "dex", "con", "cha"];

    // structs.h:230–253. Unused and dual/multiclass slots carry no single-class identity.
    private static readonly string?[] LegacyClassIds =
    [
        null, "magic-user", "cleric", "thief", "warrior", "psionicist", "monk", "bard", "knight", "wizard",
        "druid", "assassin", "ranger", "illusionist", "paladin", "mariner", "cavalier", null, null, "ninja"
    ];

    internal sealed record ClassSource(string File, string MenuField, string? MenuKey, string CurveField, string ProfileField);

    private sealed record RuleClaim<T>(string Path, string? Id, string IdAt, T? Definition, ClassSource? Source) where T : class;

    internal static (Dictionary<string, ClassDefinition> Classes, Dictionary<string, ClassFamilyDefinition> Families,
        Dictionary<string, ClassSource> Sources, bool Migrating)
        ReadClasses(string contentRoot, IReadOnlyDictionary<string, XpCurveDefinition> curves,
            IReadOnlyDictionary<string, LevelUpProfileDefinition> profiles, AbilityCatalog<SkillId> skills, List<string> errors)
    {
        var old = ContentDiscovery.Find(contentRoot, "classes");
        if (old.Files.Count > 0)
        {
            errors.Add(OldClassesMigration);
        }
        errors.AddRange(old.Failures.Select(failure => $"{failure.Path}: {failure.Reason}"));

        var found = ContentDiscovery.Find(contentRoot, ClassesTree);
        var migrating = old.Files.Count > 0 && found.Files.Count == 0 && found.Failures.Count == 0;
        var familyClaims = ReadClassTree(ContentDiscovery.Find(contentRoot, ClassFamiliesTree), ClassFamiliesTree,
            "class family", errors, migrating, (id, fields, accepted) =>
            {
                var name = RequiredText(fields, "name");
                fields.Unknown();
                return name is not null && accepted() ? new ClassFamilyDefinition(id, name) : null;
            });
        var families = UniqueRules(familyClaims, "class family", errors)
            .ToDictionary(claim => claim.Id!, claim => claim.Definition!, StringComparer.Ordinal);
        var claims = ReadClassTree(found, ClassesTree, "class", errors, migrating,
            (id, fields, accepted) => ReadClass(id, fields, families, curves, profiles, skills, accepted));
        var classes = UniqueRules(claims, "class", errors);
        foreach (var clash in claims.Where(claim => claim.Id is not null && ValidMenuKey(claim.Source!.MenuKey))
                     .GroupBy(claim => claim.Source!.MenuKey, StringComparer.Ordinal)
                     .Where(group => group.Select(claim => claim.Id).Distinct(StringComparer.Ordinal).Count() > 1))
        {
            errors.Add($"{ClassesTree}: menuKey '{clash.Key}' is used by " +
                       string.Join(", ", clash.Select(claim => $"{claim.Path}: {claim.Source!.MenuField} (class '{claim.Id}')")));
        }

        return (classes.ToDictionary(claim => claim.Id!, claim => claim.Definition!, StringComparer.Ordinal), families,
            classes.ToDictionary(claim => claim.Id!, claim => claim.Source!, StringComparer.Ordinal), migrating);
    }

    private static ClassDefinition? ReadClass(
        string id, JsonFields fields, IReadOnlyDictionary<string, ClassFamilyDefinition> families,
        IReadOnlyDictionary<string, XpCurveDefinition> curves, IReadOnlyDictionary<string, LevelUpProfileDefinition> profiles,
        AbilityCatalog<SkillId> skills, Func<bool> accepted)
    {
        var name = RequiredText(fields, "name");
        var abbreviation = RequiredText(fields, "abbreviation");
        var number = RequiredNumber(fields, "legacyNumber");
        if (number is { } n && (n <= 0 || n >= LegacyClassIds.Length || LegacyClassIds[n] != id))
            fields.Error(fields.At("legacyNumber"), $"{n} isn't the legacy number for '{id}' (structs.h CLASS_ mapping)");

        var menuKey = RequiredText(fields, "menuKey");
        if (menuKey is not null && !ValidMenuKey(menuKey))
            fields.Error(fields.At("menuKey"), $"'{menuKey}' must be one letter a-z");

        var family = RuleReference(fields, families, "family", "class family");
        var curve = RuleReference(fields, curves, "xpCurve", "XP curve");
        var profile = RuleReference(fields, profiles, "levelUpProfile", "level-up profile");
        var primeStats = ReadPrimeStats(fields);
        var strengthBonus = fields.Boolean("strengthBonus");
        RequirePresence(fields, "strengthBonus");
        var divisor = RequiredNumber(fields, "thac0LevelDivisor");
        if (divisor is < 1)
            fields.Error(fields.At("thac0LevelDivisor"), "must be at least 1");

        var titles = ReadTitles(fields);
        var modifiers = ReadStartingModifiers(fields);
        var startingSkills = ReadStartingSkills(fields, skills);
        fields.Unknown();
        return accepted() && family is not null && curve is not null && profile is not null && name is not null &&
               abbreviation is not null && number is not null && menuKey is not null && strengthBonus is not null && divisor is not null
            ? new ClassDefinition(id, name, abbreviation, number.Value, menuKey, curve, profile, primeStats,
                strengthBonus.Value, divisor.Value, titles, family, modifiers, startingSkills)
            : null;
    }

    private static bool ValidMenuKey(string? key) => key is { Length: 1 } && char.IsAsciiLetterLower(key[0]);

    private static List<string> ReadPrimeStats(JsonFields fields)
    {
        var result = new List<string>();
        if (RequiredCollection(fields, "primeStats", JsonValueKind.Array) is { } entries)
        {
            foreach (var (index, value) in entries.EnumerateArray().Index())
            {
                var path = $"{fields.At("primeStats")}[{index}]";
                string? stat = null;
                if (value.ValueKind == JsonValueKind.String && BrokenText(value, path) is null)
                    stat = value.GetString();
                if (stat is null || !ClassStatIds.Contains(stat))
                    fields.Error(path, $"{(stat is null ? ContentProblem.Written(value) : $"'{stat}'")} isn't one of {string.Join(", ", ClassStatIds)}");
                else
                    result.Add(stat);
            }
        }
        return result;
    }

    private static List<ClassTitle> ReadTitles(JsonFields fields)
    {
        var result = new List<ClassTitle>();
        if (RequiredCollection(fields, "titles", JsonValueKind.Array) is { } entries)
        {
            if (entries.GetArrayLength() != 40)
                fields.Error(fields.At("titles"), $"has {entries.GetArrayLength()} rows; expected 40");

            foreach (var row in ClassRows(fields, "titles", entries, "a class title"))
            {
                var male = RequiredText(row, "male");
                var female = RequiredText(row, "female");
                row.Unknown();
                if (male is not null && female is not null)
                    result.Add(new ClassTitle(male, female));
            }
        }
        return result;
    }

    private static Dictionary<string, int> ReadStartingModifiers(JsonFields fields)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (RequiredCollection(fields, "startingModifiers", JsonValueKind.Object) is { } entries)
        {
            var values = fields.Inner(entries, fields.At("startingModifiers"), "startingModifiers");
            foreach (var stat in ClassStatIds.Where(values.Has))
            {
                if (values.Number(stat) is { } modifier)
                    result.Add(stat, modifier);
            }
            values.Unknown($"isn't one of {string.Join(", ", ClassStatIds)}");
        }
        return result;
    }

    private static List<StartingSkill> ReadStartingSkills(JsonFields fields, AbilityCatalog<SkillId> skills)
    {
        var result = new List<StartingSkill>();
        var used = new HashSet<SkillId>();
        if (RequiredCollection(fields, "startingSkills", JsonValueKind.Array) is { } entries)
        {
            foreach (var row in ClassRows(fields, "startingSkills", entries, "a starting skill"))
            {
                var slug = RequiredText(row, "skill");
                var proficiency = RequiredNumber(row, "proficiency");
                if (proficiency is < 0 or > 100)
                    row.Error(row.At("proficiency"), "must be between 0 and 100");
                row.Unknown();

                if (slug is null)
                    continue;
                if (!skills.TryResolve(slug, out var skill))
                    row.Error(row.At("skill"), $"skill '{slug}' doesn't exist or is ambiguous");
                else if (!used.Add(skill))
                    row.Error(row.At("skill"), $"skill '{slug}' is already listed");
                else if (proficiency is >= 0 and <= 100)
                    result.Add(new StartingSkill(skill, proficiency.Value));
            }
        }
        return result;
    }

    private static IEnumerable<JsonFields> ClassRows(JsonFields fields, string name, JsonElement entries, string owner)
    {
        foreach (var (index, value) in entries.EnumerateArray().Index())
        {
            var path = $"{fields.At(name)}[{index}]";
            if (value.ValueKind == JsonValueKind.Object)
                yield return fields.Inner(value, path, owner);
            else
                fields.Error(path, $"is {ContentProblem.Written(value)}; it takes an object");
        }
    }

    private static T? RuleReference<T>(JsonFields fields, IReadOnlyDictionary<string, T> known, string name, string kind)
        where T : class
    {
        var id = RequiredText(fields, name);
        if (id is null)
            return null;
        if (known.TryGetValue(id, out var definition))
            return definition;
        fields.Error(fields.At(name), $"'{id}' doesn't resolve to a valid {kind}");
        return null;
    }

    private static List<RuleClaim<T>> ReadClassTree<T>(DiscoveredFiles found, string tree, string kind, List<string> errors,
        bool migrating, Func<string, JsonFields, Func<bool>, T?> read) where T : class
    {
        errors.AddRange(found.Failures.Select(failure => $"{failure.Path}: {failure.Reason}"));
        if (!migrating && found.Files.Count == 0 && found.Failures.Count == 0)
            errors.Add($"{tree}/: {(found.Found ? "no JSON files" : "folder not found")}; {kind} documents are required");

        var claims = new List<RuleClaim<T>>();
        foreach (var file in found.Files)
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file.FullPath), new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip
                });
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    errors.Add($"{file.Path}: a {kind} document must be a JSON object");
                    continue;
                }

                var before = errors.Count;
                string? claim = null;
                var fields = new JsonFields(document.RootElement, "", $"a {kind}", (at, reason) =>
                    errors.Add($"{file.Path}: {(claim is null ? "" : $"({kind} '{claim}') ")}{at} {reason}"));
                claim = fields.UnambiguousText("id");
                var idAt = fields.At("id");
                var id = RequiredSlug(fields, "id");
                ReadClassVersion(fields);
                var definition = read(id ?? claim ?? "", fields, () => before == errors.Count);
                var source = tree == ClassesTree
                    ? new ClassSource(file.Path, fields.At("menuKey"), fields.UnambiguousText("menuKey"),
                        fields.At("xpCurve"), fields.At("levelUpProfile"))
                    : null;
                claims.Add(new RuleClaim<T>(file.Path, string.IsNullOrWhiteSpace(claim) ? null : claim,
                    idAt, definition, source));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                errors.Add($"{file.Path}: {error.Message}");
            }
        }
        return claims;
    }

    private static IReadOnlyList<RuleClaim<T>> UniqueRules<T>(List<RuleClaim<T>> claims, string kind, List<string> errors)
        where T : class
    {
        var unique = new List<RuleClaim<T>>();
        foreach (var group in claims.Where(claim => claim.Id is not null).GroupBy(claim => claim.Id, StringComparer.Ordinal))
        {
            var candidates = group.ToArray();
            if (candidates.Length > 1)
            {
                errors.Add($"duplicate {kind} id '{group.Key}': " +
                    string.Join(", ", candidates.Select(claim => $"{claim.Path}: {claim.IdAt}")));
            }
            else if (candidates[0].Definition is not null)
            {
                unique.Add(candidates[0]);
            }
        }
        return unique;
    }

    private static void ReadClassVersion(JsonFields fields)
    {
        var copies = fields.Kind("version");
        var version = fields.Value("version");
        if (version is { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out var value) && value == 1)
            return;

        var supplied = version?.GetRawText() ?? (copies is null ? string.Join(" and ", fields.WrittenValues("version")) : "missing");
        fields.Error(fields.At("version"), $"is {supplied}; the supported version is integer 1");
    }

    private static string? RequiredSlug(JsonFields fields, string name)
    {
        var text = RequiredText(fields, name);
        if (text is null || ClassSlug().IsMatch(text))
            return text;
        fields.Error(fields.At(name), $"'{text}' must be a slug of lowercase ASCII letters or digits separated by single hyphens");
        return null;
    }

    private static string? RequiredText(JsonFields fields, string name)
    {
        var text = fields.Text(name);
        if (fields.Kind(name) is JsonValueKind.Undefined or JsonValueKind.Null || text is not null && string.IsNullOrWhiteSpace(text))
            fields.Error(fields.At(name), "requires nonblank text");
        return text;
    }

    private static int? RequiredNumber(JsonFields fields, string name)
    {
        var number = fields.Number(name);
        RequirePresence(fields, name);
        return number;
    }

    private static void RequirePresence(JsonFields fields, string name)
    {
        if (fields.Kind(name) is JsonValueKind.Undefined)
            fields.Error(fields.At(name), "is required");
    }

    private static JsonElement? RequiredCollection(JsonFields fields, string name, JsonValueKind kind)
    {
        var value = fields.Typed(name, kind, kind == JsonValueKind.Array ? "an array" : "an object", orNull: false);
        RequirePresence(fields, name);
        return value;
    }

    [GeneratedRegex(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z")]
    private static partial Regex ClassSlug();
}
