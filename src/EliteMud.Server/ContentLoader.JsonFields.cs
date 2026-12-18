using System.Text.Json;
using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>JSON document helpers shared by content readers; policy remains in each reader.</summary>
internal static partial class ContentLoader
{
    private static (int? Id, string Field) ClaimedId(JsonElement entry)
    {
        var fields = entry.EnumerateObject()
            .Where(field => string.Equals(ReadableName(field), "id", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var ids = fields
            .Select(field => field.Value.ValueKind == JsonValueKind.Number && field.Value.TryGetInt32(out var id)
                ? id
                : (int?)null)
            .Distinct()
            .ToList();
        return (ids is [{ } only] ? only : null, fields is [var first, ..] ? first.Name : "id");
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
    /// Reads an object's fields once, without regard to case. Both document readers use it for the same written
    /// paths and duplicate-key behavior; each reader decides which fields and values are valid.
    /// </summary>
    private sealed class JsonFields(JsonElement written, string at, string owner, Action<string, string> error)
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

        public int? Number(string name) => Value(name) is { } value ? WholeNumber(name, value, "a whole number") : null;

        public int? NumberOrNull(string name) => Value(name) is { ValueKind: not JsonValueKind.Null } value
            ? WholeNumber(name, value, "a whole number, or null")
            : null;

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

        public bool? Boolean(string name) => Value(name) switch
        {
            null => null,
            { ValueKind: JsonValueKind.True } => true,
            { ValueKind: JsonValueKind.False } => false,
            { } value => WrongBoolean(name, value, "a true or false value")
        };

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

        public void Unknown()
        {
            foreach (var name in written.EnumerateObject().Select(ReadableName)
                         .Where(name => name is null || !_read.Contains(name)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                error(name is null ? at : At(name),
                    name is null ? "has a field name that isn't valid Unicode, such as a lone \\uD800"
                        : $"isn't a field of {owner}");
            }
        }

        public JsonElement? Value(string name)
        {
            _read.Add(name);
            var copies = Written(name).ToList();
            if (copies.Count > 1)
            {
                error(At(name), "is written twice; JSON readers disagree on which counts, so neither does");
                return null;
            }

            return copies.Count == 1 ? copies[0] : null;
        }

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

        private bool? WrongBoolean(string name, JsonElement value, string takes)
        {
            error(At(name), $"is {ContentProblem.Written(value)}; it takes {takes}");
            return null;
        }
    }
}
