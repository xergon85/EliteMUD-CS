namespace EliteMud.Game;

public enum Direction
{
    North,
    East,
    South,
    West,
    Up,
    Down
}

public sealed record ExitDefinition(
    Direction Direction, 
    int TargetRoomId,
    string? Description = null,
    IReadOnlyList<string>? Keywords = null,
    IReadOnlyList<string>? ExitFlags = null,
    int? KeyId = null)
{
    /// <summary>The keywords in one line, as in legacy; empty without any.</summary>
    public string KeywordLine => string.Join(' ', Keywords ?? []);

    /// <summary>
    /// What to call it: the letters the keywords start with, or null without keywords.
    /// Legacy: fname() in handler.c:55
    /// </summary>
    public string? Name =>
        KeywordLine is { Length: > 0 } keywords ? string.Concat(keywords.TakeWhile(char.IsAsciiLetter)) : null;

    /// <summary>
    /// Check if this exit is a door.
    /// Legacy: EX_ISDOOR flag
    /// </summary>
    public bool IsDoor => ExitFlags?.Contains("IsDoor", StringComparer.OrdinalIgnoreCase) ?? false;
    
    /// <summary>
    /// Check if this door is initially closed (defined in content).
    /// Legacy: EX_CLOSED flag
    /// Note: Runtime state is tracked separately in WorldState.
    /// </summary>
    public bool InitiallyClosed => ExitFlags?.Contains("Closed", StringComparer.OrdinalIgnoreCase) ?? false;
    
    /// <summary>
    /// Check if this door is initially locked (defined in content).
    /// Legacy: EX_LOCKED flag
    /// Note: Runtime state is tracked separately in WorldState.
    /// </summary>
    public bool InitiallyLocked => ExitFlags?.Contains("Locked", StringComparer.OrdinalIgnoreCase) ?? false;
    
    /// <summary>
    /// Check if this door is pickproof (cannot be picked).
    /// Legacy: EX_PICKPROOF flag
    /// </summary>
    public bool Pickproof => ExitFlags?.Contains("Pickproof", StringComparer.OrdinalIgnoreCase) ?? false;
    
    /// <summary>
    /// Check if this door is bashproof (cannot be bashed open).
    /// Legacy: EX_BASHPROOF flag
    /// </summary>
    public bool Bashproof => ExitFlags?.Contains("Bashproof", StringComparer.OrdinalIgnoreCase) ?? false;
}

public sealed record RoomDefinition(
    int Id, 
    string Name, 
    string Description, 
    IReadOnlyList<ExitDefinition> Exits, 
    RoomFlags Flags = RoomFlags.None, 
    int? ZoneId = null)
{
    // Clean string properties on construction
    public string Name { get; init; } = TextCleaner.Clean(Name);
    public string Description { get; init; } = TextCleaner.CleanMultiline(Description);
}

public sealed record ScriptDefinition(string Id, string Hook, string Body, int? RoomId);

/// <summary>
/// One timed affect on a character: what is active (its <see cref="Source"/>), the typed bonuses it grants and one
/// remaining duration they share. A character has at most one affect per source (<see cref="AffectList"/>). Its bonuses
/// and messages come from the source's definition, both when it is given and when a saved one is restored; a save holds
/// only what it takes to rebuild it.
/// </summary>
public sealed class Affect
{
    /// <summary>What is active, such as spell 3 (bless): one affect per source on a character.</summary>
    public required AffectSource Source { get; init; }

    /// <summary>Its name, as affects and stat show it, such as "Bless".</summary>
    public required string Name { get; init; }

    /// <summary>What it adds to stats, all for as long as it lasts.</summary>
    public IReadOnlyList<IStatModifier> Modifiers { get; init; } = [];

    /// <summary>
    /// Duration remaining in MUD hours (75 seconds each).
    /// Decremented each game hour while it is 1 or more; 0 is the last hour (<see cref="AffectList.Tick"/>).
    /// </summary>
    public required int DurationHours { get; set; }

    /// <summary>The level it was given at, which its bonuses may depend on; null when an old save didn't say.</summary>
    public int? InvocationLevel { get; init; }

    /// <summary>What last gave it, such as a cast of bless or a potion; null when an old save didn't say.</summary>
    public AffectOrigin? Origin { get; init; }

