namespace EliteMud.Game;

/// <summary>
/// Common interface for entities that can participate in combat (players and mobs).
/// This includes both attacking and being attacked.
/// Supports both player-vs-player, player-vs-mob, and mob-vs-mob combat.
/// </summary>
public interface ICombatant
{
    /// <summary>
    /// Display name of the combatant (player name or mob short description).
    /// </summary>
    string Name { get; }
    
    /// <summary>
    /// The room the combatant is in (legacy ch->in_room).
    /// </summary>
    int RoomId { get; }

    /// <summary>
    /// Current hit points. When this reaches 0 or below, the combatant dies.
    /// </summary>
    short HitPoints { get; set; }
    
    /// <summary>
    /// Maximum hit points for this combatant.
    /// </summary>
    short MaxHitPoints { get; }

    /// <summary>
    /// Gives hit points back, up to the maximum, and never takes any away. A player who is stunned or worse gets the
    /// position their hit points now allow, never a worse one; anyone else keeps theirs, and so does a mob, which is
    /// alive or dead. Whoever calls it tells those who should know if they regained consciousness.
    /// </summary>
    /// <param name="maximum">The effective maximum, gear and affects included</param>
    RestoredHitPoints RestoreHitPoints(int amount, int maximum);

    /// <summary>
    /// Armor class (AC). Lower is better (harder to hit).
    /// Range: -100 to 100 (higher = worse armor, easier to hit)
    /// </summary>
    short ArmorClass { get; }
    
    /// <summary>
    /// Current position (standing, fighting, sitting, dead, etc.).
    /// Affects ability to attack and damage taken.
    /// </summary>
    Position Position { get; set; }

    /// <summary>
    /// Who this combatant is fighting, or null (legacy ch->specials.fighting). Start and stop fights through
    /// <see cref="CombatCalculator.SetFighting"/> and <see cref="CombatCalculator.StopFighting"/>.
    /// </summary>
    ICombatant? Fighting { get; set; }

    /// <summary>What the combatant carries (legacy ch->carrying). Container contents stay inside their container.</summary>
    IReadOnlyList<ObjectInstance> Inventory { get; }

    /// <summary>What the combatant wears, wields and holds, by slot (legacy ch->equipment).</summary>
    IReadOnlyDictionary<EquipmentSlot, ObjectInstance> Equipment { get; }

    /// <summary>
    /// The class, by its content id, such as "magic-user" (legacy GET_CLASS). A mob's class has the same id as the
    /// player class legacy gives the same number.
    /// </summary>
    string CharacterClass { get; }

    /// <summary>
    /// Level of the combatant. Affects skill availability and damage calculations.
    /// </summary>
    byte Level { get; }

    /// <summary>
    /// Experience points. Mobs have them too: they gain from damaging and killing, and a kill is worth a quarter
    /// of the victim's experience (legacy fight.c).
    /// </summary>
    int Experience { get; set; }
    
    /// <summary>
    /// Alignment of the combatant. Range: -1000 (pure evil) to +1000 (pure good).
    /// Good: >= 350, Evil: <= -350, Neutral: between -349 and +349.
    /// Used for weapon special effects (blessed/evil weapons) and alignment-based spells.
    /// </summary>
    int Alignment { get; }
    
    /// <summary>
    /// How well the combatant knows a skill or a spell (0-100); 0 if not at all. A mob knows every spell at 100, and the
    /// skills of its class and its own file.
    /// </summary>
    byte GetProficiency(AbilityId ability);

    /// <summary>
    /// A chance to get better at a skill or a spell by using it. True if it improved. Players only, as in legacy.
    /// </summary>
    bool TryImprove(AbilityId ability);

    /// <summary>Enough mana to spend this much. Always true for a mob.</summary>
    bool HasMana(int amount);

    /// <summary>Spend mana on a spell. Mobs have none to spend, as in legacy (mob_cast_spell).</summary>
    void UseMana(int amount);

    /// <summary>
    /// Can't act for this many combat rounds more (legacy WAIT_STATE): a player's commands wait. It does nothing for a
    /// mob, which has one attack a round.
    /// </summary>
    void Wait(int rounds);

    /// <summary>The combatant's own aliases (legacy ch->specials.aliases). A mob has none, as in legacy.</summary>
    AliasList? Aliases { get; }
    
    // ===== Affects (Buffs/Debuffs) =====
    
    /// <summary>
    /// Get all active affects on this combatant.
    /// </summary>
    IReadOnlyList<Affect> Affects { get; }
    
    /// <summary>
    /// Add an affect to the combatant.
    /// If an affect of the same source already exists, it will be replaced (refreshed).
    /// </summary>
    void AddAffect(Affect affect);
    
    /// <summary>
    /// Remove an affect by its source.
    /// Returns true if an affect was removed, false if none existed.
    /// </summary>
    bool RemoveAffect(AffectSource source);
    
    /// <summary>
    /// One game hour of the affects (<see cref="AffectList.Tick"/>). Returns the affects that wore off.
    /// </summary>
    List<Affect> TickAffects();
}
