using System.Text.Json;
using System.Text.Json.Serialization;

namespace EliteMud.Application.Session;

/// <summary>
/// A saved value that isn't interpreted: any JSON, written back character for character. A <see cref="JsonElement"/>
/// decodes strings when it is written, which fails the whole save for one such as <c>"\ud800"</c>.
/// </summary>
/// <param name="Text">The JSON as it was written</param>
[JsonConverter(typeof(Converter))]
internal readonly record struct RawJson(string Text)
{
    internal sealed class Converter : JsonConverter<RawJson>
    {
        public override bool HandleNull => true;

        public override RawJson Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            new(JsonElement.ParseValue(ref reader).GetRawText());

        public override void Write(Utf8JsonWriter writer, RawJson json, JsonSerializerOptions options) =>
            writer.WriteRawValue(json.Text);
    }
}
