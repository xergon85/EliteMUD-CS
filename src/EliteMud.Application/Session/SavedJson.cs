using System.Text.Json;
using EliteMud.Data.Entities;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Session;

/// <summary>
/// Reads one character's saved JSON fields. What can't be read loads as nothing, and is reported with the text it
/// held, which the next save writes over: every warning goes through <see cref="Warn"/>.
/// </summary>
internal sealed class SavedJson(Character character, ILogger log)
{
    /// <summary>The field as <typeparamref name="T"/>; null if it is empty, or can't be read.</summary>
    /// <param name="instead">What loads instead, for the warning</param>
    public T? Read<T>(string? json, string field, string instead = "none") where T : class =>
        Read(json, field, text => JsonSerializer.Deserialize<T>(text), instead);

    /// <summary>The field as <paramref name="parse"/> reads it; null if it is empty, or can't be read.</summary>
    /// <param name="parse">Throws a <see cref="JsonException"/> for what can't be read</param>
    /// <param name="instead">What loads instead, for the warning</param>
    public T? Read<T>(string? json, string field, Func<string, T?> parse, string instead = "none") where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return parse(json);
        }
        catch (JsonException error)
        {
            Warn($"{field} can't be read ({error.Message}); loaded as {instead}; it held: {json}");
            return null;
        }
    }

    public void Warn(string problem) =>
        log.LogWarning(
            "[Load] Character {CharacterId} '{CharacterName}': {Problem}", character.CharacterId, character.Name, problem);
}
