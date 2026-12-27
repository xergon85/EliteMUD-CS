using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>One line of a mob's attacks as the content has it; a field that isn't there is Undefined.</summary>
public readonly record struct WrittenAttack(
    JsonElement Type, JsonElement Chance, JsonElement DamageDice, JsonElement DamageType, JsonElement Skill = default);

/// <summary>
/// Reads one line of a mob's attacks, once, when the mob is loaded: a blow by the same names as a weapon's damage type,
/// or a spell by its legacy number ("Attack_28"). A skill is a mistake here: it goes in the mob's triggers
/// (<see cref="MobTriggerBinder"/>). The first mistake in a line is an error at its field and the line is left out, so the
/// rest of the mob still loads.
/// </summary>
public static partial class MobAttackBinder
{
    public const string UnknownAttack = "Unknown mob attack";
    public const string MalformedAttack = "Malformed mob attack";

    /// <param name="location">The file, mob and line, such as "..., Attacks[1]"</param>
    /// <returns>The attack, or null when the line can't be used</returns>
    public static MobAttack? Bind(
        string location, WrittenAttack written, SkillNames skills, ICollection<ContentFinding> findings)
    {
        if (written.Skill.ValueKind != JsonValueKind.Undefined)
        {
            var slug = WrittenText.Of(written.Skill);
            var known = slug is not null && skills.TryFind(slug, out _);
            return Mistake(MalformedAttack, "Skill",
                $"{WrittenText.Shown(written.Skill)}: {UseTriggers(known ? slug : null)}" +
                (slug is null || known ? "" : skills.Suggestion(slug)));
        }

        if (written.Type.ValueKind == JsonValueKind.Undefined)
        {
            return Mistake(UnknownAttack, "Type", "the attack has no type");
        }

        var name = WrittenText.Of(written.Type);
        var blow = name is null ? null : DamageType.Find(name);
        var number = name is null ? null : NumberIn(name);
        if (blow is null && number is null or >= FirstSkill)
        {
            return Mistake(UnknownAttack, "Type", $"{WrittenText.Shown(written.Type)} is not an attack{Instead()}");
        }

        if (written.Chance.ValueKind != JsonValueKind.Number || !written.Chance.TryGetInt32(out var chance) || chance < 0)
        {
            return Mistake(
                MalformedAttack, "Chance", $"{WrittenText.Shown(written.Chance)} is not a chance, such as 100");
        }

        if (blow is not null)
        {
            // A number without quotes means the same as with them, as for hit dice
            var text = TextOrNumber(written.DamageDice);
            return text is not null && Dice.Parse(text) is { } dice
                ? new MobAttack.Blow(chance, blow, dice)
                : Mistake(MalformedAttack, "DamageDice",
                    $"{WrittenText.Shown(written.DamageDice)} is not dice, such as \"6d20+30\"");
        }

        // A spell's numbers aren't always dice, so nothing here judges them
        int? damageType =
            written.DamageType.ValueKind == JsonValueKind.Number && written.DamageType.TryGetInt32(out var kind)
                ? kind
                : null;
        return new MobAttack.CastSpell(
            chance, new SpellId(number.GetValueOrDefault()),
            new MobAttack.SpellNumbers(damageType, TextOrNumber(written.DamageDice)));

        // A number isn't a name, not even one legacy had
        string Instead() =>
            number is { } legacy ? $"; {UseTriggers(skills.NameOf(new SkillId(legacy)))}"
            : name is null ? ""
            : ClosestName.Suggestion(name, DamageType.All.Select(known => known.Name));

        MobAttack? Mistake(string category, string field, string message)
        {
            findings.Add(new ContentFinding(ContentSeverity.Error, category, $"{location}.{field}", message));
            return null;
        }
    }

    private static string UseTriggers(string? skill) =>
        $"a skill goes in the mob's Triggers, such as \"Triggers\": {{ \"{skill ?? "bash"}\": 12 }}";

    /// <summary>Legacy numbers spells from 1, skills from 300 and blows from 400 (spells.h).</summary>
    private const int FirstSkill = 300;

    private const int FirstBlow = 400;

    /// <summary>
    /// The number in "Attack_28", a spell's or one a skill had in legacy; null when it is no such name, or the number is
    /// neither's.
    /// </summary>
    private static int? NumberIn(string name) =>
        SkillOrSpell().Match(name) is { Success: true } match
        && int.TryParse(match.Groups["number"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        && number is > 0 and < FirstBlow
            ? number
            : null;

    private static string? TextOrNumber(JsonElement written) =>
        written.ValueKind == JsonValueKind.Number ? written.GetRawText() : WrittenText.Of(written);

    [GeneratedRegex(@"\AAttack_(?<number>[0-9]+)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SkillOrSpell();
}
