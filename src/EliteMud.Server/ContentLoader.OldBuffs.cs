using System.Text.Json;
using System.Text.Json.Nodes;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>
/// The content adapter for armor and bless as content wrote them before effects (version 1), when a class of each gave
/// them by its spell number: a duration and a bonus formula each in mechanics, or the class's own numbers. That is one
/// apply_affect with the same numbers and messages, its parts located at the old fields.
/// </summary>
internal static partial class ContentLoader
{
    /// <summary>The fields of mechanics the classes read, which effects replace.</summary>
    private static readonly string[] OldBuffFields =
        ["durationFormula", "armorClassBonusFormula", "hitrollBonusFormula", "savingMagicBonusFormula"];

    /// <summary>What each class gave, by spell number: its duration, its bonuses, and its messages.</summary>
    private static readonly Dictionary<int, OldBuff> OldBuffs = new()
    {
        [1] = new OldBuff(24, [new OldBonus("armor_class", "armorClassBonusFormula", -20)],
            "You feel someone protecting you.", "You feel {less protected^little exposed^less armored}."),
        [3] = new OldBuff(6,
            [new OldBonus("hitroll", "hitrollBonusFormula", 2), new OldBonus("saving_magic", "savingMagicBonusFormula", 5)],
            "You feel righteous.", "You feel less righteous.")
    };

    private sealed record OldBuff(int Duration, OldBonus[] Bonuses, string Recipient, string WearOff);

    private sealed record OldBonus(string Stat, string Field, int Amount);

    /// <summary>Armor or bless written the old way, as one apply_affect; null for any other spell, or none written so.</summary>
    private static IReadOnlyList<SpellEffect>? AdaptOldBuff(int id, SpellMechanics? mechanics)
    {
        if (!OldBuffs.TryGetValue(id, out var buff) || mechanics?.HealingFormula != null)
        {
            return null;
        }

        var modifiers = new JsonArray();
        var from = new Dictionary<string, string> { ["duration"] = "mechanics.durationFormula" };
        foreach (var (bonus, index) in buff.Bonuses.Select((bonus, index) => (bonus, index)))
        {
            modifiers.Add(new JsonObject
            {
                ["stat"] = bonus.Stat, ["modifier"] = Formula(OldFormula(mechanics, bonus.Field), bonus.Amount)
            });
            from[$"modifiers[{index}].modifier"] = $"mechanics.{bonus.Field}";
        }

        KeyValuePair<string, JsonElement> Field(string name, JsonNode value) =>
            KeyValuePair.Create(name, JsonSerializer.SerializeToElement(value));
        return
        [
            new SpellEffect("apply_affect",
            [
                Field("duration", Formula(mechanics?.DurationFormula, buff.Duration)),
                Field("modifiers", modifiers),
                Field("messages", new JsonObject { ["recipient"] = buff.Recipient, ["wearOff"] = buff.WearOff })
            ], "mechanics", Adapted: true, From: from)
        ];
    }

    /// <summary>
    /// A spell whose mechanics still has what the classes read beside effects, or beside a healingFormula on armor or
    /// bless, which was a class too: neither wins.
    /// </summary>
    private static IEnumerable<ContentProblem> OldBuffConflicts(int id, JsonElement? effects, SpellMechanics? mechanics)
    {
        var written = OldBuffFields.Where(field => OldFormula(mechanics, field) != null).ToList();
        if (effects is { ValueKind: not JsonValueKind.Null })
        {
            return written.Select(field => new ContentProblem($"mechanics.{field}",
                $"it has effects and a mechanics.{field}, the old way to write a timed affect; keep one"));
        }

        return OldBuffs.ContainsKey(id) && mechanics?.HealingFormula != null && written.Count > 0
            ?
            [
                new ContentProblem($"mechanics.{written[0]}",
                    $"it has a mechanics.healingFormula and a mechanics.{written[0]}, two ways to write what it does; keep one")
            ]
            : [];
    }

    private static string? OldFormula(SpellMechanics? mechanics, string field) => field switch
    {
        "durationFormula" => mechanics?.DurationFormula,
        "armorClassBonusFormula" => mechanics?.ArmorClassBonusFormula,
        "hitrollBonusFormula" => mechanics?.HitrollBonusFormula,
        "savingMagicBonusFormula" => mechanics?.SavingMagicBonusFormula,
        _ => null
    };

    /// <summary>The formula as written, or the class's number when there is none.</summary>
    private static JsonNode Formula(string? formula, int number) =>
        formula is null ? JsonValue.Create(number) : JsonValue.Create(formula);
}
