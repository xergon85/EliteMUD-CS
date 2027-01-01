using EliteMud.Game;

namespace EliteMud.Application.World;

public sealed class MobInstance : ICombatant
{
    private readonly Dictionary<EquipmentSlot, ObjectInstance> _equipment = new();
    private readonly AffectList _affects = new();
    private readonly Waiting _waiting = new();
    private readonly InFight _fight = new();
    private readonly List<long> _memory = new(); // PlayerState.Id of those this mob remembers (for MOB_MEMORY)
    private readonly List<ObjectInstance> _inventory = new();

    /// <param name="random">What rolls its hit points; Random.Shared unless given</param>
    public MobInstance(int instanceId, MobDefinition definition, Random? random = null)
    {
        InstanceId = instanceId;
        Definition = definition;
        MaxHitPoints = (short)Math.Min(definition.HitDice.Roll(random ?? Random.Shared), short.MaxValue);
        HitPoints = MaxHitPoints;
        Purse = new Purse(definition.Gold);
        Abilities.Load(definition.Skills);

        // Initialize hometown to current spawn location (will be set by zone reset)
        Hometown = null;
    }

    public int InstanceId { get; }
    
    public MobDefinition Definition { get; }

    /// <summary>Legacy numbers a mob's classes 1-4 as the player classes (structs.h:232, constants.c:2282).</summary>
    public string CharacterClass => Definition.Class switch
    {
        "MagicUser" => "magic-user",
        "Cleric" => "cleric",
        "Thief" => "thief",
        "Warrior" => "warrior",
        var other => other
    };

    /// <summary>
    /// The room the mob is in (legacy ch->in_room), or <see cref="Nowhere"/> before it enters the world and after it
    /// leaves. Only <see cref="WorldPopulation"/> sets it, as it moves the mob between rooms.
    /// </summary>
    public int RoomId { get; internal set; } = Nowhere;

    /// <summary>Legacy NOWHERE: not in any room.</summary>
    public const int Nowhere = -1;
    
    // ===== Combat state =====

    /// <summary>Who this mob is fighting: a player or another mob.</summary>
    public ICombatant? Fighting
    {
        get => _fight.Opponent;
        set => _fight.Opponent = value;
    }

    public long JoinedFight => _fight.Joined;

    public void LosePasses(int passes) => _fight.LosePasses(passes);

    public bool TakeLostPass() => _fight.TakeLostPass();

    public Position Position { get; set; } = Position.Standing;
    
    // ===== Mob AI state (legacy mobact.c) =====
    
    /// <summary>
    /// Last direction this mob moved (for anti-bounce logic).
    /// -1 means no recent movement.
    /// Legacy: ch->mob_specials.last_direction
    /// </summary>
    public int LastDirection { get; set; } = -1;
    
    /// <summary>
    /// The <see cref="PlayerState.Id"/> of each player this mob remembers (for MOB_MEMORY flag), which is the saved
    /// character's, so it still knows them after a new login. Gone with the mob: one that respawns knows nobody.
    /// Populated when players attack this mob.
    /// Legacy: ch->mob_specials.memory (linked list of memory_rec), by the character's lasting number (mobact.c:280-296)
    /// </summary>
    public IReadOnlyList<long> Memory => _memory;
    
    /// <summary>
    /// Add a player to this mob's memory.
    /// Used by MOB_MEMORY flag to track attackers.
    /// </summary>
    public void RememberPlayer(long playerId)
    {
        if (!_memory.Contains(playerId))
        {
            _memory.Add(playerId);
        }
    }
    
    /// <summary>
    /// Remove a player from this mob's memory.
    /// </summary>
    public void ForgetPlayer(long playerId)
    {
        _memory.Remove(playerId);
    }
    
    /// <summary>
    /// Clear all memory of attackers.
    /// </summary>
    public void ClearMemory()
    {
        _memory.Clear();
    }
    
    /// <summary>
    /// Hometown room ID for sentinel mobs to return to.
    /// Set by zone reset when mob is spawned.
    /// Legacy: ch->player.hometown
    /// </summary>
    public int? Hometown { get; set; }
    
    /// <summary>
    /// Pathfinding queue for tracking/returning home.
    /// Mob follows this path each tick until reaching destination.
    /// Legacy: ch->trackdir (stack-based in C)
    /// </summary>
    public Queue<int>? TrackingPath { get; set; }
    