    /// <summary>
    /// Bonuses an old save held whose amount depends on a level it didn't hold: kept as saved, until the affect ends or
    /// is given again. Also in <see cref="Modifiers"/>.
    /// </summary>
    public IReadOnlyList<IStatModifier> SavedAmounts { get; init; } = [];

    /// <summary>The legacy affected_by flag it sets (AFF_*), such as "sanctuary"; null if it only changes stats.</summary>
    public string? Flag { get; init; }

    /// <summary>
    /// Message shown to the character when this affect wears off.
    /// Example: "You feel less protected."
    /// </summary>
    public string? WearOffMessage { get; init; }
}

/// <summary>What an affect is, by a stable id of its kind: spell 1 is armor.</summary>
public readonly record struct AffectSource(string Kind, int Id)
{
    public static AffectSource Spell(SpellId spell) => new("spell", spell.Value);

    public override string ToString() => $"{Kind} {Id}";
}

/// <summary>
/// What last gave an affect, for debugging and telemetry: a cast of a spell, or an object such as a potion. Not part of
/// what makes it the same affect.
/// </summary>
public readonly record struct AffectOrigin(string Kind, int Id)
{
    public static AffectOrigin Cast(SpellId spell) => new("cast", spell.Value);

    public override string ToString() => $"{Kind} {Id}";
}

/// <summary>
/// A player's saved affects that the game can't use now, kept as they were saved so the next save writes them back
/// once: entries it can't read or whose source it doesn't know (in the format they were saved in), and a whole field it
/// couldn't read. None of them grants anything or counts down. An entry of an affect that has been on since is
/// retired: kept as it was for repair by hand, but never restored, so it can't bring back an affect that ended.
/// </summary>
public sealed record KeptAffects(
    IReadOnlyList<KeptAffect> Entries, IReadOnlyList<KeptAffect> OldEntries, string? Unreadable)
{
    /// <summary>Retired entries, in the format they were saved in.</summary>
    public IReadOnlyList<string> RetiredEntries { get; init; } = [];

    /// <summary>Retired old rows.</summary>
    public IReadOnlyList<string> RetiredOldEntries { get; init; } = [];

    public bool IsEmpty => Entries.Count == 0 && OldEntries.Count == 0 && Unreadable is null
                           && RetiredEntries.Count == 0 && RetiredOldEntries.Count == 0;

    /// <summary>With the entries of that source retired: an affect of it is on, and whenever it ends, it has ended.</summary>
    public KeptAffects Retire(AffectSource source) => this with
    {
        Entries = [.. Entries.Where(entry => entry.Source != source)],
        OldEntries = [.. OldEntries.Where(entry => entry.Source != source)],
        RetiredEntries = [.. RetiredEntries, .. Entries.Where(entry => entry.Source == source).Select(entry => entry.Raw)],
        RetiredOldEntries =
        [
            .. RetiredOldEntries, .. OldEntries.Where(entry => entry.Source == source).Select(entry => entry.Raw)
        ]
    };
}

/// <summary>A saved entry kept as it was, and its source when it could be read.</summary>
public sealed record KeptAffect(string Raw, AffectSource? Source = null);

public sealed record StatBlock(
    int Strength,
    int Dexterity,
    int Intelligence,
    int Wisdom,
    int Constitution,
    int Charisma);

/// <summary>
/// Represents a mob's natural attack (claws, bite, etc.)
/// Legacy: ch->mob_specials.attacks[] array
/// </summary>
public sealed record MobAttack(
    string Type,
    int DamageType,
    int Chance,
    int DamageDiceCount,
    int DamageDiceSides,
    int DamageBonus);

/// <summary>
/// Represents a mob's base combat stats (before equipment)
/// Legacy: ch->points.armor, ch->points.hitroll, ch->points.damroll
/// </summary>
public sealed record MobCombat(
    int Hitroll,
    int Damroll);

/// <summary>
/// A mob's own saves and magic resistance (legacy specials2.resistances), each a percent chance, set by the R line of
/// its legacy file (db.c:1688). One it doesn't give stays at legacy's default: level / 2, magic resistance 0.
/// </summary>
public sealed record MobSaves(
    int? Physical = null,
    int? Mental = null,
    int? Magic = null,
    int? Poison = null,
    int? MagicResistance = null);

/// <summary>
/// One entry of a mob's resistance list (legacy mob_specials.resists, db.c:1644): a spell, skill or weapon type, named
/// as in docs/content-schema.md, and how much of it the mob resists.
/// </summary>
public sealed record MobResist(string Type, ResistPercent Percent);

