using EliteMud.Game;

namespace EliteMud.Legacy.Import;

internal static class LegacyImportLookup
{
    public static int ParseInt(string token)
    {
        return int.TryParse(token, out var value) ? value : 0;
    }

    public static string ResetMode(int mode) => mode switch
    {
        0 => "ResetNever",
        1 => "ResetWhenEmpty",
        2 => "ResetAlways",
        _ => "ResetAlways"
    };

    public static string DirectionFromIndex(int dir) => dir switch
    {
        0 => "North",
        1 => "East",
        2 => "South",
        3 => "West",
        4 => "Up",
        5 => "Down",
        _ => "North"
    };

    public static string SexFromIndex(int value) => value switch
    {
        1 => "Male",
        2 => "Female",
        _ => "Neutral"
    };

    public static string PositionFromIndex(int value) => value switch
    {
        0 => "Dead",
        1 => "MortallyWounded",
        2 => "Incapacitated",
        3 => "Stunned",
        4 => "Sleeping",
        5 => "Resting",
        6 => "Sitting",
        7 => "Fighting",
        8 => "Standing",
        10 => "Swimming",
        11 => "Diving",
        12 => "Hovering",
        13 => "Flying",
        _ => $"Position_{value}"
    };

    /// <summary>
    /// The blow with that number in a mob's list of attacks, by the names weapons have: legacy's TYPE_PIERCE is our stab,
    /// and TYPE_NOBSPIERCE our pierce. Null for a skill, a spell and 411 (TYPE_AMA), which is no blow of ours.
    /// </summary>
    public static DamageType? BlowFromIndex(int value) => value switch
    {
        400 => DamageType.Hit,
        401 => DamageType.Pound,
        402 => DamageType.Stab,
        403 => DamageType.Slash,
        404 => DamageType.Blast,
        405 => DamageType.Whip,
        406 => DamageType.Pierce,
        407 => DamageType.Claw,
        408 => DamageType.Bite,
        409 => DamageType.Sting,
        410 => DamageType.Crush,
        _ => null
    };

    /// <summary>
    /// The weapon types in a mob's resistance list, after "Weapon" (<see cref="ResistTypeName"/>). Its attacks have the
    /// names of <see cref="BlowFromIndex"/> instead.
    /// </summary>
    private static string AttackTypeFromIndex(int value) => value switch
    {
        400 => "Hit",
        401 => "Bludgeon",
        402 => "Pierce",
        403 => "Slash",
        404 => "Blast",
        405 => "Whip",
        406 => "NoBsPierce",
        407 => "Claw",
        408 => "Bite",
        409 => "Sting",
        410 => "Crush",
        411 => "Ama",
        _ => $"Attack_{value}"
    };

    /// <summary>
    /// A weapon's damage type by its legacy number (value[3]); null for a number legacy has no attack for. Nothing in
    /// legacy tells 0, 1 and 2 apart, nor 4 to 6 or 8 to 10. Only 11 can backstab (act.offensive.c:225).
    /// </summary>
    public static DamageType? DamageTypeFromIndex(int value) => value switch
    {
        0 or 1 or 2 => DamageType.Whip,
        3 => DamageType.Slash,
        4 or 5 or 6 => DamageType.Crush,
        7 => DamageType.Pound,
        8 or 9 or 10 => DamageType.Blast,
        11 => DamageType.Stab,
        12 => DamageType.Pierce,
        _ => null
    };

    /// <summary>
    /// The key an object's legacy A line (APPLY_*, structs.h:193–227) is written under in "modifiers": the stat's key
    /// when the game has the stat, else the apply's own name, which the server loads with a warning.
    /// </summary>
    public static string ModifierFromApply(int value) => value switch
    {
        0 => "none",
        1 => "strength",
        2 => "dexterity",
        3 => "intelligence",
        4 => "wisdom",
        5 => "constitution",
        6 => "charisma",
        7 => "class",
        8 => "level",
        9 => "age",
        10 => "weight",
        11 => "height",
        12 => "max_mana",
        13 => "max_hit",
        14 => "max_movement",
        15 => "gold",
        16 => "experience",
        17 => "armor_class",
        18 => "hitroll",
        19 => "damroll",
        20 => "saving_physical",
        21 => "saving_mental",
        22 => "saving_magic",
        23 => "saving_poison",
        24 => "magic_resistance",
        25 => "jump",
        26 => "steal",
        27 => "sneak",
        28 => "track",
        29 => "archery",
        30 => "throw",
        31 => "swim",
        32 => "dive",
        33 => "bitvector2",
        _ => $"apply_{value}"
    };

