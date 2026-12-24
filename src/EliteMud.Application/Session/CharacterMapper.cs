using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using EliteMud.Application.Affects;
using EliteMud.Application.Progression;
using EliteMud.Application.World;
using EliteMud.Data.Entities;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Session;

/// <summary>
/// Maps between Character database entities and PlayerState runtime models.
/// </summary>
public static class CharacterMapper
{
    /// <summary>
    /// Converts a Character entity from the database into a PlayerState for runtime use.
    /// </summary>
    /// <param name="character">The character entity from database</param>
    /// <param name="connectionId">The connection ID for this session</param>
    /// <param name="worldState">The world state to create object instances</param>
    /// <param name="affectDefinitions">What saved affects are restored from</param>
    /// <param name="log">Where warnings about saved data that can't be read go</param>
    /// <returns>A PlayerState ready for gameplay</returns>
    public static PlayerState ToPlayerState(
        Character character, int connectionId, IWorldState worldState, AffectDefinitions affectDefinitions,
        ILogger log)
    {
        ArgumentNullException.ThrowIfNull(character);

        // Convert Sex string to byte (0 = neutral, 1 = male, 2 = female)
        byte sexValue = character.Sex?.ToLowerInvariant() switch
        {
            "male" => 1,
            "female" => 2,
            _ => 0
        };

        // Validate and fix room ID if needed
        // Legacy: interpreter.c:2071-2088 validates load room and falls back to start rooms
        int validatedRoomId = character.RoomId;
        if (validatedRoomId < 0 || !worldState.World.Rooms.ContainsKey(validatedRoomId))
        {
            // If saved room is invalid (NOWHERE/-1 or doesn't exist), use mortal start room
            validatedRoomId = CharacterStart.StartRoom;
        }

        // Create PlayerState with mapped values
        var player = new PlayerState(
            id: connectionId,
            name: character.Name,
            roomId: validatedRoomId,
            level: (byte)character.Level,
            characterClass: character.CharacterClass,
            race: character.Race,
            sex: sexValue
        )
        {
            Title = character.Title,
            Description = character.Description,
            
            // Stats
            Strength = (sbyte)character.Strength,
            Intelligence = (sbyte)character.Intelligence,
            Wisdom = (sbyte)character.Wisdom,
            Dexterity = (sbyte)character.Dexterity,
            Constitution = (sbyte)character.Constitution,
            Charisma = (sbyte)character.Charisma,
            
            // Vitals
            HitPoints = (short)character.HitPoints,
            MaxHitPoints = (short)character.MaxHitPoints,
            Mana = (short)character.Mana,
            MaxMana = (short)character.MaxMana,
            Movement = (short)character.Movement,
            MaxMovement = (short)character.MaxMovement,
            
            // Combat
            ArmorClass = (short)character.ArmorClass,
            Hitroll = (sbyte)character.Hitroll,
            Damroll = (sbyte)character.Damroll,
            Alignment = character.Alignment,
            WimpyLevel = (short)character.WimpyLevel,
            
            // Position & Regeneration
            // Entering the game you stand, whatever was saved (legacy reset_char, db.c): a fight isn't saved, so a
            // saved fighting position would come back with no opponent
            Position = Position.Standing,
            GainCount = character.GainCount,
            
            // Resources
            Gold = character.Gold,
            BankGold = character.BankGold,
            Experience = character.Experience
        };

        var saved = new SavedJson(character, log);

        LoadSkills<SavedSkillPercent>(saved, character.Skills, nameof(character.Skills),
            (skill, percent) =>
            {
                player.SetProficiency(skill, percent.Value);
                if (player.GetProficiency(skill) != percent.Value)
                {
                    saved.Warn($"{nameof(character.Skills)} has skill {skill.Value} at {percent.Text}; " +
                               $"loaded as {player.GetProficiency(skill)}");
                }
            });
        LoadSkills<DateTime>(saved, character.LastSkillgainTimes, nameof(character.LastSkillgainTimes),
            (skill, time) => player.Abilities.SetImprovedAt(skill, time));
        LoadByNumber<SpellId, byte>(saved, character.Spells, nameof(character.Spells), "spell", ReadSpell,
            (spell, percent) =>
            {
                player.SetProficiency(spell, percent);
                if (player.GetProficiency(spell) != percent)
                {
                    saved.Warn($"{nameof(character.Spells)} has spell {spell.Value} at {percent}; " +
                               $"loaded as {player.GetProficiency(spell)}");
                }
            });
        LoadByNumber<SpellId, DateTime>(saved, character.LastSpellgainTimes, nameof(character.LastSpellgainTimes),
            "spell", ReadSpell, (spell, time) => player.Abilities.SetImprovedAt(spell, time));

        // Only affects that haven't worn off yet (0 hours is the last), restored from their definitions
        var (affects, keptAffects) = SavedAffects.Load(character.Affects, affectDefinitions, saved.Warn);
        affects.ForEach(player.AddAffect);
        player.KeptAffects = keptAffects;

        foreach (var alias in saved.Read<List<Alias?>>(character.Aliases, nameof(character.Aliases)) ?? [])
        {
            if (alias is not { Name: not null, Text: not null })
            {
                saved.Warn($"{nameof(character.Aliases)} has an alias without a name or text; skipped");
            }
            else if (player.Aliases.Set(alias.Name, alias.Text) is { } why)
            {
                saved.Warn($"{nameof(character.Aliases)} has '{alias.Name}': {why}; skipped");
            }
        }

        foreach (var itemDto in
                 saved.Read<List<InventoryItemDto>>(character.InventoryJson, nameof(character.InventoryJson)) ?? [])
        {
            var objectInstance = LoadInventoryItemRecursive(itemDto, worldState);
            if (objectInstance != null)
            {
                player.AddToInventory(objectInstance);
            }
        }

        // Load equipment items
        foreach (var eqItem in character.Equipment)
        {
            // Parse slot name back to enum, then to int
            if (Enum.TryParse<EquipmentSlot>(eqItem.Slot, out var slotEnum))
            {
                ObjectInstance? objectInstance = null;
                
                // Try to load from ItemData JSON first (includes container contents and state)
                var itemDto = saved.Read<InventoryItemDto>(eqItem.ItemData, $"Equipment {eqItem.Slot}", "new");
                if (itemDto != null)
                {
                    objectInstance = LoadInventoryItemRecursive(itemDto, worldState);
                }
                
                // Fallback: Create fresh instance from definition (for old data or JSON errors)
                if (objectInstance == null)
                {
                    objectInstance = worldState.CreateObjectInstance(eqItem.ObjectDefinitionId);
                }
                
                if (objectInstance != null)
                {
                    player.Equip(objectInstance, slotEnum);
                }
            }
        }

        return player;
    }