/// <summary>
/// A percent from -100 to 100, or the mob's level once, twice or three times (legacy LVL, LVL2, LVL3; to_percentage,
/// utility.c:74).
/// </summary>
public abstract record ResistPercent
{
    private ResistPercent()
    {
    }

    public sealed record Fixed(int Percent) : ResistPercent;

    public sealed record TimesLevel(int Times) : ResistPercent;
}

public sealed record MobDefinition(
    int Id,
    string Name,
    string ShortDescription,
    string LongDescription,
    string Description,
    int Level,
    string Race,
    string Class,
    IReadOnlyList<string> Flags,
    StatBlock Stats,
    IReadOnlyList<string> Skills,
    int ArmorClass,
    int MaxHitPoints,
    int Alignment,
    IReadOnlyList<MobAttack> Attacks,
    MobCombat? Combat,
    int? Hometown = null,
    int Experience = 0,
    MobSaves? Saves = null,
    IReadOnlyList<MobResist>? Resists = null)
{
    public IReadOnlyList<MobResist> Resists { get; init; } = Resists ?? Array.Empty<MobResist>();

    // Clean string properties on construction
    public string Name { get; init; } = TextCleaner.Clean(Name);
    public string ShortDescription { get; init; } = TextCleaner.Clean(ShortDescription);
    public string LongDescription { get; init; } = TextCleaner.Clean(LongDescription);
    public string Description { get; init; } = TextCleaner.CleanMultiline(Description);
    public string Race { get; init; } = TextCleaner.Clean(Race);
    public string Class { get; init; } = TextCleaner.Clean(Class);
    
    /// <summary>
    /// Parses legacy string flags into MobFlags enum.
    /// Examples: "SENTINEL", "AGGRESSIVE", "MEMORY"
    /// </summary>
    public MobFlags ParsedFlags { get; init; } = ParseFlags(Flags);
    
    private static MobFlags ParseFlags(IReadOnlyList<string> flags)
    {
        var result = MobFlags.None;
        
        foreach (var flag in flags)
        {
            var normalized = flag.ToUpperInvariant().Replace("MOB_", "").Replace(" ", "");
            
            result |= normalized switch
            {
                "SENTINEL" => MobFlags.Sentinel,
                "SCAVENGER" => MobFlags.Scavenger,
                "AGGRESSIVE" => MobFlags.Aggressive,
                "STAYZONE" or "STAY_ZONE" => MobFlags.StayZone,
                "WIMPY" => MobFlags.Wimpy,
                "AGGRESSIVEEVIL" or "AGGRESSIVE_EVIL" => MobFlags.AggressiveEvil,
                "AGGRESSIVEGOOD" or "AGGRESSIVE_GOOD" => MobFlags.AggressiveGood,
                "AGGRESSIVENEUTRAL" or "AGGRESSIVE_NEUTRAL" => MobFlags.AggressiveNeutral,
                "MEMORY" => MobFlags.Memory,
                "HELPER" => MobFlags.Helper,
                _ => MobFlags.None
            };
        }
        
        return result;
    }
}

/// <summary>
/// An amount added to one stat, such as +2 hitroll from a sword or −9 armor class from body armor. Game knows no
/// stat, so it holds modifiers only through this interface; the stat is in the type of the one implementation,
/// EliteMud.Application's <c>StatModifier&lt;T&gt;</c>, which only a modifiable stat can be. Items carry them, bound when
/// the item is loaded, and active affects carry them the same way.
/// </summary>
public interface IStatModifier
{
    int Amount { get; }
}

public sealed record ObjectDefinition(
    int Id,
    string Name,
    string ShortDescription,
    string LongDescription,
    string Description,
    string Type,
    IReadOnlyList<string> WearSlots,
    IReadOnlyList<string> Flags,
    ObjectDetails? Details,
    IReadOnlyList<int> Values,
    int Weight,
    int Cost,
    IReadOnlyList<IStatModifier> Modifiers)
{
    // Clean string properties on construction
    public string Name { get; init; } = TextCleaner.Clean(Name);
    public string ShortDescription { get; init; } = TextCleaner.Clean(ShortDescription);
    public string LongDescription { get; init; } = TextCleaner.Clean(LongDescription);
    public string Description { get; init; } = TextCleaner.CleanMultiline(Description);
    public string Type { get; init; } = TextCleaner.Clean(Type);
}