    // ICombatant implementation
    public string Name => Definition.ShortDescription;

    public Sex Sex => Definition.Sex;
    public short HitPoints { get; set; } // Current HP

    /// <summary>This mob's own, rolled once with its definition's hit dice when it was made.</summary>
    public short MaxHitPoints { get; }

    /// <summary>A mob keeps its position: it is alive or dead, never dying.</summary>
    public RestoredHitPoints RestoreHitPoints(int amount, int maximum)
    {
        var before = HitPoints;
        HitPoints = HitPointRules.Restore(before, amount, maximum);
        return new RestoredHitPoints(HitPoints - before, RegainedConsciousness: false);
    }

    public short ArmorClass => (short)Math.Clamp(Definition.ArmorClass, short.MinValue, short.MaxValue);
    public byte Level => (byte)Math.Min(Definition.Level, byte.MaxValue);
    public int Experience => Definition.Experience;
    public int Alignment => Definition.Alignment;

    /// <summary>This mob's own, which starts with what its definition says.</summary>
    public Purse Purse { get; }

    /// <summary>
    /// This mob's own, filled from its definition when it was made, so a change here reaches no other mob. The spells
    /// aren't in it: ask <see cref="GetProficiency"/>.
    /// </summary>
    public AbilityStore Abilities { get; } = new();

    /// <summary>
    /// A mob knows every spell at 100%, and the skills of its class and its own file.
    /// </summary>
    public byte GetProficiency(AbilityId ability)
    {
        ability.ThrowIfEmpty();
        return ability switch
        {
            SpellId => (byte)100,
            _ => Abilities.GetProficiency(ability)
        };
    }

    /// <summary>
    /// Sets how well this one mob knows a skill; spells stay at 100%. Nothing in the game calls it yet.
    /// </summary>
    public void SetProficiency(AbilityId ability, byte proficiency) => Abilities.SetProficiency(ability, proficiency);

    public bool TryImprove(AbilityId ability)
    {
        ability.ThrowIfEmpty();
        return false;
    }

    public bool HasMana(int amount) => true;

    public void UseMana(int amount)
    {
    }

    public IReadOnlyList<Trigger> Triggers => Definition.Triggers;

    /// <summary>
    /// Deliberately not legacy, where a mob waits for attacks instead of rounds, and gives no blow meanwhile
    /// (perform_violence, fight.c:1665). What others cost it is counted apart (<see cref="LosePasses"/>).
    /// </summary>
    public void Wait(int rounds) => _waiting.Add(rounds);

    public int WaitState => _waiting.Rounds;

    public void DecrementWaitState() => _waiting.PassRound();

    public bool CanAct() => _waiting.IsOver;

    public AliasList? Aliases => null;
    
    // ===== Affects (Buffs/Debuffs) =====

    public IReadOnlyList<Affect> Affects => _affects.All;

    public void AddAffect(Affect affect) => _affects.Add(affect);

    public bool RemoveAffect(AffectSource source) => _affects.Remove(source);

    public List<Affect> TickAffects() => _affects.Tick();
    
    
    

    public IReadOnlyDictionary<EquipmentSlot, ObjectInstance> Equipment => _equipment;
    
    /// <summary>
    /// What this mob carries (from scavenging and GiveMob zone resets).
    /// Legacy: ch->carrying (linked list)
    /// </summary>
    public IReadOnlyList<ObjectInstance> Inventory => _inventory;
    
    /// <summary>
    /// Add an object to this mob's inventory.
    /// </summary>
    public void AddToInventory(ObjectInstance item)
    {
        _inventory.PutWithTheSame(item);
    }
    
    /// <summary>
    /// Remove an object from this mob's inventory.
    /// Returns true if object was found and removed.
    /// </summary>
    public bool RemoveFromInventory(ObjectInstance item)
    {
        return _inventory.Remove(item);
    }

    public bool Equip(ObjectInstance obj, EquipmentSlot slot)
    {
        if (_equipment.ContainsKey(slot))
        {
            return false; // Slot already occupied
        }

        _equipment[slot] = obj;
        return true;
    }