    public static string ItemTypeFromIndex(int value) => value switch
    {
        1 => "Light",
        2 => "Scroll",
        3 => "Wand",
        4 => "Staff",
        5 => "Weapon",
        6 => "FireWeapon",
        7 => "Missile",
        8 => "Treasure",
        9 => "Armor",
        10 => "Potion",
        11 => "Worn",
        12 => "Other",
        13 => "Trash",
        14 => "Trap",
        15 => "Container",
        16 => "Note",
        17 => "DrinkContainer",
        18 => "Key",
        19 => "Food",
        20 => "Money",
        21 => "Pen",
        22 => "Boat",
        23 => "Fountain",
        24 => "Bomb",
        25 => "RawFood",
        26 => "Portal",
        27 => "Board",
        _ => $"Item_{value}"
    };

    public static string AntiClassFromIndex(int value) => value switch
    {
        0 => "None",
        _ => value.ToString()
    };

    public static IReadOnlyList<string> ItemWearFlags(int value) => FlagsFromBits(value, ItemWearFlagNames);

    public static IReadOnlyList<string> ItemExtraFlags(int value) => FlagsFromBits(value, ItemExtraFlagNames);

    public static IReadOnlyList<string> ContainerFlags(int value) => FlagsFromBits(value, ContainerFlagNames);

    public static IReadOnlyList<string> PortalFlags(int value) => FlagsFromBits(value, PortalFlagNames);

    public static IReadOnlyList<string> RoomFlags(int value) => FlagsFromBits(value, RoomFlagNames);

    public static IReadOnlyList<string> ExitFlags(int value) => FlagsFromBits(value, ExitFlagNames);

    public static IReadOnlyList<string> MobFlags(int value) => FlagsFromBits(value, MobFlagNames);

    public static IReadOnlyList<string> AffectFlags(int value) => FlagsFromBits(value, AffectFlagNames);

    public static string SectorFromIndex(int value) => value switch
    {
        0 => "Inside",
        1 => "City",
        2 => "Field",
        3 => "Forest",
        4 => "Hills",
        5 => "Mountain",
        6 => "WaterSwim",
        7 => "WaterNoSwim",
        8 => "Underwater",
        9 => "Air",
        10 => "Void",
        11 => "Desert",
        12 => "FoulWaste",
        13 => "FoulMountain",
        14 => "IcyUnderwater",
        15 => "FoulWaterNoSwim",
        _ => $"Sector_{value}"
    };

    public static string MobRaceFromIndex(int value) => value switch
    {
        0 => "Undefined",
        1 => "Humanoid",
        2 => "Undead",
        3 => "Catbeast",
        4 => "Hound",
        5 => "Bearbeast",
        6 => "Bird",
        7 => "Mount",
        8 => "Giant",
        9 => "Dwarf",
        10 => "Illusion",
        11 => "MountFly",
        12 => "Demon",
        13 => "Flybeast",
        14 => "Fire",
        15 => "Water",
        16 => "Earth",
        17 => "Air",
        18 => "Dragon",
        19 => "Insect",
        _ => $"Race_{value}"
    };

    public static string MobClassFromIndex(int value) => value switch
    {
        0 => "Normal",
        1 => "MagicUser",
        2 => "Cleric",
        3 => "Thief",
        4 => "Warrior",
        _ => $"Class_{value}"
    };

    /// <summary>
    /// The skill with that number by the name of its file in content/rules/skills, or null for a number legacy has no
    /// skill for. Two have another name in the game than in legacy's list, which a mob's resistances still use
    /// (<see cref="ResistTypeName"/>).
    /// </summary>
    public static string? SkillFromIndex(int value) => value switch
    {
        317 => "dual-wield",
        328 => "parry",
        >= 300 and <= 387 => SkillNames[value - 300].Replace(".", "").Replace(' ', '-'),
        _ => null
    };

