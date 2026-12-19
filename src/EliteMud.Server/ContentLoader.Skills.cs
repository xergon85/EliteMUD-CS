using System.Text.Json;
using EliteMud.Application.Skills;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>Skills read from their individual files, findings, and the number left out.</summary>
internal sealed record SkillFile(
    IReadOnlyDictionary<SkillId, SkillMetadata> Skills, IReadOnlyList<SkillFinding> Findings, int LeftOut);

/// <summary>Reads one skill per file under rules/skills. File paths and parsing stay in the server.</summary>
internal static partial class ContentLoader
{
    private const string SkillsTree = "rules/skills";
    private const string OldSkillsFile = "skills/skills.json";
    private static readonly byte[] SkillUtf8Bom = [0xEF, 0xBB, 0xBF];

    public static SkillFile ReadSkills(string contentRoot)
    {
        var findings = new List<SkillFinding>();
        var oldFile = File.Exists(Path.Combine(contentRoot, OldSkillsFile));
        if (oldFile)
        {
            findings.Add(new SkillFinding(ContentSeverity.Error, SkillFinding.OldSkillFile, OldSkillsFile, "", null, null,
                "is no longer read: each skill is a file of its own under rules/skills/ now " +
                "(docs/content-schema.md, Skills)"));
        }

        var found = ContentDiscovery.Find(contentRoot, SkillsTree);
        findings.AddRange(found.Failures.Select(failure => new SkillFinding(
            ContentSeverity.Error, SkillFinding.MalformedFile, failure.Path, "", null, null, failure.Reason)));
        if (!oldFile && found.Failures.Count == 0 && found.Files.Count == 0)
        {
            findings.Add(new SkillFinding(ContentSeverity.Warning, SkillFinding.LeftOut, SkillsTree, "", null, null,
                found.Found
                    ? "has no skill file, so the content defines no skill"
                    : "isn't there, so the content defines no skill"));
        }

        var skills = new Dictionary<SkillId, SkillMetadata>();
        var claims = new List<SkillIdClaim>();
        var leftOut = 0;
        foreach (var file in found.Files)
        {
            var (skill, claim, fileFindings) = ReadSkillFile(file);
            findings.AddRange(fileFindings);
            if (claim is not null)
            {
                claims.Add(claim with { Kept = skill is not null });
            }

            if (skill is null)
            {
                leftOut++;
                continue;
            }

            skills[skill.Id] = skill;
        }

        foreach (var claimed in claims.GroupBy(claim => claim.Id).Select(group => group.ToList())
                     .Where(group => group.Count > 1))
        {
            foreach (var claim in claimed)
            {
                var others = claimed.Where(other => other != claim).Select(other => other.File).ToList();
                var message = $"is {claim.Id}, as at {string.Join(", ", others.Take(3))}" +
                              (others.Count > 3 ? $" and {others.Count - 3} more" : "") +
                              "; no skill with this id counts until only one has it";
                findings.Add(new SkillFinding(ContentSeverity.Error, SkillFinding.DuplicateId, claim.File,
                    claim.IdAt, claim.Id, claim.Name, message));
            }

            skills.Remove(new SkillId(claimed[0].Id));
            leftOut += claimed.Count(claim => claim.Kept);
        }

        return new SkillFile(skills, findings, leftOut);
    }

    /// <summary>Compatibility helper for callers outside startup; startup and --validate consume ReadSkills directly.</summary>
    public static IReadOnlyDictionary<SkillId, SkillMetadata> LoadSkills(string contentRoot)
    {
        var file = ReadSkills(contentRoot);
        foreach (var finding in file.Findings)
        {
            Log.Log(finding.Severity == ContentSeverity.Error ? LogLevel.Error : LogLevel.Warning,
                "{Finding}", finding.Detail);
        }

        Log.LogInformation("Loaded {Count} skill definitions from {Path}", file.Skills.Count, SkillsTree);
        return file.Skills;
    }

