using System.Runtime.CompilerServices;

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

    /// <summary>The level it was given at, which its bonuses may depend on.</summary>
    public required int InvocationLevel { get; init; }

    /// <summary>What last gave it, such as a cast of bless or a potion; null when its save doesn't say.</summary>
    public AffectOrigin? Origin { get; init; }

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

    public static AffectSource Skill(SkillId skill) => new("skill", skill.Value);

    /// <summary>An affect with a file of its own, whatever gives it: affect 1 is blindness.</summary>
    public static AffectSource File(int affect) => new("affect", affect);

    public override string ToString() => $"{Kind} {Id}";
}

/// <summary>
/// What last gave an affect, for debugging and telemetry: a cast of a spell, or an object such as a potion. Not part of
/// what makes it the same affect.
/// </summary>
public readonly record struct AffectOrigin(string Kind, int Id)
{
    public static AffectOrigin Cast(SpellId spell) => new("cast", spell.Value);

    public static AffectOrigin Skill(SkillId skill) => new("skill", skill.Value);

    public override string ToString() => $"{Kind} {Id}";
}

public sealed record StatBlock(
    int Strength,
    int Dexterity,
    int Intelligence,
    int Wisdom,
    int Constitution,
    int Charisma);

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

/// <param name="Skills">
/// What each mob of it knows when it enters the world, its class's skills and its own (<see cref="MobClass.KnownBy"/>)
/// </param>
/// <param name="HitDice">What each mob of it rolls its own hit points with; a plain number is the same for all</param>
/// <param name="Attacks">What its file gives it to attack with; empty when its level and race decide</param>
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
    IReadOnlyList<KnownAbility> Skills,
    int ArmorClass,
    HitDice HitDice,
    int Alignment,
    IReadOnlyList<MobAttack> Attacks,
    MobCombat? Combat,
    int? Hometown = null,
    int Experience = 0,
    MobSaves? Saves = null,
    IReadOnlyList<MobResist>? Resists = null)
{
    /// <summary>
    /// A mob that knows no skill, written with an empty list of texts as before the skills had a type of their own. The
    /// other constructor is chosen for <c>[]</c>.
    /// </summary>
    /// <exception cref="ArgumentException">If there is a text in the list: it can't say how well the skill is known</exception>
    [OverloadResolutionPriority(-1)]
    public MobDefinition(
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
        HitDice HitDice,
        int Alignment,
        IReadOnlyList<MobAttack> Attacks,
        MobCombat? Combat,
        int? Hometown = null,
        int Experience = 0,
        MobSaves? Saves = null,
        IReadOnlyList<MobResist>? Resists = null)
        : this(
            Id, Name, ShortDescription, LongDescription, Description, Level, Race, Class, Flags, Stats,
            Skills.Count == 0
                ? Array.Empty<KnownAbility>()
                : throw new ArgumentException("A mob's skills are known abilities, not texts.", nameof(Skills)),
            ArmorClass, HitDice, Alignment, Attacks, Combat, Hometown, Experience, Saves, Resists)
    {
    }

    public IReadOnlyList<MobResist> Resists { get; init; } = Resists ?? Array.Empty<MobResist>();

    /// <summary>
    /// The skills its file gives a chance of its own to come instead of a blow, in the file's order. The others it knows
    /// may trigger by theirs.
    /// </summary>
    public IReadOnlyList<Trigger> Triggers { get; init; } = [];

    /// <summary>Whether texts call it "he", "she" or, when Neutral, "it".</summary>
    public Sex Sex { get; init; } = Sex.Neutral;

    /// <summary>The gold coins each mob of it starts with.</summary>
    public int Gold { get; init; }

    // Clean string properties on construction
    public string Name { get; init; } = TextCleaner.Clean(Name);
    public string ShortDescription { get; init; } = TextCleaner.CleanShortDescription(ShortDescription);
    public string LongDescription { get; init; } = TextCleaner.Clean(LongDescription);
    public string Description { get; init; } = TextCleaner.CleanMultiline(Description);
    public string Race { get; init; } = TextCleaner.Clean(Race);
    public string Class { get; init; } = TextCleaner.Clean(Class);

    /// <summary>
    /// The blow for whatever needs one without a draw, and for a drawn line the mob can't use: the first in its list, or
    /// its level's and race's when there is none.
    /// </summary>
    public MobAttack.Blow FirstBlow =>
        Attacks.OfType<MobAttack.Blow>().FirstOrDefault() ?? MobByLevel.Blow(Level, Race);

    /// <summary>
    /// The line a roll of 1 to 100 draws: each line has as many of the rolls as its chance, in order, and the first line
    /// also has those that are left. Legacy: hit(), fight.c:1300
    /// </summary>
    public MobAttack Draw(int roll)
    {
        var reached = 0L;
        foreach (var attack in Attacks)
        {
            reached += attack.Chance;
            if (roll <= reached)
            {
                return attack;
            }
        }

        return Attacks.Count > 0 ? Attacks[0] : FirstBlow;
    }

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
    public string ShortDescription { get; init; } = TextCleaner.CleanShortDescription(ShortDescription);
    public string LongDescription { get; init; } = TextCleaner.Clean(LongDescription);
    public string Description { get; init; } = TextCleaner.CleanMultiline(Description);
    public string Type { get; init; } = TextCleaner.Clean(Type);

    /// <summary>Whether it can be picked up, which most statues and bulletin boards can't. Legacy: ITEM_WEAR_TAKE</summary>
    public bool CanBeTaken => WearSlots.Contains("Take", StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether it stays in the hands of whoever carries it. Legacy: ITEM_NODROP</summary>
    public bool IsCursed => Flags.Contains("NoDrop", StringComparer.OrdinalIgnoreCase);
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
    private readonly AffectList _affects = new();
    private readonly Waiting _waiting = new();
    private readonly InFight _fight = new();

    /// <param name="sex">Neutral unless given</param>
    public PlayerState(
        int id,
        string name,
        int roomId,
        byte level = 1,
        string characterClass = "warrior",
        string race = "human",
        Sex? sex = null)
    {
        Id = id;
        Name = name;
        RoomId = roomId;
        Level = level;
        CharacterClass = characterClass;
        Race = race;
        Sex = sex ?? Sex.Neutral;
        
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
        BankGold = 0;
        Experience = 0;
        
        Hitroll = 0;
        Damroll = 0;
        
        Alignment = 0; // Neutral
    }

    // ===== Identity =====
    /// <summary>
    /// The ID of the saved character: the same after every login, with or without a connection. What remembers a player
    /// remembers this, and they are saved under it.
    /// </summary>
    public int Id { get; }
    public string Name { get; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public Sex Sex { get; set; }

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

    // ===== Idling =====
    /// <summary>
    /// Game hours since the player last did something, whether or not they have a connection. Legacy:
    /// ch->specials.timer
    /// </summary>
    public int IdleHours { get; private set; }

    public void PassIdleHour() => IdleHours++;

    /// <summary>The player typed something, got a new connection, or began to fight.</summary>
    public void StopIdling() => IdleHours = 0;

    /// <summary>
    /// The room they were pulled out of for being idle, and go back to when they type; null if they weren't. Never saved.
    /// Legacy: ch->specials.was_in_room
    /// </summary>
    public int? RoomBeforeLimbo { get; set; }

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

    public RestoredHitPoints RestoreHitPoints(int amount, int maximum)
    {
        var before = HitPoints;
        HitPoints = HitPointRules.Restore(before, amount, maximum);

        // Stunned by a blow in a fight, and not by their hit points, which then can't get them up either
        var knockedDown = Position == Position.Stunned && before > 0 && Fighting is not null;
        var wasDown = Position <= Position.Stunned && !knockedDown;
        if (wasDown)
        {
            var allowed = HitPointRules.PositionAt(HitPoints);
            Position = allowed > Position ? allowed : Position;
        }

        return new RestoredHitPoints(HitPoints - before, wasDown && Position == Position.Standing);
    }

    // ===== Combat Stats =====
    public short ArmorClass { get; set; } // -100 to 100 (higher = worse)
    public sbyte Hitroll { get; set; }    // Bonus to hit
    public sbyte Damroll { get; set; }     // Bonus to damage
    public int Alignment { get; set; }     // -1000 (evil) to +1000 (good)

    // ===== Resources =====
    /// <summary>Empty unless they are made with another.</summary>
    public Purse Purse { get; init; } = new(0);

    public int BankGold { get; set; }

    // ===== Combat State =====
    /// <summary>
    /// Who this character is fighting, or null (legacy ch->specials.fighting). Going from nobody to someone, whoever
    /// started it, starts the idle count again; another opponent instead of the one they have doesn't. Legacy:
    /// set_fighting, fight.c:242
    /// </summary>
    public ICombatant? Fighting
    {
        get => _fight.Opponent;
        set
        {
            if (_fight.Opponent is null && value is not null)
            {
                StopIdling();
            }

            _fight.Opponent = value;
        }
    }

    public long JoinedFight => _fight.Joined;

    public void LosePasses(int passes) => _fight.LosePasses(passes);

    public bool TakeLostPass() => _fight.TakeLostPass();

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
    public int WaitState
    {
        get => _waiting.Rounds;
        set => _waiting.Rounds = value;
    }

    public void Wait(int rounds) => _waiting.Add(rounds);

    /// <summary>None unless they are given some, so a skill they know triggers by its own chance. Never saved.</summary>
    public IReadOnlyList<Trigger> Triggers { get; set; } = [];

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

    /// <summary>
    /// What the player carries, in the order it is shown and counted (<see cref="ThingOrder"/>; legacy ch->carrying). Container
    /// contents stay inside their container.
    /// </summary>
    public IReadOnlyList<ObjectInstance> Inventory => _inventory;

    /// <summary>What the player wears, wields and holds, by slot (legacy ch->equipment).</summary>
    public IReadOnlyDictionary<EquipmentSlot, ObjectInstance> Equipment => _equipment;

    public void AddToInventory(ObjectInstance item)
    {
        _inventory.PutWithTheSame(item);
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

    /// <summary>Everything the character knows, for loading and saving. Playing goes through the methods below.</summary>
    public AbilityStore Abilities { get; } = new();

    public byte GetProficiency(AbilityId ability) => Abilities.GetProficiency(ability);

    /// <summary>Sets how well the character knows a skill or a spell; more than 100 becomes 100.</summary>
    public void SetProficiency(AbilityId ability, byte proficiency) => Abilities.SetProficiency(ability, proficiency);

    public bool TryImprove(AbilityId ability) => Abilities.TryImprove(ability);

    // ===== Affects (Buffs/Debuffs) =====

    public IReadOnlyList<Affect> Affects => _affects.All;

    /// <summary>Adds an affect, replacing the one of its source.</summary>
    public void AddAffect(Affect affect) => _affects.Add(affect);

    public bool RemoveAffect(AffectSource source) => _affects.Remove(source);

    /// <summary>Removes every affect, and nobody is told. For a death.</summary>
    public void RemoveAllAffects() => _affects.RemoveAll();

    public List<Affect> TickAffects() => _affects.Tick();

    // ===== Combat Lag (WAIT_STATE) =====
    
    public void DecrementWaitState() => _waiting.PassRound();

    public bool CanAct() => _waiting.IsOver;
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
