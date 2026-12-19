using System.Text.Json;
using EliteMud.Game;
using static EliteMud.IO.AbilityDocumentIdentity;
using static EliteMud.IO.JsonFields;

namespace EliteMud.IO;

internal enum SkillDocumentProblemKind { File, Field, LeftOut }

internal sealed record SkillDocumentProblem(SkillDocumentProblemKind Kind, string At, string Message);

internal sealed record SkillDocument(AbilityFileIdentity? Claim, SkillMetadata? Definition, IReadOnlyList<SkillDocumentProblem> Problems)
{
    public bool Kept => Claim is { Id: >= 1, Status: not null } && Problems.Count == 0;
}

/// <summary>Reads the same skill documents for catalog export and server startup.</summary>
internal static class SkillDocumentReader
{
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    public static SkillDocument Read(string path, string file)
    {
        JsonDocument document;
        try
        {
            var bytes = File.ReadAllBytes(path);
            document = JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith(Utf8Bom) ? Utf8Bom.Length : 0));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return FileError($"can't be read: {error.Message}");
        }
        catch (JsonException error)
        {
            return FileError($"isn't JSON at line {error.LineNumber + 1}, column {error.BytePositionInLine + 1}: " +
                             error.Message.Split(" LineNumber:")[0]);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return FileError($"is {ContentProblem.Written(root)}; it takes an object, one skill");

            var problems = new List<SkillDocumentProblem>();
            var fields = new JsonFields(root, "", "a skill",
                (at, message) => problems.Add(new SkillDocumentProblem(SkillDocumentProblemKind.Field, at, message)));
            var claim = ReadVersionedIdentity(fields, file, "skill", SkillVersion(fields));
            SkillMetadata? skill = null;
            if (claim.Status == AbilityStatus.Planned)
                fields.Unknown("is forbidden for planned entries");
            else if (claim.Status is not null)
                skill = ReadSkill(fields, claim.Id.GetValueOrDefault(), claim.Name ?? string.Empty);

            if (problems.Count != 0 || claim.Status is null)
                return new SkillDocument(claim, null, problems);
            if (claim.Id is not >= 1)
                return new SkillDocument(claim, null, [new(SkillDocumentProblemKind.LeftOut, claim.IdAt,
                    $"is {claim.Id}; skills are numbered from 1. Left out.")]);
            return new SkillDocument(claim, skill is null ? null : skill with
            {
                Source = new ContentSource(file),
                Status = claim.Status.Value
            }, problems);
        }
    }

    private static SkillDocument FileError(string message) => new(null, null, [new(SkillDocumentProblemKind.File, "", message)]);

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

    private static SkillMetadata ReadSkill(JsonFields fields, int id, string name)
    {
        var aliases = ReadTextList(fields, "aliases");
        var description = fields.Text("description") ?? string.Empty;
        var type = fields.Text("type") ?? string.Empty;
        var category = fields.Text("category") ?? string.Empty;
        var minimumLevel = fields.Number("minimumLevel") ?? 0;
        var waitStateRounds = fields.Number("waitStateRounds") ?? 0;
        var skillgainCooldown = fields.Number("skillgainCooldown") ?? 0;
        var classRestrictions = ReadSkillRestrictions(fields);
        var mechanics = ReadSkillMechanics(fields);
        if (fields.Kind("mechanics") is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            fields.Error(fields.At("mechanics"), "a skill needs mechanics");
        }
        fields.Unknown();

        return new SkillMetadata(new SkillId(id), name, aliases, description, type, category, minimumLevel,
            waitStateRounds, skillgainCooldown, classRestrictions, mechanics)
        {
            FieldNames = fields.Names()
        };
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
