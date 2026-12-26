using System.Text.Json;
using System.Text.Json.Serialization;
using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>
/// Reads a weapon's damage type as written, so a wrong one is a finding at its field and not a zone file that fails to
/// load. Its name is bound by the <see cref="DamageTypeBinder"/>; a new damage type needs nothing here.
/// </summary>
internal static partial class ContentLoader
{
    /// <summary>The item's details, with the damage type its weapon names, or a hit when it names none.</summary>
    private static ObjectDetails? ReadDetails(ObjectContent obj, string source, List<ContentFinding> findings)
    {
        var details = obj.ParsedDetails;
        if (details?.Weapon is null && obj.Type is not ("Weapon" or "FireWeapon"))
        {
            return details;
        }

        var type = DamageTypeBinder.Bind(
            $"{source}, object {obj.Id} ({obj.ShortDescription}), Details.Weapon.DamageType",
            Field(Field(obj.Details, "Weapon"), "DamageType"),
            findings);
        return details?.Weapon is { } weapon
            ? details with { Weapon = weapon with { DamageType = type } }
            : details;
    }

    /// <summary>
    /// A field as written, found as the serializer finds it: in any case, and the last one if it is there twice.
    /// Undefined when it isn't there.
    /// </summary>
    private static JsonElement Field(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object
            ? parent.EnumerateObject()
                .LastOrDefault(property => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value
            : default;

    /// <summary>
    /// Leaves a damage type out while the details are read, whatever is written there: <see cref="ReadDetails"/> fills
    /// it in, and has somewhere to report a mistake.
    /// </summary>
    private sealed class DamageTypeLeftOut : JsonConverter<DamageType>
    {
        public override DamageType? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            reader.Skip();
            return null;
        }

        public override void Write(Utf8JsonWriter writer, DamageType value, JsonSerializerOptions options) =>
            throw new NotSupportedException("The server reads content and doesn't write it.");
    }
}
