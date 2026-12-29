using System.Text.Json;
using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>JSON document helpers shared by content readers; policy remains in each reader.</summary>
internal static partial class ContentLoader
{
    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    /// <summary>A file that holds one JSON object, or what is wrong with it.</summary>
    /// <param name="what">What the object is, such as "one skill"</param>
    private static (JsonDocument? Document, string? Problem) ReadObject(ContentFile file, string what)
    {
        JsonDocument document;
        try
        {
            var bytes = File.ReadAllBytes(file.FullPath);
            document = JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith(ByteOrderMark) ? ByteOrderMark.Length : 0));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, $"can't be read: {error.Message}");
        }
        catch (JsonException error)
        {
            return (null, $"isn't JSON at line {error.LineNumber + 1}, column {error.BytePositionInLine + 1}: " +
                          error.Message.Split(" LineNumber:")[0]);
        }

        if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            return (document, null);
        }

        using (document)
        {
            return (null, $"is {ContentProblem.Written(document.RootElement)}; it takes an object, {what}");
        }
    }

    /// <summary>Whether the file is version 1; if not, it is told.</summary>
    /// <param name="what">What the file is, such as "a skill file"</param>
    private static bool IsVersion1(JsonFields fields, string what)
    {
        if (!fields.Has("version"))
        {
            fields.Error("", $"has no version; {what} is version 1");
            return false;
        }

        switch (fields.Value("version"))
        {
            case { ValueKind: JsonValueKind.Number } version when version.TryGetInt32(out var number) && number == 1:
                return true;
            case { } version:
                fields.Error(fields.At("version"), $"is {ContentProblem.Written(version)}; {what} is version 1");
                return false;
            default:
                return false;
        }
    }

    private static string? ReadableName(JsonProperty field)
    {
        try
        {
            return field.Name;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private const string BrokenTextMessage = "is text that isn't valid Unicode, such as a lone \\uD800";

    private static string? BrokenText(JsonElement value, string at)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                return value.EnumerateObject()
                    .Select(field => ReadableName(field) is { } name ? BrokenText(field.Value, $"{at}.{name}") : at)
                    .FirstOrDefault(broken => broken != null);
            case JsonValueKind.Array:
                return value.EnumerateArray().Select((item, index) => BrokenText(item, $"{at}[{index}]"))
                    .FirstOrDefault(broken => broken != null);
            case JsonValueKind.String:
                try
                {
                    value.GetString();
                    return null;
                }
                catch (InvalidOperationException)
                {
                    return at;
                }
            default:
                return null;
        }
    }

    /// <summary>
    /// Reads an object's fields once, without regard to case. Every reader that uses it tells the same written
    /// paths and duplicate-key behavior; each reader decides which fields and values are valid.
    /// </summary>
    internal sealed class JsonFields(JsonElement written, string at, string owner, Action<string, string> error)
    {
        private readonly HashSet<string> _read = new(StringComparer.OrdinalIgnoreCase);

        public string At(string name) => at.Length == 0 ? Spelled(name) : $"{at}.{Spelled(name)}";

        public IReadOnlyDictionary<string, string> Names()
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in written.EnumerateObject().Select(ReadableName).OfType<string>())
            {
                names.TryAdd(name, name);
            }

            return names;
        }

        public string Spelled(string name) => written.EnumerateObject().Select(ReadableName)
            .FirstOrDefault(field => string.Equals(field, name, StringComparison.OrdinalIgnoreCase)) ?? name;

        public void Error(string path, string message) => error(path.Length == 0 ? at : path, message);

        public JsonFields Inner(JsonElement value, string path, string what) => new(value, path, what, error);

        public bool Has(string name) => Written(name).Any();

        public JsonValueKind? Kind(string name) => Written(name).ToList() switch
        {
            [] => JsonValueKind.Undefined,
            [var only] => only.ValueKind,
            _ => null
        };

        /// <summary>A readable ID claims its number even when the file is invalid for another reason.</summary>
        public int? AbilityId(bool report)
        {
            var copies = Written("id").ToArray();
            if (report)
            {
                _read.Add("id");
                if (copies.Length == 0)
                {
                    Error(At("id"), "has no id");
                    return null;
                }

                if (copies is [var only])
                {
                    return WholeNumber("id", only, "a whole number");
                }

                Repeated("id");
            }

            var claimed = copies.Select(value => value.ValueKind == JsonValueKind.Number &&
                value.TryGetInt32(out var id) ? (int?)id : null).Distinct().ToArray();
            return claimed is [{ } idClaim] ? idClaim : null;
        }

        public string? AbilitySlug(string kind)
        {
            var slug = Text("slug");
            if (Kind("slug") is null)
            {
                return WrittenSlug();
            }

            if (Kind("slug") is JsonValueKind.Undefined or JsonValueKind.Null ||
                slug is not null && string.IsNullOrWhiteSpace(slug))
            {
                Error(At("slug"), $"a {kind} needs a nonblank slug");
            }

            return slug;
        }

        /// <summary>The slug, if it can be read and its copies agree. Tells of no mistake.</summary>
        public string? WrittenSlug()
        {
            var claimed = Written("slug").Select(ReadableText).Distinct(StringComparer.Ordinal).ToArray();
            return claimed is [{ } only] ? only : null;
        }

        private static string? ReadableText(JsonElement value)
        {
            try
            {
                return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        public int? Number(string name) => Value(name) is { } value ? WholeNumber(name, value, "a whole number") : null;

        /// <summary>As <see cref="Number"/>, where one below 0 is a mistake too.</summary>
        public int? NumberFrom0(string name)
        {
            var number = Number(name);
            if (number is >= 0 or null)
            {
                return number;
            }

            error(At(name), $"is {number}; it takes a whole number, 0 or more");
            return null;
        }

        public string? Text(string name)
        {
            try
            {
                return Typed(name, JsonValueKind.String, "text")?.GetString();
            }
            catch (InvalidOperationException)
            {
                error(At(name), BrokenTextMessage);
                return null;
            }
        }

        /// <summary>True or false, or null when it isn't written.</summary>
        public bool? Flag(string name)
        {
            switch (Value(name))
            {
                case null or { ValueKind: JsonValueKind.Null }:
                    return null;
                case { ValueKind: JsonValueKind.True or JsonValueKind.False } value:
                    return value.GetBoolean();
                case { } value:
                    error(At(name), $"is {ContentProblem.Written(value)}; it takes true or false");
                    return null;
            }
        }

        public JsonElement? Typed(string name, JsonValueKind kind, string takes, bool orNull = true)
        {
            switch (Value(name))
            {
                case null:
                case { ValueKind: JsonValueKind.Null } when orNull:
                    return null;
                case { } value when value.ValueKind == kind:
                    return value;
                case { } value:
                    error(At(name), $"is {ContentProblem.Written(value)}; it takes {takes}");
                    return null;
            }
        }

        public JsonElement? Any(string name) => Value(name);

        public void Unknown(string? reason = null)
        {
            foreach (var name in written.EnumerateObject().Select(ReadableName)
                         .Where(name => name is null || !_read.Contains(name)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                error(name is null ? at : At(name),
                    name is null ? "has a field name that isn't valid Unicode, such as a lone \\uD800"
                        : reason ?? $"isn't a field of {owner}");
            }
        }

        public JsonElement? Value(string name)
        {
            _read.Add(name);
            var copies = Written(name).ToList();
            if (copies.Count > 1)
            {
                Repeated(name);
                return null;
            }

            return copies.Count == 1 ? copies[0] : null;
        }

        private void Repeated(string name) =>
            Error(At(name), "is written twice; JSON readers disagree on which counts, so neither does");

        private IEnumerable<JsonElement> Written(string name) => written.EnumerateObject()
            .Where(field => string.Equals(ReadableName(field), name, StringComparison.OrdinalIgnoreCase))
            .Select(field => field.Value);

        private int? WholeNumber(string name, JsonElement value, string takes)
        {
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            {
                return number;
            }

            return WrongType(name, value, takes);
        }

        private int? WrongType(string name, JsonElement value, string takes)
        {
            error(At(name), $"is {ContentProblem.Written(value)}; it takes {takes}");
            return null;
        }
    }
}
