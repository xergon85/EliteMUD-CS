using System.Text.Json;

namespace EliteMud.Application.World.Validation;

/// <summary>A field that should be a text, as the content has it.</summary>
internal static class WrittenText
{
    /// <summary>The text, or null when the field is something else.</summary>
    public static string? Of(JsonElement written)
    {
        try
        {
            return written.ValueKind == JsonValueKind.String ? written.GetString() : null;
        }
        catch (InvalidOperationException) // not valid Unicode, such as "\uD800"
        {
            return null;
        }
    }
}
