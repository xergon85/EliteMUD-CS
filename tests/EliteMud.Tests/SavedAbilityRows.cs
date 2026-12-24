using System.Globalization;
using EliteMud.Data.Entities;

namespace EliteMud.Tests;

/// <summary>Gives a saved character ability rows, and shows the ones it has as a line to compare.</summary>
internal static class SavedAbilityRows
{
    public static Character WithSkill(
        this Character character, int number, byte proficiency, DateTime? improvedAt = null) =>
        With(character, CharacterAbility.Skill, number, proficiency, improvedAt);

    public static Character WithSpell(
        this Character character, int number, byte proficiency, DateTime? improvedAt = null) =>
        With(character, CharacterAbility.Spell, number, proficiency, improvedAt);

    /// <summary>
    /// Every row, by kind and number, to the second: <c>skill 333 75% 2026-01-23 12:34:56, spell 32 60%</c>.
    /// </summary>
    public static string AbilityRows(this Character character) => string.Join(", ", character.Abilities
        .OrderBy(row => row.Kind, StringComparer.Ordinal).ThenBy(row => row.Number)
        .Select(row => string.Create(CultureInfo.InvariantCulture, $"{row.Kind} {row.Number} {row.Proficiency}%") +
                       row.ImprovedAt?.ToString(" yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));

    private static Character With(
        Character character, string kind, int number, byte proficiency, DateTime? improvedAt)
    {
        character.Abilities.Add(new CharacterAbility
        {
            CharacterId = character.CharacterId, Kind = kind, Number = number, Proficiency = proficiency,
            ImprovedAt = improvedAt
        });
        return character;
    }
}