    public ObjectInstance? Unequip(EquipmentSlot slot)
    {
        if (_equipment.Remove(slot, out var obj))
        {
            return obj;
        }

        return null;
    }
}

public interface IWorldState
{
    WorldDefinition World { get; }

    /// <summary>The characters in the world, players and mobs, and the rooms they're in.</summary>
    WorldPopulation Population { get; }

    IReadOnlyList<ObjectInstance> GetObjectsInRoom(int roomId);

    /// <summary>
    /// Advance every portal's open timer by one mud hour.
    /// Returns the portals that closed, with the room they're in.
    /// </summary>
    IReadOnlyList<(int RoomId, ObjectInstance Portal)> TickPortals();

    bool TakeObject(PlayerState player, int objectInstanceId);

    /// <summary>Makes a pile of coins, in the container or on the floor of the room.</summary>
    void LeaveCoins(int amount, int roomId, ObjectInstance? container);

    bool DropObject(PlayerState player, int objectInstanceId);

    /// <summary>
    /// Transfer object from room to mob inventory.
    /// Used by scavenger AI.
    /// </summary>
    bool TakeObjectForMob(MobInstance mob, int objectInstanceId, int roomId);

    /// <summary>
    /// Drop object from mob inventory to room.
    /// Used when mob dies (loot drop).
    /// </summary>
    bool DropObjectForMob(MobInstance mob, int objectInstanceId, int roomId);

    bool EquipObject(PlayerState player, int objectInstanceId, EquipmentSlot slot);

    bool UnequipObject(PlayerState player, EquipmentSlot slot);

    /// <summary>
    /// Moves what someone wears, wields or holds in a slot to the floor of the room they are in, whatever it is. False when
    /// the slot is empty.
    /// </summary>
    bool DropEquipment(ICombatant combatant, EquipmentSlot slot);

    ObjectInstance? LoadObjectToPlayer(PlayerState player, int objectDefinitionId);

    /// <summary>
    /// Creates an object instance from a definition ID without adding it to any location.
    /// Used for loading player inventory and equipment from database.
    /// </summary>
    ObjectInstance? CreateObjectInstance(int objectDefinitionId);

    IReadOnlyList<ObjectDefinition> SearchObjects(string query);

    bool ResetZone(int zoneId);

    bool ResetZoneForRoom(int roomId, out int zoneId);

    /// <summary>
    /// Create a corpse from a dead player and place it in the specified room.
    /// Transfers all inventory, equipment and gold to the corpse.
    /// Legacy: make_corpse() in fight.c:310-393
    /// </summary>
    ObjectInstance CreatePlayerCorpse(PlayerState player, int roomId);

    /// <summary>
    /// Create a corpse from a dead mob and place it in the specified room.
    /// Transfers all equipment, inventory and gold to the corpse.
    /// Legacy: make_corpse() in fight.c:310-393
    /// </summary>
    ObjectInstance CreateMobCorpse(MobInstance mob, int roomId);

    /// <summary>
    /// Get the runtime closed/locked state of an exit.
    /// Doors always have one. A closed exit that isn't a door (a barrier) has one too, since legacy keeps
    /// EX_CLOSED/EX_LOCKED on any exit. Returns null for exits that can't be closed.
    /// Commands that act on doors (open, close, lock, unlock, bash) check <see cref="ExitDefinition.IsDoor"/> first.
    /// </summary>
    DoorState? GetDoorState(int roomId, Direction direction);

    /// <summary>
    /// True if the exit is closed: a closed door, or a closed exit that isn't a door (a barrier).
    /// Legacy blocks movement on EX_CLOSED alone.
    /// </summary>
    bool IsExitClosed(int roomId, Direction direction);
    
    /// <summary>
    /// Set door state (open/close, lock/unlock) for both sides of the door.
    /// Doors are bidirectional - changing one side changes both.
    /// </summary>
    void SetDoorState(int roomId, Direction direction, bool isClosed, bool isLocked);
    
    /// <summary>
    /// Break a door (bash command), removing closed/locked states and setting broken flag.
    /// Legacy: Removes EX_CLOSED and EX_LOCKED, sets EX_BROKEN.
    /// Doors are bidirectional - breaking one side breaks both.
    /// </summary>
    void BreakDoor(int roomId, Direction direction);
}