    /// <summary>
    /// The name of a type in a mob's resistance list (legacy spells.h): a spell or skill by its legacy name in
    /// PascalCase ("charm person" is CharmPerson), a weapon type as "Weapon" and its attack name (WeaponPierce, apart
    /// from the skill Pierce), or a save by its affect location (SAVING_PHYSICAL to MAGIC_RESISTANCE). Null for a
    /// number legacy doesn't name.
    /// </summary>
    public static string? ResistTypeName(int type) => type switch
    {
        >= 1 and <= 111 => PascalCase(SpellNames[type - 1]),
        >= 300 and <= 387 => PascalCase(SkillNames[type - 300]),
        >= 400 and <= 411 => "Weapon" + AttackTypeFromIndex(type),
        1000 => "SavingPhysical",
        1001 => "SavingMental",
        1002 => "SavingMagic",
        1003 => "SavingPoison",
        1004 => "MagicResistance",
        _ => null
    };

    private static string PascalCase(string name) =>
        string.Concat(name
            .Split(' ', '-', '.')
            .Where(word => word.Length > 0)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    /// <summary>Legacy spells[] (spellconst.c:17), spell 1 first.</summary>
    private static readonly string[] SpellNames =
    [
        "armor", "teleport", "bless", "blindness", "burning hands", "call lightning", "charm person",
        "chill touch", "clone", "color spray", "control weather", "create food", "create water", "cure blind",
        "cure critic", "cure light", "curse", "detect alignment", "detect invisibility", "detect magic",
        "detect poison", "dispel evil", "earthquake", "enchant weapon", "energy drain", "fireball", "harm", "heal",
        "invisibility", "lightning bolt", "locate object", "magic missile", "poison", "protection from evil",
        "remove curse", "sanctuary", "shocking grasp", "sleep", "strength", "summon", "ventriloquate",
        "word of recall", "remove poison", "sense life", "fly", "infravision", "cat eyes", "arc fire",
        "freeze foes", "word of healing", "levitation", "warstrike", "identify", "animate dead", "fear",
        "fire breath", "gas breath", "frost breath", "acid breath", "lightning breath", "regeneration",
        "flesh restore", "shocking sphere", "flesh anew", "instant wolf", "instant slayer", "vorpal plating",
        "quick fix", "holy water", "mage gauntlets", "mystic shield", "star flare", "spectre touch", "phase door",
        "mystical coat", "death strike", "ice storm", "stone to flesh", "mind jab", "phase blur", "true sight",
        "wind warrior", "wind ogre", "wind dragon", "disrupt illusion", "mind blade", "rimefang", "maelstrom",
        "elemental summoning", "gravity focus", "group heal", "group recall", "improved bless", "phase knife",
        "flame ray", "psychic scream", "project force", "detonate", "phasefire", "drain life", "shadow knife",
        "disintegrate", "dragon breath", "terrorweave", "elemental cannon", "unleash mind", "phantasmal killer",
        "water breathing", "clan recall", "holy wrath", "locate person"
    ];

    /// <summary>Legacy skills[] (constants.c:231), skill 300 (SKILL_START) first.</summary>
    private static readonly string[] SkillNames =
    [
        "stab", "bludgeon", "slash", "chop", "second attack", "cook", "spellcraft", "flay", "swim", "dive",
        "climb", "first aid", "sneak", "hide", "steal", "backstab", "pick lock", "dual weapons", "dodge", "throw",
        "disarm traps", "martial arts", "critical hit", "kick", "bash", "rescue", "third attack", "fourth attack",
        "parrying", "berzerk", "two-handed weapon", "poison blade", "battle tactics", "track", "hunt", "archery",
        "sail", "appraise", "tumble", "blindfight", "disbelieve illusion", "joust", "feign death",
        "riding landbased", "riding airborne", "disarm foe", "fish", "forgery", "stonemasonry", "herbalism",
        "disquise", "jump", "ventriloquism", "intimidate", "animal handling", "set snare", "heroic rescue",
        "taunt", "escape", "scout", "spy", "search", "trip", "unfair fight", "headbang", "extra damage",
        "vitalize mana", "meditate", "trade", "mounted battle", "find path", "navigate", "circle around",
        "pugilism", "vitalize stamina", "pierce", "first to attack", "tail lash", "horn butt", "bite", "kvack fu",
        "mend armor", "repair weapon", "detect traps", "claw", "pounce", "ninjitsu", "adv. martial arts"
    ];

    public static string BitvectorLabel(int value) => $"Bitvector_{value}";

    public static IReadOnlyList<string> FlagsFromBits(int value, IReadOnlyList<string> names)
    {
        var flags = new List<string>();
        for (var i = 0; i < names.Count; i++)
        {
            if ((value & (1 << i)) != 0)
            {
                flags.Add(names[i]);
            }
        }

        return flags;
    }

    private static List<string> RoomFlagNames => new()
    {
        "Dark",
        "Death",
        "NoMob",
        "Indoors",
        "Lawful",
        "Neutral",
        "Chaotic",
        "NoMagic",
        "Tunnel",
        "Private",
        "GodRoom",
        "BfsMark",
        "ZeroMana",
        "Dispell",
        "Silent",
        "InAir",
        "Ocs",
        "PkOk",
        "Arena",
        "Regen",
        "NoTeleport",
        "NoScry",
        "NoFlee",
        "Damage",
        "NoTrack",
        "NoSweep",
        "NoScout",
        "NoSleep",
        "NoSummon",
        "NoQuit",
        "NoDrop"
    };

    private static List<string> ExitFlagNames => new()
    {
        "IsDoor",
        "Closed",
        "Locked",
        "ResetClosed",
        "ResetLocked",
        "PickProof",
        "Trap",
        "Wall",
        "BashProof",
        "MagicProof",
        "PassProof",
        "TrapSet",
        "Secret",
        "Broken"
    };

    private static List<string> MobFlagNames => new()
    {
        "Spec",
        "Sentinel",
        "Scavenger",
        "IsNpc",
        "NiceThief",
        "Aggressive",
        "StayZone",
        "Wimpy",
        "AggressiveEvil",
        "AggressiveGood",
        "AggressiveNeutral",
        "Memory",
        "Helper",
        "Switched",
        "Blinder",
        "Hidden",
        "NoTrack"
    };

    private static List<string> AffectFlagNames => new()
    {
        "Blind",
        "Invisible",
        "DetectAlign",
        "DetectInvis",
        "DetectMagic",
        "SenseLife",
        "Hold",
        "Sanctuary",
        "Group",
        "Curse",
        "Light",
        "Poison",
        "ProtectEvil",
        "Paralysis",
        "Insanity",
        "FlWpn",
        "Sleep",
        "Dodge",
        "Sneak",
        "Hide",
        "Fear",
        "Charm",
        "FeignDeath",
        "Disguise",
        "Infrared",
        "Berzerk",
        "Hover",
        "Fly",
        "BreathWater",
        "Regeneration",
        "Chaos"
    };

    // Wear flags mapping from legacy .obj files (builder's guide)
    // Letter 'a' = bit 0, 'b' = bit 1, etc.
    // See: docs/builders_guide/obj_over.html (Wear Flags section)
    private static List<string> ItemWearFlagNames => new()
    {
        "Take",           // a = bit 0
        "Finger",         // b = bit 1
        "Neck",           // c = bit 2
        "Body",           // d = bit 3
        "Head",           // e = bit 4
        "Legs",           // f = bit 5
        "Feet",           // g = bit 6
        "Hands",          // h = bit 7
        "Arms",           // i = bit 8
        "Shield",         // j = bit 9
        "About",          // k = bit 10
        "Waist",          // l = bit 11
        "Wrist",          // m = bit 12
        "Wield",          // n = bit 13
        "Hold",           // o = bit 14
        "Throw",          // p = bit 15 (not implemented in legacy)
        "WieldTwoHanded"  // q = bit 16
    };

    private static List<string> ItemExtraFlagNames => new()
    {
        "Glow",
        "Hum",
        "Dark",
        "Lock",
        "Evil",
        "Invisible",
        "Magic",
        "NoDrop",
        "Bless",
        "AntiGood",
        "AntiEvil",
        "AntiNeutral",
        "NoRent",
        "NoDonate",
        "NoInvis",
        "Hidden",
        "Broken",
        "Chaotic",
        "Arena",
        "Donated",
        "Flame",
        "NoLocate",
        "NoBreak",
        "NoRemove",
        "Quest",
        "NoSweep",
        "Killer"
    };

    private static List<string> ContainerFlagNames => new()
    {
        "Closeable",
        "PickProof",
        "Closed",
        "Locked",
        "Trap"
    };

    private static List<string> PortalFlagNames => new()
    {
        "Closed",
        "Locked",
        "Random",
        "Effect"
    };
}
