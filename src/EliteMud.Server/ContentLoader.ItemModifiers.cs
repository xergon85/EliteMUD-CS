using System.Text.Json;
using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>
/// The content adapter for an item's bonuses (docs/content-schema.md). New content lists them as "modifiers", each
/// naming a stat by its key; the zone files of the legacy import list them as "Affects", each naming a location in the
/// spellings below. Both are bound to stats by the <see cref="ItemModifierBinder"/>; a new stat needs nothing here.
/// </summary>
internal static partial class ContentLoader
{
    private const string NoBonus = "none";

    /// <summary>The spellings of the old "Affects" list that aren't a stat's key, by the key they stand for.</summary>
    private static readonly Dictionary<string, string> OldSpellings = new()
    {
        ["str"] = "strength",
        ["dex"] = "dexterity",
        ["int"] = "intelligence",
        ["wis"] = "wisdom",
        ["con"] = "constitution",
        ["cha"] = "charisma",
        ["armor"] = "armor_class", // legacy APPLY_AC: flat, without the slot factor of the armor rating
        ["ac"] = "armor_class",
        ["armorclass"] = "armor_class",
        ["savingphysical"] = "saving_physical",
        ["savingmental"] = "saving_mental",
        ["savingmagic"] = "saving_magic",
        ["savingpoison"] = "saving_poison",
        ["magicresistance"] = "magic_resistance",
        ["hit"] = "max_hit",
        ["hp"] = "max_hit",
        ["maxhit"] = "max_hit",
        ["mana"] = "max_mana",
        ["maxmana"] = "max_mana",
        ["move"] = "max_movement",
        ["movement"] = "max_movement",
        ["maxmovement"] = "max_movement"
    };

    /// <summary>
    /// Legacy APPLY_* bonuses with no stat in this game (structs.h:193–227), as the legacy import names them: they load
    /// with a warning and do nothing, as before. Legacy age moves the birth time (handler.c:148); none is no bonus.
    /// </summary>
    private static readonly HashSet<string> Inactive =
    [
        NoBonus, "class", "level", "age", "weight", "height", "gold", "experience", "jump", "steal", "sneak", "track",
        "archery", "throw", "swim", "dive", "bitvector2"
    ];