    /// <summary>
    /// Updates a Character entity with the current state from PlayerState.
    /// This is used for saving character state back to the database.
    /// </summary>
    /// <param name="character">The character entity to update</param>
    /// <param name="playerState">The current player state</param>
    public static void UpdateCharacterFromPlayerState(Character character, PlayerState playerState)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(playerState);

        // Don't update Name (immutable after creation)
        character.Title = playerState.Title;
        character.Description = playerState.Description;
        
        // Convert Sex byte back to string
        character.Sex = playerState.Sex switch
        {
            1 => "Male",
            2 => "Female",
            _ => "Neutral"
        };

        character.Race = playerState.Race;
        character.CharacterClass = playerState.CharacterClass;
        character.Level = playerState.Level;
        character.Experience = playerState.Experience;

        // Stats
        character.Strength = playerState.Strength;
        character.Intelligence = playerState.Intelligence;
        character.Wisdom = playerState.Wisdom;
        character.Dexterity = playerState.Dexterity;
        character.Constitution = playerState.Constitution;
        character.Charisma = playerState.Charisma;

        // Vitals
        character.HitPoints = playerState.HitPoints;
        character.MaxHitPoints = playerState.MaxHitPoints;
        character.Mana = playerState.Mana;
        character.MaxMana = playerState.MaxMana;
        character.Movement = playerState.Movement;
        character.MaxMovement = playerState.MaxMovement;

