using System.Collections.Generic;
using System.Text.Json.Serialization;
using EliteMud.Game;

namespace EliteMud.Legacy.Import;

internal sealed class RoomsFile
{
    public RoomsFile(List<RoomContent> rooms)
    {
        this.rooms = rooms;
    }

    public List<RoomContent> rooms { get; }
}

internal sealed record RoomContent(
    int Id,
    string Name,
    string Description,
    int ZoneId,
    string Sector,
    IReadOnlyList<string> Flags,
    IReadOnlyList<ExitContent> Exits,
    IReadOnlyList<ExtraDescriptionContent> ExtraDescriptions,
    string? SpecialProc,
    IReadOnlyList<RoomProgramContent> RoomPrograms,
    bool CrashRoom,
    string SourceFile);

internal sealed record RoomProgramContent(
    string Type,
    string Arguments,
    string Commands);

internal sealed record ExitContent(
    string Direction,
    int TargetId,
    string Description,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> ExitFlags,
    int? KeyId);

internal sealed record ExtraDescriptionContent(IReadOnlyList<string> Keywords, string Description);

internal sealed class ZonesFile
{
    public ZonesFile(List<ZoneContent> zones)
    {
        this.zones = zones;
    }

    public List<ZoneContent> zones { get; }
}

internal sealed record ZoneContent(
    int Id,
    string Name,
    int TopRoomId,
    int Lifespan,
    string ResetMode,
    IReadOnlyList<ZoneResetCommandContent> ResetCommands,
    bool Active,
    string SourceFile);

internal sealed record ZoneResetCommandContent(
    string Command,
    int IfFlag,
    int Arg1,
    int Arg2,
    int? Arg3,
    string? Comment);

internal sealed class MobsFile
{
    public MobsFile(List<MobContent> mobs)
    {
        this.mobs = mobs;
    }

    public List<MobContent> mobs { get; }
}

internal sealed class MobContent
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ShortDescription { get; set; } = string.Empty;
    public string LongDescription { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Level { get; set; }
    public string Race { get; set; } = string.Empty;
    public string Class { get; set; } = string.Empty;
    public IReadOnlyList<string> Flags { get; set; } = new List<string>();
    public IReadOnlyList<string> Affects { get; set; } = new List<string>();
    public int Alignment { get; set; }

    // What the legacy file doesn't say is null and not written, and then comes from the mob's level when it is loaded
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StatContent? Stats { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MobResourceContent? Resources { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MobCombatContent? Combat { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<MobAttackContent>? Attacks { get; set; }

    /// <summary>What the mob knows besides its class's skills, by name: a percent, or "Level", "Level2" or "Level3".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, object>? Skills { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MobSavesContent? Saves { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<MobResistContent>? Resists { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Gold { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Experience { get; set; }

    public string DefaultPosition { get; set; } = "Standing";
    public string Sex { get; set; } = "Neutral";
    public string? ActionScript { get; set; }
    public string? SpecialProc { get; set; }
    public List<string> Programs { get; set; } = new();
}

internal sealed record StatContent(
    int Strength,
    int Dexterity,
    int Intelligence,
    int Wisdom,
    int Constitution,
    int Charisma);

internal sealed record MobResourceContent(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HitDice, int Mana, int Move);

internal sealed record MobCombatContent(int Armor, int Hitroll, int Damroll);

/// <summary>The saves an R line gives; one it leaves at -1 is not written, so it stays at legacy's default.</summary>
internal sealed record MobSavesContent(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Physical = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Mental = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Magic = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Poison = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MagicResistance = null);

/// <param name="Percent">A number from -100 to 100, or "Level", "Level2" or "Level3".</param>
internal sealed record MobResistContent(string Type, object Percent);

/// <param name="Skill">A skill by its name; it has neither type, damage type nor dice</param>
/// <param name="Type">A blow by its name, or a spell as "Attack_" and its legacy number</param>
/// <param name="DamageType">Only for a spell: legacy's fight never reads a blow's</param>
internal sealed record MobAttackContent(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Skill,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DamageType,
    int Chance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DamageDice);

internal sealed class ObjectsFile
{
    public ObjectsFile(List<ObjectContent> objects)
    {
        this.objects = objects;
    }

    public List<ObjectContent> objects { get; }
}

internal sealed class ObjectContent
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string ShortDescription { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string ActionDescription { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public int Level { get; init; }
    public string AntiClass { get; init; } = string.Empty;
    public IReadOnlyList<string> ExtraFlags { get; init; } = new List<string>();
    public IReadOnlyList<string> WearFlags { get; init; } = new List<string>();
    public IReadOnlyList<int> Values { get; init; } = new List<int>();
    public ObjectDetails? Details { get; init; }
    public int Weight { get; init; }
    public int Cost { get; init; }
    public int CostPerDay { get; init; }
    public IReadOnlyList<ExtraDescriptionContent> ExtraDescriptions { get; init; } = new List<ExtraDescriptionContent>();
    [JsonPropertyName("modifiers")]
    public IReadOnlyList<ObjectModifierContent> Modifiers { get; init; } = new List<ObjectModifierContent>();
    public IReadOnlyList<string> Bitvectors { get; init; } = new List<string>();
    public string? SpecialProc { get; init; }
}

/// <summary>An object's bonus to a stat, named by the stat's key (docs/content-schema.md).</summary>
internal sealed record ObjectModifierContent(
    [property: JsonPropertyName("stat")] string Stat,
    [property: JsonPropertyName("modifier")] int Modifier);