public sealed record RoomRange(int Min, int Max);

public sealed record ZoneResetDefinition(
    string Type,
    int? ObjectId,
    int? MobId,
    int? RoomId,
    int? MaxExisting,
    int? SpawnChance,
    int? EquipSlot,
    int? ContainerId,
    int? DoorDirection,
    int? DoorState,
    bool IfFlag,
    int? PortalDestination = null,
    int? PortalFlags = null,
    int? PortalKeyId = null,
    int? ExitCount = null);

public sealed record ZoneDefinition(
    int Id,
    string Name,
    RoomRange RoomRange,
    string ResetMode,
    IReadOnlyList<ZoneResetDefinition> ResetCommands);

public sealed class PlayerState : ICombatant
{
    private readonly List<ObjectInstance> _inventory = new();
    private readonly Dictionary<EquipmentSlot, ObjectInstance> _equipment = new();
    private readonly Dictionary<SkillType, byte> _skills = new(); // skill -> proficiency (0-100)
    private readonly Dictionary<SkillType, DateTime> _lastSkillgainTime = new(); // skill -> last improvement time
    private readonly Dictionary<SpellId, byte> _spells = new(); // spell -> proficiency (0-100)
    private readonly Dictionary<SpellId, DateTime> _lastSpellgainTime = new(); // spell -> last improvement time
    private readonly AffectList _affects = new();

    public PlayerState(
        int id,
        string name,
        int roomId,
        byte level = 1,
        string characterClass = "warrior",
        string race = "human",
        byte sex = 0)
    {
        Id = id;
        Name = name;
        RoomId = roomId;
        Level = level;
        CharacterClass = characterClass;
        Race = race;
        Sex = sex;
        
        // Initialize with default starting values
        // These match legacy starting character defaults
        Strength = 16;
        StrengthAdd = 0;
        Intelligence = 16;
        Wisdom = 16;
        Dexterity = 16;
        Constitution = 16;
        Charisma = 16;
        
        MaxHitPoints = 20;
        HitPoints = 20;
        MaxMana = 100;
        Mana = 100;
        MaxMovement = 100;
        Movement = 100;
        
        ArmorClass = 100; // Legacy: -100 to 100 (higher is worse)
        Gold = 0;
        BankGold = 0;
        Experience = 0;
        
        Hitroll = 0;
        Damroll = 0;
        
        Alignment = 0; // Neutral
    }

