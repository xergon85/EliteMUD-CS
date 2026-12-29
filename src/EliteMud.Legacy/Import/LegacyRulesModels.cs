using System.Text.Json;
using System.Text.Json.Serialization;

namespace EliteMud.Legacy.Import;

// Output of LegacyRulesImporter: one JSON file per class, race, XP curve and level-up profile.

/// <param name="Training">JSON as it stands in the class file before the import; left out when null.</param>
internal sealed record ClassRulesContent(
    string Id,
    string Name,
    string Abbreviation,
    int LegacyNumber,
    string MenuKey,
    string XpCurve,
    string LevelUpProfile,
    IReadOnlyList<string> PrimeStats,
    bool StrengthBonus,
    int Thac0LevelDivisor,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: JsonConverter(typeof(JsonAsWritten))]
    string? Training,
    IReadOnlyList<TitleContent> Titles);

/// <summary>Writes text that is JSON already as it is, its line breaks and indentation included.</summary>
internal sealed class JsonAsWritten : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException("Only written.");

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteRawValue(value, skipInputValidation: true);
}

internal sealed record TitleContent(string Male, string Female);

internal sealed record RaceRulesContent(
    string Id,
    string Name,
    string TitleName,
    int LegacyNumber,
    string Availability,
    string? AvailabilityNote,
    string? MenuKey,
    StatBlockContent StatMax,
    StartingPointsContent Start,
    IReadOnlyList<string> AllowedClasses,
    AveragesContent Averages);

internal sealed record StatBlockContent(int Str, int Int, int Wis, int Dex, int Con, int Cha);

internal sealed record StartingPointsContent(int Hp, int Mana, int Move);

internal sealed record AveragesContent(int Age, int HeightInches, int WeightPounds);

/// <param name="Thresholds">XP needed to gain each level, index 0 = level 1, up to level 109.</param>
/// <param name="LegacyRows">The legacy titles[][] XP column (one row per 3 levels) the thresholds are generated from.</param>
internal sealed record XpCurveContent(
    string Id,
    IReadOnlyList<string> Classes,
    IReadOnlyList<int> Thresholds,
    IReadOnlyList<int> LegacyRows);

internal sealed record LevelUpProfileContent(
    string Id,
    IReadOnlyList<string> Classes,
    string HpGain,
    string ManaGain,
    string MoveGain,
    string Source);