    private static (SkillMetadata? Skill, SkillIdClaim? Claim, List<SkillFinding> Findings) ReadSkillFile(ContentFile file)
    {
        var findings = new List<SkillFinding>();
        void FileError(string message) => findings.Add(new SkillFinding(
            ContentSeverity.Error, SkillFinding.MalformedFile, file.Path, "", null, null, message));

        JsonDocument document;
        try
        {
            var bytes = File.ReadAllBytes(file.FullPath);
            document = JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith(SkillUtf8Bom) ? SkillUtf8Bom.Length : 0));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            FileError($"can't be read: {error.Message}");
            return (null, null, findings);
        }
        catch (JsonException error)
        {
            FileError($"isn't JSON at line {error.LineNumber + 1}, column {error.BytePositionInLine + 1}: " +
                      error.Message.Split(" LineNumber:")[0]);
            return (null, null, findings);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                FileError($"is {ContentProblem.Written(root)}; it takes an object, one skill");
                return (null, null, findings);
            }

            var errors = new List<(string At, string Message)>();
            var fields = new JsonFields(root, "", "a skill", (path, message) => errors.Add((path, message)));
            var (claimedId, idField) = ClaimedId(root);
            SkillMetadata? skill = null;
            int? id = claimedId;
            string? name = null;
            if (SkillVersion(fields))
            {
                (skill, id, name) = ReadSkill(fields);
            }

            SkillFinding Found(string path, string message) =>
                new(ContentSeverity.Error, SkillFinding.MalformedSkill, file.Path, path, id, name, message);

            findings.AddRange(errors.Select(error => Found(error.At, error.Message)));
            var claim = claimedId is { } claimed and >= 1
                ? new SkillIdClaim(claimed, file.Path, idField, name)
                : null;
            if (skill is null || errors.Count > 0)
            {
                return (null, claim, findings);
            }

            if (skill.Id.Value < 1)
            {
                findings.Add(new SkillFinding(ContentSeverity.Warning, SkillFinding.LeftOut, file.Path,
                    fields.At("id"), skill.Id.Value, skill.Name,
                    $"is {skill.Id.Value}; skills are numbered from 1. Left out."));
                return (null, claim, findings);
            }

            return (skill with { Source = new ContentSource(file.Path) }, claim, findings);
        }
    }

    private sealed record SkillIdClaim(int Id, string File, string IdAt, string? Name, bool Kept = false);

    private static bool SkillVersion(JsonFields fields)
    {
        if (!fields.Has("version"))
        {
            fields.Error("", "has no version; a skill file is version 1");
            return false;
        }

        switch (fields.Value("version"))
        {
            case { ValueKind: JsonValueKind.Number } version when version.TryGetInt32(out var number) && number == 1:
                return true;
            case { } version:
                fields.Error(fields.At("version"), $"is {ContentProblem.Written(version)}; a skill file is version 1");
                return false;
            default:
                return false;
        }
    }

    private static (SkillMetadata Skill, int? Id, string? Name) ReadSkill(JsonFields fields)
    {
        if (!fields.Has("id"))
        {
            fields.Error("", "has no id");
        }

        if (!fields.Has("name"))
        {
            fields.Error("", "has no name");
        }

        var written = fields.Number("id");
        var id = written ?? 0;
        var name = fields.Text("name");
        if (name is null && fields.Kind("name") == JsonValueKind.Null)
        {
            fields.Error(fields.At("name"), "is null; a skill needs a nonblank name");
        }
        if (name is not null && string.IsNullOrWhiteSpace(name))
        {
            fields.Error(fields.At("name"), "is blank; a skill needs a nonblank name");
        }

        var aliases = ReadTextList(fields, "aliases");
        var description = fields.Text("description") ?? string.Empty;
        var type = fields.Text("type") ?? string.Empty;
        var category = fields.Text("category") ?? string.Empty;
        var minimumLevel = fields.Number("minimumLevel") ?? 0;
        var waitStateRounds = fields.Number("waitStateRounds") ?? 0;
        var skillgainCooldown = fields.Number("skillgainCooldown") ?? 0;
        var classRestrictions = ReadSkillRestrictions(fields);
        var mechanics = ReadSkillMechanics(fields);
        fields.Unknown();

        var metadata = new SkillMetadata(new SkillId(id), name ?? string.Empty, aliases, description, type, category, minimumLevel,
            waitStateRounds, skillgainCooldown, classRestrictions, mechanics)
        {
            FieldNames = fields.Names()
        };
        return (metadata, written, name);
    }

    private static IReadOnlyList<string> ReadTextList(JsonFields owner, string field)
    {
        var result = new List<string>();
        var at = owner.At(field);
        if (owner.Typed(field, JsonValueKind.Array, "a list of text") is not { } list)
        {
            return result;
        }

        foreach (var (value, index) in list.EnumerateArray().Select((value, index) => (value, index)))
        {
            var path = $"{at}[{index}]";
            if (value.ValueKind == JsonValueKind.String)
            {
                try
                {
                    result.Add(value.GetString()!);
                }
                catch (InvalidOperationException)
                {
                    owner.Error(path, BrokenTextMessage);
                }
            }
            else
            {
                owner.Error(path, $"is {ContentProblem.Written(value)}; it takes text");
            }
        }

        return result;
    }

    private static IReadOnlyDictionary<string, ClassSkillRestriction> ReadSkillRestrictions(JsonFields skill)
    {
        var restrictions = new Dictionary<string, ClassSkillRestriction>(StringComparer.Ordinal);
        var firstAt = new Dictionary<string, int>(StringComparer.Ordinal);
        var at = skill.At("classRestrictions");
        if (skill.Typed("classRestrictions", JsonValueKind.Array, "a list of class restrictions") is not { } list)
        {
            return restrictions;
        }

        foreach (var (entry, index) in list.EnumerateArray().Select((entry, index) => (entry, index)))
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                skill.Error($"{at}[{index}]",
                    $"is {ContentProblem.Written(entry)}; it takes an object with class, minLevel, maxProficiency and difficulty");
                continue;
            }

            var restriction = skill.Inner(entry, $"{at}[{index}]", "a class restriction");
            var name = restriction.Text("class");
            var minLevel = restriction.NumberOrNull("minLevel");
            var maxProficiency = restriction.Number("maxProficiency") ?? 0;
            var difficulty = restriction.Number("difficulty") ?? 0;
            restriction.Unknown();
            if (name is null || string.IsNullOrWhiteSpace(name))
            {
                var reason = name is not null ? "is blank; it takes the name of a class"
                    : restriction.Kind("class") switch
                    {
                        JsonValueKind.Undefined => "has no class; a class restriction names the class it is for",
                        JsonValueKind.Null => "is null; it takes the name of a class",
                        _ => null
                    };
                if (reason is not null)
                {
                    skill.Error(restriction.At("class"), reason);
                }

                continue;
            }

            if (firstAt.TryGetValue(name, out var first))
            {
                skill.Error(restriction.At("class"),
                    $"is '{name}', already restricted at {skill.Spelled("classRestrictions")}[{first}]");
                continue;
            }

            firstAt[name] = index;
            restrictions[name] = new ClassSkillRestriction(
                minLevel, maxProficiency, difficulty, restriction.At("class"));
        }

        return restrictions;
    }

    private static SkillMechanics? ReadSkillMechanics(JsonFields skill)
    {
        if (skill.Typed("mechanics", JsonValueKind.Object, "an object") is not { } written)
        {
            return null;
        }

        var mechanics = skill.Inner(written, skill.At("mechanics"), "skill mechanics");
        var read = new SkillMechanics
        {
            DamageFormula = mechanics.Text("damageFormula"),
            DamageMultiplierFormula = mechanics.Text("damageMultiplierFormula"),
            HitFormula = mechanics.Text("hitFormula"),
            ActivationFormula = mechanics.Text("activationFormula"),
            EffectFormula = mechanics.Text("effectFormula"),
            Requirements = ReadRequirements(mechanics),
            Effects = ReadEffects(mechanics),
            Note = mechanics.Text("note"),
            FieldNames = mechanics.Names()
        };
        mechanics.Unknown();
        return read;
    }

    private static IReadOnlyList<SkillRequirement>? ReadRequirements(JsonFields mechanics)
    {
        var at = mechanics.At("requirements");
        if (mechanics.Typed("requirements", JsonValueKind.Array, "a list of requirements") is not { } list)
        {
            return null;
        }

        var requirements = new List<SkillRequirement>();
        foreach (var (entry, index) in list.EnumerateArray().Select((entry, index) => (entry, index)))
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                mechanics.Error($"{at}[{index}]", $"is {ContentProblem.Written(entry)}; it takes a requirement object");
                continue;
            }

            var fields = mechanics.Inner(entry, $"{at}[{index}]", "a requirement");
            var type = fields.Text("type") ?? string.Empty;
            var value = fields.Text("value") ?? string.Empty;
            var message = fields.Text("message") ?? string.Empty;
            var implemented = fields.Boolean("implemented") ?? true;
            fields.Unknown();
            requirements.Add(new SkillRequirement
            {
                Type = type, Value = value, Message = message, Implemented = implemented
            });
        }

        return requirements;
    }

    private static IReadOnlyList<SkillEffect>? ReadEffects(JsonFields mechanics)
    {
        var at = mechanics.At("effects");
        if (mechanics.Typed("effects", JsonValueKind.Array, "a list of effects") is not { } list)
        {
            return null;
        }

        var effects = new List<SkillEffect>();
        foreach (var (entry, index) in list.EnumerateArray().Select((entry, index) => (entry, index)))
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                mechanics.Error($"{at}[{index}]", $"is {ContentProblem.Written(entry)}; it takes an effect object");
                continue;
            }

            var fields = mechanics.Inner(entry, $"{at}[{index}]", "an effect");
            var type = fields.Text("type") ?? string.Empty;
            var target = fields.Text("target");
            var effect = fields.Text("effect");
            var value = fields.Any("value");
            var description = fields.Text("description");
            fields.Unknown();
            if (value is { } raw && BrokenText(raw, fields.At("value")) is { } broken)
            {
                fields.Error(broken, BrokenTextMessage);
                continue;
            }

            effects.Add(new SkillEffect
            {
                Type = type, Target = target, Effect = effect,
                Value = value?.ToString(), Description = description
            });
        }

        return effects;
    }
}