    // ===== Identity =====
    public int Id { get; }
    public string Name { get; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public byte Sex { get; set; } // 0 = neutral, 1 = male, 2 = female

    // ===== Location =====
    /// <summary>The player's room; only <c>WorldPopulation</c> moves them (#79).</summary>
    public int RoomId { get; internal set; }

    // ===== Class & Level =====
    public string CharacterClass { get; set; }
    public string Race { get; set; }
    public byte Level { get; set; }
    public int Experience { get; set; }

    /// <summary>
    /// Set when the character should be saved soon, e.g. after a level-up (legacy PLR_SAVECHR / save_char).
    /// The game loop saves and clears it.
    /// </summary>
    public bool SaveRequested { get; set; }

    // ===== Core Abilities (Stats) =====
    public sbyte Strength { get; set; }
    public sbyte StrengthAdd { get; set; } // 0-100 if Strength == 18
    public sbyte Intelligence { get; set; }
    public sbyte Wisdom { get; set; }
    public sbyte Dexterity { get; set; }
    public sbyte Constitution { get; set; }
    public sbyte Charisma { get; set; }

    // ===== Vitals (Hit/Mana/Movement) =====
    public short HitPoints { get; set; }
    public short MaxHitPoints { get; set; }
    public short Mana { get; set; }
    public short MaxMana { get; set; }
    public short Movement { get; set; }
    public short MaxMovement { get; set; }

    // ===== Combat Stats =====
    public short ArmorClass { get; set; } // -100 to 100 (higher = worse)
    public sbyte Hitroll { get; set; }    // Bonus to hit
    public sbyte Damroll { get; set; }     // Bonus to damage
    public int Alignment { get; set; }     // -1000 (evil) to +1000 (good)

    // ===== Resources =====
    public int Gold { get; set; }
    public int BankGold { get; set; }

    // ===== Combat State =====
    /// <summary>Who this character is fighting, or null (legacy ch->specials.fighting).</summary>
    public ICombatant? Fighting { get; set; }
    
    /// <summary>
    /// Position of the character (standing, fighting, sleeping, etc.)
    /// Legacy: GET_POS(ch) - POS_DEAD=0, POS_MORTALLYW=1, POS_INCAP=2, POS_STUNNED=3,
    ///         POS_SLEEPING=4, POS_RESTING=5, POS_SITTING=6, POS_FIGHTING=7, POS_STANDING=8
    /// </summary>
    public Position Position { get; set; } = Position.Standing;
    
    /// <summary>
    /// Accumulator for position-based regeneration.
    /// Incremented each tick based on position (sleeping +4, resting +3, sitting +2, standing +1).
    /// Used in regen formulas and reset to 0 after each regen tick.
    /// Legacy: ch->specials.gain_count
    /// </summary>
    public int GainCount { get; set; } = 0;
    
    /// <summary>
    /// HP threshold below which the player will auto-flee (wimpy).
    /// Max allowed is MaxHitPoints / 4 (25%).
    /// Legacy: ch->specials2.wimp_level
    /// </summary>
    public short WimpyLevel { get; set; } = 0;
    
    /// <summary>
    /// Combat lag timer. Number of combat rounds the character must wait before acting.
    /// Decremented each combat tick (every 2 seconds).
    /// When > 0, what the player types waits until it is over, except looking and talking.
    /// Legacy: ch->char_specials.wait_state
    /// </summary>
    public int WaitState { get; set; } = 0;

    /// <summary>Adds to the wait, as legacy WAIT_STATE does (utils.h:396).</summary>
    public void Wait(int rounds) => WaitState += rounds;

    public bool HasMana(int amount) => Mana >= amount;

    public void UseMana(int amount) => Mana -= (short)amount;
    
    // ===== Communication State =====

    public AliasList Aliases { get; } = new();
    
    /// <summary>
    /// The last player who sent this character a tell, whom 'reply' answers. They may have left the game since.
    /// Legacy: GET_LAST_TELL(ch)
    /// </summary>
    public PlayerState? LastTellSender { get; set; }

    // ===== Inventory & Equipment =====

    /// <summary>What the player carries (legacy ch->carrying). Container contents stay inside their container.</summary>
    public IReadOnlyList<ObjectInstance> Inventory => _inventory;

    /// <summary>What the player wears, wields and holds, by slot (legacy ch->equipment).</summary>
    public IReadOnlyDictionary<EquipmentSlot, ObjectInstance> Equipment => _equipment;

    /// <summary>The inventory and everything inside its containers, nested ones too, for finding items by name.</summary>
    public IReadOnlyList<ObjectInstance> InventoryWithContents()
    {
        var items = new List<ObjectInstance>();
        foreach (var item in _inventory)
        {
            items.Add(item);
            AddContents(item, items);
        }
        return items;
    }

    private static void AddContents(ObjectInstance container, List<ObjectInstance> items)
    {
        foreach (var item in container.Contents)
        {
            items.Add(item);
            AddContents(item, items);
        }
    }

    public void AddToInventory(ObjectInstance item)
    {
        _inventory.Add(item);
    }

    public bool RemoveFromInventory(ObjectInstance item)
    {
        return _inventory.Remove(item);
    }

    /// <summary>Puts an item in a free slot; false when the slot is taken.</summary>
    public bool Equip(ObjectInstance item, EquipmentSlot slot)
    {
        return _equipment.TryAdd(slot, item);
    }

    /// <summary>Takes the item out of a slot; null when the slot is empty.</summary>
    public ObjectInstance? Unequip(EquipmentSlot slot)
    {
        return _equipment.Remove(slot, out var item) ? item : null;
    }

    // ===== Skills & Spells =====
    
    /// <summary>
    /// Get skill proficiency (0-100 percentage).
    /// Legacy: GET_SKILL(ch, skill) macro
    /// </summary>
    public byte GetSkill(SkillType skillType)
    {
        if (_skills.TryGetValue(skillType, out var proficiency))
        {
            return proficiency;
        }
        return 0;
    }

    /// <summary>
    /// Set skill proficiency (0-100 percentage).
    /// Legacy: SET_SKILL(ch, skill, percent) macro
    /// </summary>
    public void SetSkill(SkillType skillType, byte proficiency)
    {
        _skills[skillType] = Math.Min((byte)100, proficiency);
    }

    /// <summary>
    /// Checks if the character has learned a specific skill (proficiency > 0).
    /// Part of ICombatant interface.
    /// </summary>
    public bool HasSkill(SkillType skillType)
    {
        return GetSkill(skillType) > 0;
    }

    /// <summary>
    /// Get all learned skills as a read-only dictionary.
    /// Used for persistence and skill display.
    /// </summary>
    public IReadOnlyDictionary<SkillType, byte> GetAllSkills()
    {
        return _skills;
    }

    /// <summary>
    /// Improve skill by 1% if improvement check passes.
    /// Legacy: improve_skill(ch, skill) - act.other.c:52-74
    /// 
    /// Improvement conditions:
    /// 1. Skill must not be maxed (100%)
    /// 2. Skillgain cooldown must have passed (60 seconds since last improvement)
    /// 3. Random roll must succeed (harder at higher proficiency)
    /// </summary>
    public bool TryImproveSkill(SkillType skillType)
    {
        var currentPercent = GetSkill(skillType);
        if (currentPercent >= 100) return false; // Already maxed
        
        // Check skillgain cooldown
        if (_lastSkillgainTime.TryGetValue(skillType, out var lastImprovement))
        {
            var timeSinceLastGain = DateTime.UtcNow - lastImprovement;
            if (timeSinceLastGain.TotalSeconds < CombatConstants.SkillgainCooldownSeconds)
            {
                return false; // Still on cooldown
            }
        }
        
        // Legacy: if (number(0, 99) > percent) { percent++; SET_SKILL(ch, skill, percent); }
        if (Random.Shared.Next(0, 100) > currentPercent)
        {
            SetSkill(skillType, (byte)(currentPercent + 1));
            _lastSkillgainTime[skillType] = DateTime.UtcNow;
            return true;
        }
        
        return false;
    }
    
    /// <summary>
    /// Get all skillgain timestamps as a read-only dictionary.
    /// Used for persistence and skill cooldown tracking.
    /// </summary>
    public IReadOnlyDictionary<SkillType, DateTime> GetAllSkillgainTimes()
    {
        return _lastSkillgainTime;
    }
    
    /// <summary>
    /// Set skillgain timestamp for a specific skill.
    /// Used when loading character data from database.
    /// </summary>
    public void SetSkillgainTime(SkillType skillType, DateTime timestamp)
    {
        _lastSkillgainTime[skillType] = timestamp;
    }
    
    // ===== Spell Proficiency =====
    
    /// <summary>
    /// Get spell proficiency (0-100 percentage).
    /// </summary>
    public byte GetSpell(SpellId spell)
    {
        if (_spells.TryGetValue(spell, out var proficiency))
        {
            return proficiency;
        }
        return 0;
    }

    /// <summary>
    /// Set spell proficiency (0-100 percentage).
    /// </summary>
    public void SetSpell(SpellId spell, byte proficiency)
    {
        _spells[spell] = Math.Min((byte)100, proficiency);
    }

    /// <summary>
    /// Checks if the character has learned a specific spell (proficiency > 0).
    /// </summary>
    public bool HasSpell(SpellId spell)
    {
        return GetSpell(spell) > 0;
    }

    /// <summary>
    /// Get all learned spells as a read-only dictionary.
    /// Used for persistence and spell display.
    /// </summary>
    public IReadOnlyDictionary<SpellId, byte> GetAllSpells()
    {
        return _spells;
    }

    /// <summary>
    /// Improve spell by 1% if improvement check passes.
    /// Same logic as skill improvement - harder at higher proficiency.
    /// </summary>
    public bool TryImproveSpell(SpellId spell)
    {
        var currentPercent = GetSpell(spell);
        if (currentPercent >= 100) return false; // Already maxed
        
        // Check spellgain cooldown
        if (_lastSpellgainTime.TryGetValue(spell, out var lastImprovement))
        {
            var timeSinceLastGain = DateTime.UtcNow - lastImprovement;
            if (timeSinceLastGain.TotalSeconds < CombatConstants.SkillgainCooldownSeconds)
            {
                return false; // Still on cooldown
            }
        }
        
        // Same improvement logic as skills
        if (Random.Shared.Next(0, 100) > currentPercent)
        {
            SetSpell(spell, (byte)(currentPercent + 1));
            _lastSpellgainTime[spell] = DateTime.UtcNow;
            return true;
        }
        
        return false;
    }
    
    /// <summary>
    /// Get all spellgain timestamps as a read-only dictionary.
    /// Used for persistence and spell cooldown tracking.
    /// </summary>
    public IReadOnlyDictionary<SpellId, DateTime> GetAllSpellgainTimes()
    {
        return _lastSpellgainTime;
    }
    
    /// <summary>
    /// Set spellgain timestamp for a specific spell.
    /// Used when loading character data from database.
    /// </summary>
    public void SetSpellgainTime(SpellId spell, DateTime timestamp)
    {
        _lastSpellgainTime[spell] = timestamp;
    }
    
    // ===== Affects (Buffs/Debuffs) =====

    public IReadOnlyList<Affect> Affects => _affects.All;

    /// <summary>Adds an affect, replacing the one of its source, and retires any kept from a save of that source.</summary>
    public void AddAffect(Affect affect)
    {
        _affects.Add(affect);
        KeptAffects = KeptAffects?.Retire(affect.Source);
    }

    public bool RemoveAffect(AffectSource source) => _affects.Remove(source);

    public List<Affect> TickAffects() => _affects.Tick();

    /// <summary>Saved affects that couldn't be used, written back by the next save.</summary>
    public KeptAffects? KeptAffects { get; set; }
    
    
    
    
    
    // ===== Combat Lag (WAIT_STATE) =====
    
    /// <summary>
    /// Decrement WaitState by one tick if it's greater than zero.
    /// Called every combat round (2 seconds) by CombatRound.
    /// Legacy: Implicit in the wait_state decrement in game loop
    /// </summary>
    public void DecrementWaitState()
    {
        if (WaitState > 0)
        {
            WaitState--;
        }
    }
    
    /// <summary>
    /// Check if the character can act (not waiting).
    /// </summary>
    public bool CanAct() => WaitState <= 0;
}

public sealed class WorldDefinition
{
    private readonly Dictionary<int, RoomDefinition> _rooms;