        // Combat
        character.ArmorClass = playerState.ArmorClass;
        character.Hitroll = playerState.Hitroll;
        character.Damroll = playerState.Damroll;
        character.Alignment = playerState.Alignment;
        character.WimpyLevel = playerState.WimpyLevel;

        // Position & Regeneration
        character.Position = playerState.Position.ToString();
        character.GainCount = playerState.GainCount;

        var (skills, spells) = ByKind(playerState.Abilities.Proficiencies);
        var (skillTimes, spellTimes) = ByKind(playerState.Abilities.ImprovedAt);
        character.Skills = SaveByNumber(skills,
            ReadableEntries(character.Skills, SkillEntries<SavedSkillPercent>), ReadSkill, Number);
        character.LastSkillgainTimes = SaveByNumber(skillTimes,
            ReadableEntries(character.LastSkillgainTimes, SkillEntries<DateTime>), ReadSkill, Number);
        character.Spells = SaveByNumber(spells,
            ReadableEntries(character.Spells, SpellEntries<byte>), ReadSpell, Number);
        character.LastSpellgainTimes = SaveByNumber(spellTimes,
            ReadableEntries(character.LastSpellgainTimes, SpellEntries<DateTime>), ReadSpell, Number);

        character.Affects = SavedAffects.Save(playerState.Affects, playerState.KeptAffects);

        character.Aliases = playerState.Aliases.All.Count > 0
            ? JsonSerializer.Serialize(playerState.Aliases.All)
            : null;

        // Location & Resources
        character.RoomId = playerState.RoomId;
        character.Gold = playerState.Gold;
        character.BankGold = playerState.BankGold;

        // Update last played
        character.LastPlayed = DateTime.UtcNow;

        // Update inventory - serialize to JSON
        var inventoryItems = new List<InventoryItemDto>();
        foreach (var objectInstance in playerState.Inventory)
        {
            inventoryItems.Add(SaveInventoryItemRecursive(objectInstance));
        }
        character.InventoryJson = inventoryItems.Count > 0 
            ? JsonSerializer.Serialize(inventoryItems) 
            : null;