    /// <summary>
    /// An item's bonuses: its "modifiers", or else its old "Affects" (both is an error, and only "modifiers" count),
    /// then what its armor and weapon details give. What can't be bound is skipped with a finding at its field.
    /// </summary>
    /// <param name="wearFlags">Where the item is worn, as the loader reads it, for the armor rating's slot factor</param>
    private static List<IStatModifier> ReadModifiers(ObjectContent obj, IReadOnlyCollection<string> wearFlags,
        string source, ItemModifierBinder binder, List<ContentFinding> findings)
    {
        var item = $"{source}, object {obj.Id} ({obj.ShortDescription})";
        var modifiers = new List<IStatModifier>();
        // A list that is written counts, even as null or not a list: then it is an error, and the other isn't read
        if (obj.Modifiers.ValueKind != JsonValueKind.Undefined)
        {
            // An empty old list beside the new one is allowed: the legacy import wrote one for every item
            if (obj.Affects.ValueKind != JsonValueKind.Undefined
                && !(obj.Affects.ValueKind == JsonValueKind.Array && obj.Affects.GetArrayLength() == 0))
            {
                ItemModifierBinder.Mixed(item, "modifiers", "Affects", findings);
            }

            ReadList(obj.Modifiers, "modifiers", "stat", "modifier", stat => stat);
        }
        else if (obj.Affects.ValueKind != JsonValueKind.Undefined)
        {
            ReadList(obj.Affects, "Affects", "Location", "Modifier",
                location => OldSpellings.GetValueOrDefault(location.ToLowerInvariant(), location.ToLowerInvariant()));
        }

        // Legacy armor pieces count their rating times their slot's factor (apply_ac, handler.c:818): the body 3,
        // the head and legs 2, all others 1, here from the wear flags. Lower armor class is better.
        if (obj.Details?.Armor is { ArmorClass: not 0 } armor)
        {
            var factor = wearFlags.Contains("Body", StringComparer.OrdinalIgnoreCase) ? 3
                : wearFlags.Contains("Head", StringComparer.OrdinalIgnoreCase) ? 2
                : wearFlags.Contains("Legs", StringComparer.OrdinalIgnoreCase) ? 2
                : 1;
            Bind($"{item}, Details.Armor.ArmorClass", "armor rating", "armor_class", -(armor.ArmorClass * factor));
        }

        if (obj.Details?.Armor is { HitPoints: not 0 } armorHitPoints)
        {
            Bind($"{item}, Details.Armor.HitPoints", "hit points", "max_hit", armorHitPoints.HitPoints);
        }

        if (obj.Details?.Weapon is { HitPoints: not 0 } weapon)
        {
            Bind($"{item}, Details.Weapon.HitPoints", "hit points", "max_hit", weapon.HitPoints);
        }

        return modifiers;

        // Each bonus of a list needs its stat and its amount; an amount of 0 written out is a bonus of 0
        void ReadList(JsonElement list, string name, string statName, string amountName, Func<string, string> key)
        {
            var entries = List(list, $"{item}, {name}", findings);
            for (var index = 0; index < entries.Count; index++)
            {
                var field = $"{item}, {name}[{index}]";
                if (Entry(entries[index], field, statName, amountName, findings) is not var (stat, amount))
                {
                    continue;
                }

                if (stat is null)
                {
                    ItemModifierBinder.Incomplete(field, $"\"{statName}\"", findings);
                }
                else if (amount is null)
                {
                    ItemModifierBinder.Incomplete(field, $"\"{amountName}\"", findings);
                }
                else
                {
                    Bind(field, stat, key(stat), amount.Value);
                }
            }
        }

        void Bind(string location, string written, string key, int amount)
        {
            if (key == NoBonus && amount == 0)
            {
                return;
            }

            // A stat the catalog has counts, even under a legacy name such as age
            if (Inactive.Contains(key) && !binder.Lists(key))
            {
                ItemModifierBinder.Inactive(location, written, amount, findings);
            }
            else if (binder.Bind(location, written, key, amount, findings) is { } modifier)
            {
                modifiers.Add(modifier);
            }
        }
    }

    /// <summary>
    /// The entries of a list of bonuses; none, with an error at the list, when it isn't a JSON array (such as one bonus
    /// written without its brackets).
    /// </summary>
    private static IReadOnlyList<JsonElement> List(JsonElement list, string field, List<ContentFinding> findings)
    {
        if (list.ValueKind == JsonValueKind.Array)
        {
            return [.. list.EnumerateArray()];
        }

        ItemModifierBinder.Malformed(field, $"is {list.GetRawText()}, not a list", findings);
        return [];
    }

    /// <summary>
    /// One bonus as written: its stat (or location) and amount, each null when missing; or nothing, with an error at its
    /// field, when the entry or one of the two is of the wrong JSON type. Nothing is converted: "3" is not 3.
    /// </summary>
    private static (string? Stat, int? Amount)? Entry(JsonElement entry, string field, string statName,
        string amountName, List<ContentFinding> findings)
    {
        if (entry.ValueKind == JsonValueKind.Null)
        {
            return (null, null);
        }

        if (entry.ValueKind != JsonValueKind.Object)
        {
            ItemModifierBinder.Malformed(field, $"is {entry.GetRawText()}, not a bonus", findings);
            return null;
        }

        string? stat = null;
        int? amount = null;
        foreach (var property in entry.EnumerateObject())
        {
            var value = property.Value;
            if (property.Name.Equals(statName, StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.String)
                {
                    stat = value.GetString();
                }
                else if (value.ValueKind != JsonValueKind.Null)
                {
                    ItemModifierBinder.Malformed(field, $"\"{statName}\" is {value.GetRawText()}, not a name", findings);
                    return null;
                }
            }
            else if (property.Name.Equals(amountName, StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
                {
                    amount = number;
                }
                else if (value.ValueKind != JsonValueKind.Null)
                {
                    ItemModifierBinder.Malformed(field, $"\"{amountName}\" is {value.GetRawText()}, not a whole number",
                        findings);
                    return null;
                }
            }
        }

        return (stat, amount);
    }
}