    public WorldDefinition(IReadOnlyDictionary<int, RoomDefinition> rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        _rooms = new Dictionary<int, RoomDefinition>(rooms);
    }

    public IReadOnlyDictionary<int, RoomDefinition> Rooms => _rooms;

    /// <summary>
    /// Replace a room's exits at runtime, e.g. when a zone reset shuffles a maze.
    /// </summary>
    public void ReplaceRoomExits(int roomId, IReadOnlyList<ExitDefinition> exits)
    {
        _rooms[roomId] = GetRoom(roomId) with { Exits = exits };
    }

    public RoomDefinition GetRoom(int id)
    {
        if (!_rooms.TryGetValue(id, out var room))
        {
            throw new KeyNotFoundException($"Room {id} not found.");
        }

        return room;
    }

    public bool TryMove(int currentRoomId, Direction direction, out int targetRoomId)
    {
        var room = GetRoom(currentRoomId);
        foreach (var exit in room.Exits)
        {
            if (exit.Direction == direction)
            {
                targetRoomId = exit.TargetRoomId;
                return true;
            }
        }

        targetRoomId = currentRoomId;
        return false;
    }
}

/// <summary>
/// Extension methods for alignment-based combat checks.
/// Legacy thresholds from utils.h:195-197
/// </summary>
public static class AlignmentExtensions
{
    /// <summary>
    /// Check if a combatant is good-aligned.
    /// Legacy: IS_GOOD(ch) = GET_ALIGNMENT(ch) >= 350
    /// </summary>
    public static bool IsGood(this ICombatant combatant) => combatant.Alignment >= 350;
    
    /// <summary>
    /// Check if a combatant is evil-aligned.
    /// Legacy: IS_EVIL(ch) = GET_ALIGNMENT(ch) <= -350
    /// </summary>
    public static bool IsEvil(this ICombatant combatant) => combatant.Alignment <= -350;
    
    /// <summary>
    /// Check if a combatant is neutral-aligned.
    /// Legacy: IS_NEUTRAL(ch) = !IS_GOOD(ch) && !IS_EVIL(ch)
    /// </summary>
    public static bool IsNeutral(this ICombatant combatant) => !combatant.IsGood() && !combatant.IsEvil();
}