        // Update equipment
        // Clear existing equipment and rebuild from current state
        character.Equipment.Clear();
        foreach (var (slot, objectInstance) in playerState.Equipment)
        {
            // Serialize item data (including container contents and state)
            var itemDto = SaveInventoryItemRecursive(objectInstance);
            var itemData = JsonSerializer.Serialize(itemDto);
            
            character.Equipment.Add(new CharacterEquipmentItem
            {
                CharacterId = character.CharacterId,
                Slot = slot.ToString(),
                ObjectDefinitionId = objectInstance.Definition.Id,
                ItemData = itemData
            });
        }
    }

    /// <summary>
    /// Loads a field of skills. What isn't one the game knows is reported, whatever its value, and
    /// <see cref="SaveByNumber"/> writes it back.
    /// </summary>
    private static void LoadSkills<TValue>(SavedJson saved, string? json, string field, Action<SkillId, TValue> set)
    {
        foreach (var (key, value) in saved.Read(json, field, SkillEntries<TValue>) ?? [])
        {
            if (ReadSkill(key) is { } skill)
            {
                set(skill, JsonSerializer.Deserialize<TValue>(value.Text)!);
            }
            else
            {
                saved.Warn($"{field} has no skill '{key}'; kept as it was");
            }
        }
    }

    /// <summary>
    /// A field of skills, entry by entry. Which keys are skills is settled first: only their values have to be
    /// <typeparamref name="TValue"/>, or the field can't be read. The entries are in the order they were written; a key
    /// written twice is one entry, with its last value and where that was written, so that the last skill key wins.
    /// </summary>
    private static List<KeyValuePair<string, RawJson>>? SkillEntries<TValue>(string json)
    {
        var lastValues = JsonSerializer.Deserialize<Dictionary<string, RawJson>>(json);
        if (lastValues is null)
        {
            return null;
        }

        // The dictionary has a key written twice where it was first written, and only its last value
        var keys = new List<string>();
        foreach (var written in JsonSerializer.Deserialize<JsonElement>(json).EnumerateObject())
        {
            keys.Add(written.Name);
            if (ReadSkill(written.Name) is null)
            {
                continue;
            }

            try
            {
                written.Value.Deserialize<TValue>();
            }
            catch (JsonException error)
            {
                throw new JsonException($"$.{written.Name}: {error.Message}", error);
            }
        }

        keys.Reverse();
        var entries = keys.Distinct().Select(key => KeyValuePair.Create(key, lastValues[key])).ToList();
        entries.Reverse();
        return entries;
    }

    /// <summary>
    /// Loads a field of spells. What isn't one the game knows is reported, and <see cref="SaveByNumber"/>
    /// writes it back.
    /// </summary>
    private static void LoadByNumber<TKey, TValue>(SavedJson saved, string? json, string field, string what,
        Func<string, TKey?> read, Action<TKey, TValue> set) where TKey : struct
    {
        foreach (var (key, value) in saved.Read<Dictionary<string, TValue>>(json, field) ?? [])
        {
            if (read(key) is { } known)
            {
                set(known, value);
            }
            else
            {
                saved.Warn($"{field} has no {what} '{key}'; kept as it was");
            }
        }
    }

    /// <summary>The save has a field for skills and one for spells. Each keeps the order the character has them in.</summary>
    private static (Dictionary<SkillId, TValue> Skills, Dictionary<SpellId, TValue> Spells) ByKind<TValue>(
        IReadOnlyDictionary<AbilityId, TValue> abilities)
    {
        var skills = new Dictionary<SkillId, TValue>();
        var spells = new Dictionary<SpellId, TValue>();
        foreach (var (ability, value) in abilities)
        {
            switch (ability)
            {
                case SkillId skill:
                    skills.Add(skill, value);
                    break;
                case SpellId spell:
                    spells.Add(spell, value);
                    break;
            }
        }

        return (skills, spells);
    }

    /// <summary>
    /// The known skills or spells by their number, and what the stored field holds that isn't one the game knows, as it
    /// was. Null if there is nothing.
    /// </summary>
    private static string? SaveByNumber<TKey, TValue, TKept>(
        IReadOnlyDictionary<TKey, TValue> known, IEnumerable<KeyValuePair<string, TKept>> stored,
        Func<string, TKey?> read, Func<TKey, string> number) where TKey : struct where TKept : struct
    {
        var saved = known.ToDictionary(
            entry => number(entry.Key), entry => (object)JsonSerializer.SerializeToElement(entry.Value));
        foreach (var (key, value) in stored)
        {
            if (read(key) is null)
            {
                saved.Add(key, value);
            }
        }

        return saved.Count > 0 ? JsonSerializer.Serialize(saved, KeepsTheText) : null;
    }

    /// <summary>Writes what was kept without escaping more than JSON needs, so that a date such as
    /// <c>2025-12-24T18:00:00+01:00</c> isn't written back as <c>2025-12-24T18:00:00\u002B01:00</c>.</summary>
    private static readonly JsonSerializerOptions KeepsTheText =
        new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The stored field's entries as they are, if loading could read it; none if it couldn't.</summary>
    private static IEnumerable<KeyValuePair<string, TKept>> ReadableEntries<TKept>(
        string? stored, Func<string, IEnumerable<KeyValuePair<string, TKept>>?> entries)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return [];
        }

        try
        {
            return entries(stored) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>A field of spells, entry by entry. Every value has to be <typeparamref name="TValue"/>.</summary>
    private static Dictionary<string, JsonElement>? SpellEntries<TValue>(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, TValue>>(json) is null
            ? null
            : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);

    /// <summary>The names skills were saved under before they were saved by number.</summary>
    private static readonly Dictionary<string, SkillId> SkillsByOldName = new()
    {
        ["SecondAttack"] = new(304),
        ["Backstab"] = new(315),
        ["DualWield"] = new(317),
        ["Dodge"] = new(318),
        ["Kick"] = new(323),
        ["Bash"] = new(324),
        ["Rescue"] = new(325),
        ["ThirdAttack"] = new(326),
        ["FourthAttack"] = new(327),
        ["Parry"] = new(328),
        ["Track"] = new(333),
        ["Tumble"] = new(338),
    };

    /// <summary>
    /// The skill saved under its number, or under its name in saves from before skills were saved by number. A number is
    /// the skill's whether or not the content defines it; whether it can be used is the game's to say.
    /// </summary>
    private static SkillId? ReadSkill(string key)
    {
        if (ReadNumber(key) is { } number)
        {
            return new SkillId(number);
        }

        return SkillsByOldName.TryGetValue(key, out var skill) ? skill : null;
    }

    /// <summary>
    /// The spell saved under its number, or under its name in saves from before spells were saved by number. A number is
    /// the spell's whether or not the content defines it.
    /// </summary>
    private static SpellId? ReadSpell(string key)
    {
        if (ReadNumber(key) is { } number)
        {
            return new SpellId(number);
        }

        return SpellsByOldName.TryGetValue(key, out var spell) ? spell : null;
    }

    /// <summary>The positive number a save writes as this key. Not 0, and not 016: nothing is saved under those.</summary>
    private static int? ReadNumber(string key) =>
        int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        && number > 0 && number.ToString(CultureInfo.InvariantCulture) == key
            ? number
            : null;

    /// <summary>
    /// The names spells were saved under before they were saved by number. Cure critic used to be called cure serious
    /// wounds.
    /// </summary>
    private static readonly Dictionary<string, SpellId> SpellsByOldName = new()
    {
        ["Armor"] = new(1),
        ["Bless"] = new(3),
        ["BurningHands"] = new(5),
        ["CureCritic"] = new(15),
        ["CureSeriousWounds"] = new(15),
        ["CureLightWounds"] = new(16),
        ["LightningBolt"] = new(30),
        ["MagicMissile"] = new(32)
    };

    private static string Number(SkillId skill) => skill.Value.ToString(CultureInfo.InvariantCulture);

    private static string Number(SpellId spell) => spell.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Recursively loads an inventory item and its container contents from JSON.
    /// </summary>
    private static ObjectInstance? LoadInventoryItemRecursive(InventoryItemDto itemDto, IWorldState worldState)
    {
        var objectInstance = worldState.CreateObjectInstance(itemDto.ObjectDefinitionId);
        if (objectInstance == null) return null;
        
        // Restore state
        if (itemDto.State != null)
        {
            objectInstance.IsClosed = itemDto.State.IsClosed;
            objectInstance.IsLocked = itemDto.State.IsLocked;
        }
        
        // Recursively load contents
        foreach (var contentDto in itemDto.Contents)
        {
            var contentInstance = LoadInventoryItemRecursive(contentDto, worldState);
            if (contentInstance != null)
            {
                objectInstance.AddItem(contentInstance);
            }
        }
        
        return objectInstance;
    }

    /// <summary>
    /// Recursively saves an inventory item and its container contents to DTO for JSON serialization.
    /// </summary>
    private static InventoryItemDto SaveInventoryItemRecursive(ObjectInstance objectInstance)
    {
        ObjectStateDto? state = null;
        if (objectInstance.Definition.Details?.Container != null)
        {
            state = new ObjectStateDto
            {
                IsClosed = objectInstance.IsClosed,
                IsLocked = objectInstance.IsLocked
            };
        }
        
        var contents = new List<InventoryItemDto>();
        foreach (var contentItem in objectInstance.Contents)
        {
            contents.Add(SaveInventoryItemRecursive(contentItem));
        }
        
        return new InventoryItemDto
        {
            ObjectDefinitionId = objectInstance.Definition.Id,
            Quantity = 1,
            State = state,
            Contents = contents
        };
    }
}

/// <summary>
/// DTO for serializing/deserializing ObjectInstance runtime state to JSON.
/// Used for persisting container state (IsClosed, IsLocked).
/// </summary>
public sealed record ObjectStateDto
{
    public bool IsClosed { get; init; }
    public bool IsLocked { get; init; }
}

/// <summary>
/// DTO for serializing/deserializing inventory items to JSON.
/// Represents a tree structure with nested containers.
/// </summary>
public sealed record InventoryItemDto
{
    public int ObjectDefinitionId { get; init; }
    public int Quantity { get; init; } = 1;
    public ObjectStateDto? State { get; init; }
    public List<InventoryItemDto> Contents { get; init; } = new();
}
