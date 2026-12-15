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
    private static List<ItemModifier> ReadModifiers(ObjectContent obj, IReadOnlyCollection<string> wearFlags,
        string source, ItemModifierBinder binder, List<ContentFinding> findings)
    {
        var item = $"{source}, object {obj.Id} ({obj.ShortDescription})";
        var modifiers = new List<ItemModifier>();
        if (obj.Modifiers is not null)
        {
            if (obj.Affects is { Count: > 0 })
            {
                ItemModifierBinder.Mixed(item, "modifiers", "Affects", findings);
            }

            for (var index = 0; index < obj.Modifiers.Count; index++)
            {
                var field = $"{item}, modifiers[{index}]";
                if (obj.Modifiers[index] is not { Stat: { } stat } entry)
                {
                    ItemModifierBinder.Incomplete(field, "\"stat\"", findings);
                }
                else if (entry.Modifier is not { } amount)
                {
                    ItemModifierBinder.Incomplete(field, "\"modifier\"", findings);
                }
                else
                {
                    Bind(field, stat, stat, amount);
                }
            }
        }
        else if (obj.Affects is not null)
        {
            for (var index = 0; index < obj.Affects.Count; index++)
            {
                var location = obj.Affects[index]?.Location ?? "";
                var key = location.ToLowerInvariant();
                Bind($"{item}, Affects[{index}]", location, OldSpellings.GetValueOrDefault(key, key),
                    obj.Affects[index]?.Modifier ?? 0);
            }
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
}
