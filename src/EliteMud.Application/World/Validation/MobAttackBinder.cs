using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>One line of a mob's attacks as the content has it; a field that isn't there is Undefined.</summary>
public readonly record struct WrittenAttack(
    JsonElement Type, JsonElement Chance, JsonElement DamageDice, JsonElement DamageType);

/// <summary>
/// Reads one line of a mob's attacks, once, when the mob is loaded: a blow by the same names as a weapon's damage type,
/// or a skill or a spell by its legacy number ("Attack_372"). The first mistake in a line is an error at its field and
/// the line is left out, so the rest of the mob still loads.
/// </summary>
public static partial class MobAttackBinder
{
    public const string UnknownAttack = "Unknown mob attack";
    public const string MalformedAttack = "Malformed mob attack";

    /// <param name="location">The file, mob and line, such as "..., Attacks[1]"</param>
    /// <returns>The attack, or null when the line can't be used</returns>
    public static MobAttack? Bind(string location, WrittenAttack written, ICollection<ContentFinding> findings)
    {
        if (written.Type.ValueKind == JsonValueKind.Undefined)
        {
            return Mistake(UnknownAttack, "Type", "the attack has no type");
        }

        var name = WrittenText.Of(written.Type);
        var blow = name is null ? null : DamageType.Find(name);
        var number = name is null ? null : NumberIn(name);
        if (blow is null && number is null)
        {
            // A number isn't a name, not even one legacy had
            var suggestion = name is null
                ? ""
                : ClosestName.Suggestion(name, DamageType.All.Select(known => known.Name));
            return Mistake(UnknownAttack, "Type", $"{Shown(written.Type)} is not an attack{suggestion}");
        }

        if (written.Chance.ValueKind != JsonValueKind.Number
            || !written.Chance.TryGetInt32(out var chance)
            || chance < 0)
        {
            return Mistake(MalformedAttack, "Chance", $"{Shown(written.Chance)} is not a chance, such as 100");
        }

        if (blow is not null)
        {
            // A number without quotes means the same as with them, as for hit dice
            var text = TextOrNumber(written.DamageDice);
            return text is not null && Dice.Parse(text) is { } dice
                ? new MobAttack.Blow(chance, blow, dice)
                : Mistake(MalformedAttack, "DamageDice", $"{Shown(written.DamageDice)} is not dice, such as \"6d20+30\"");
        }

        // A skill's and a spell's numbers aren't always dice, so nothing here judges them
        var id = number.GetValueOrDefault();
        if (id >= FirstSkill)
        {
            return new MobAttack.UseSkill(chance, new SkillId(id));
        }

        int? damageType =
            written.DamageType.ValueKind == JsonValueKind.Number && written.DamageType.TryGetInt32(out var kind)
                ? kind
                : null;
        return new MobAttack.CastSpell(
            chance, new SpellId(id), new MobAttack.SpellNumbers(damageType, TextOrNumber(written.DamageDice)));

        MobAttack? Mistake(string category, string field, string message)
        {
            findings.Add(new ContentFinding(ContentSeverity.Error, category, $"{location}.{field}", message));
            return null;
        }
    }

    /// <summary>Legacy numbers spells from 1, skills from 300 and blows from 400 (spells.h).</summary>
    private const int FirstSkill = 300;

    private const int FirstBlow = 400;

    /// <summary>The skill or spell in "Attack_372"; null when it is no such name, or the number is neither's.</summary>
    private static int? NumberIn(string name) =>
        SkillOrSpell().Match(name) is { Success: true } match
        && int.TryParse(match.Groups["number"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        && number is > 0 and < FirstBlow
            ? number
            : null;

    private static string? TextOrNumber(JsonElement written) =>
        written.ValueKind == JsonValueKind.Number ? written.GetRawText() : WrittenText.Of(written);

    /// <summary>What was written, as a message shows it.</summary>
    private static string Shown(JsonElement written) =>
        written.ValueKind == JsonValueKind.Undefined ? "nothing"
        : WrittenText.Of(written) is { } text ? $"'{text}'"
        : written.GetRawText();

    [GeneratedRegex(@"\AAttack_(?<number>[0-9]+)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SkillOrSpell();
}
