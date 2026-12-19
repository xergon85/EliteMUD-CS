using System.Text.RegularExpressions;
using EliteMud.Game;

namespace EliteMud.Legacy.Import;

public sealed partial class LegacyRulesImporter
{
    private static readonly (string Symbol, ClassFamilyRulesContent Family)[] LegacyFamilies =
    [
        ("CLASS_MAGIC_USER", new(1, "magic-user", "Magic-user")),
        ("CLASS_CLERIC", new(1, "cleric", "Cleric")),
        ("CLASS_THIEF", new(1, "thief", "Thief")),
        ("CLASS_WARRIOR", new(1, "warrior", "Warrior"))
    ];

    private static string ClassFamily(int number, Dictionary<string, int> defines)
    {
        // The four class predicates test the original class number modulo four (utils.h:278–297).
        foreach (var (symbol, family) in LegacyFamilies)
        {
            if (defines.TryGetValue(symbol, out var first) && number % 4 == first % 4)
                return family.Id;
        }
        throw new InvalidDataException($"structs.h: no class family for legacy class number {number}");
    }

    private static Dictionary<string, IReadOnlyDictionary<string, int>> ReadStartingModifiers(
        LegacySource source, Dictionary<string, int> defines, IReadOnlyList<string> classNames, LegacyImportLog log)
    {
        var (function, line) = source.Function("act.wizard.c", "roll_abilities");
        function = StripRuleComments(function);
        var switchStart = function.IndexOf("switch", StringComparison.Ordinal);
        if (switchStart < 0)
            throw new InvalidDataException("act.wizard.c roll_abilities(): missing class switch");

        var baseline = ReadAbilityAssignments(function[..switchStart]);
        foreach (var stat in StatNames.Values)
        {
            if (!baseline.ContainsKey(stat))
                throw new InvalidDataException($"act.wizard.c roll_abilities(): missing baseline for {stat}");
        }

        var result = new Dictionary<string, IReadOnlyDictionary<string, int>>(StringComparer.Ordinal);
        foreach (var (members, body) in CaseGroups(Switch(function, "temp", "act.wizard.c roll_abilities()"), defines, classNames))
        {
            var changes = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (stat, assigned) in ReadAbilityAssignments(body))
            {
                var delta = (long)assigned - baseline[stat];
                if (delta is < int.MinValue or > int.MaxValue)
                    throw new InvalidDataException($"act.wizard.c roll_abilities(): {stat} modifier for {string.Join(", ", members)} is outside Int32");
                if (delta != 0)
                    changes.Add(stat, (int)delta);
            }
            foreach (var member in members)
                AddStartingCase(result, member, changes, "roll_abilities");
            log.Info("Starting modifiers", $"act.wizard.c:{line} roll_abilities()", $"{string.Join(", ", members)}: " +
                string.Join(", ", changes.Select(pair => $"{pair.Key} {pair.Value:+#;-#;0}")));
        }
        return result;
    }

    private static Dictionary<string, int> ReadAbilityAssignments(string body)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (Match assignment in AbilityAssignment().Matches(body))
        {
            if (!StatNames.TryGetValue(assignment.Groups[1].Value, out var stat))
                continue;
            if (!int.TryParse(assignment.Groups[2].Value.Trim(), out var number) || !result.TryAdd(stat, number))
                throw new InvalidDataException($"act.wizard.c roll_abilities(): unreadable or repeated assignment for {stat}");
        }
        return result;
    }

    private static Dictionary<string, IReadOnlyList<StartingSkillContent>> ReadStartingSkills(
        LegacySource source, Dictionary<string, int> defines, IReadOnlyList<string> classNames,
        IReadOnlyDictionary<string, LegacyClass> classes, AbilityCatalog<SkillId> skills, LegacyImportLog log)
    {
        var (function, line) = source.Function("act.wizard.c", "do_start");
        var classSwitch = Switch(StripRuleComments(function), "GET_CLASS(ch)", "act.wizard.c do_start()");
        var skillIds = Define().Matches(StripRuleComments(source.Read("spells.h")))
            .Where(define => define.Groups["name"].Value.StartsWith("SKILL_", StringComparison.Ordinal))
            .ToLookup(define => define.Groups["name"].Value, define => define.Groups["value"].Value, StringComparer.Ordinal);
        var result = new Dictionary<string, IReadOnlyList<StartingSkillContent>>(StringComparer.Ordinal);
        var recognizedGrants = 0;
        foreach (var (members, body) in CaseGroups(classSwitch, defines, classNames))
        {
            var grants = new List<StartingSkillContent>();
            foreach (Match grant in SkillGrant().Matches(body))
            {
                recognizedGrants++;
                var symbol = grant.Groups[1].Value.Trim();
                var values = skillIds[symbol].ToArray();
                if (values.Length > 1)
                    throw new InvalidDataException($"spells.h: ambiguous skill symbol '{symbol}' for {string.Join(", ", members)}");
                if (values is not [var value] || !int.TryParse(value, out var number) || number <= 0)
                    throw new InvalidDataException($"act.wizard.c do_start(): unknown skill symbol '{symbol}' for {string.Join(", ", members)} (spells.h)");
                if (skills.SlugOf(new SkillId(number)) is not { } slug)
                    throw new InvalidDataException($"act.wizard.c do_start(): {symbol} ({number}) for {string.Join(", ", members)} has no unambiguous canonical skill definition");
                if (!int.TryParse(grant.Groups[2].Value.Trim(), out var proficiency) || proficiency is < 0 or > 100)
                    throw new InvalidDataException($"act.wizard.c do_start(): unreadable proficiency for {symbol}");
                if (grants.Any(existing => existing.Skill == slug))
                    throw new InvalidDataException($"act.wizard.c do_start(): duplicate starting skill '{slug}' for {string.Join(", ", members)}");
                grants.Add(new StartingSkillContent(slug, proficiency));
                log.Info("Starting skill", $"act.wizard.c:{line} do_start()", $"{string.Join(", ", members)}: {slug} {proficiency}");
            }
            foreach (var member in members)
                AddStartingCase(result, member, grants, "do_start");
        }
        if (CaseLabel().Matches(classSwitch).Count != result.Count ||
            Regex.Matches(classSwitch, @"\bSET_SKILL\b").Count != recognizedGrants)
            throw new InvalidDataException("act.wizard.c do_start(): unreadable class switch or starting skill grant");
        // These ordinary single classes have grants in do_start; the others need no case.
        foreach (var member in new[] { "thief", "assassin", "bard", "mariner", "ranger" })
        {
            if (classes.ContainsKey(member) && (!result.TryGetValue(member, out var grants) || grants.Count == 0))
                throw new InvalidDataException($"act.wizard.c do_start(): missing starting skill grants for class '{member}'");
        }
        return result;
    }

    private static void AddStartingCase<T>(Dictionary<string, T> cases, string member, T value, string function)
    {
        if (!cases.TryAdd(member, value))
            throw new InvalidDataException($"act.wizard.c {function}(): duplicate case for class '{member}'");
    }

    [GeneratedRegex(@"\bch\s*->\s*abilities\s*\.\s*(\w+)\s*=\s*([^;]+);")]
    private static partial Regex AbilityAssignment();

    [GeneratedRegex(@"\bSET_SKILL\s*\(\s*ch\s*,\s*([^,]+),\s*([^\)]+)\)\s*;")]
    private static partial Regex SkillGrant();

    [GeneratedRegex(@"\bstradd\s*=\s*TRUE\s*;")]
    private static partial Regex ExceptionalStrength();
}
