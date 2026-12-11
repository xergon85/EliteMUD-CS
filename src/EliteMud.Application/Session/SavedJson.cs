using System.Text.Json;
using EliteMud.Data.Entities;

namespace EliteMud.Application.Session;

/// <summary>
/// Reads one character's saved JSON fields. What can't be read loads as nothing, and is reported: every warning goes
/// through <see cref="Warn"/>, the one place to swap for a real logger.
/// </summary>
internal sealed class SavedJson(Character character, TextWriter log)
{
    /// <summary>The field as <typeparamref name="T"/>; null if it is empty, or can't be read.</summary>
    /// <param name="instead">What loads instead, for the warning</param>
    public T? Read<T>(string? json, string field, string instead = "none") where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json);
        }
        catch (JsonException error)
        {
            Warn($"{field} can't be read ({error.Message}); loaded as {instead}");
            return null;
        }
    }

    public void Warn(string problem) =>
        log.WriteLine($"[Load] Character {character.CharacterId} '{character.Name}': {problem}");
}
