using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EliteMud.Application.Session;

/// <summary>
/// How well a skill is known, as a save holds it: a whole number from 0, however large, so that one that is too large
/// can be corrected without losing the rest of the field. Anything else can't be read.
/// </summary>
/// <param name="Text">The number as it was written</param>
[JsonConverter(typeof(Converter))]
internal readonly record struct SavedSkillPercent(string Text)
{
    /// <summary>The number, or the most a byte holds if it is larger; <c>AbilityStore</c> applies the limit of 100.</summary>
    public byte Value =>
        byte.TryParse(Text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : byte.MaxValue;

    internal sealed class Converter : JsonConverter<SavedSkillPercent>
    {
        public override SavedSkillPercent Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var text = JsonElement.ParseValue(ref reader).GetRawText();
            // Without a message, the serializer says what couldn't be read and where
            return text.All(char.IsAsciiDigit) ? new SavedSkillPercent(text) : throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, SavedSkillPercent percent, JsonSerializerOptions options) =>
            writer.WriteRawValue(percent.Text);
    }
}
