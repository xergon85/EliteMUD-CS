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

    /// <summary>The combatant's sex, which has the words for them, such as "he" and "his" (legacy GET_SEX).</summary>
    Sex Sex { get; }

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
    /// position their hit points now allow, never a worse one, but not if they were stunned in a fight with hit points
    /// left: they get up on their own turn. Anyone else keeps theirs, and so does a mob, which is alive or dead. Whoever
    /// calls it tells those who should know if they regained consciousness.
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

    /// <summary>
    /// When the combatant went from no opponent to one: higher for whoever joined later (<see cref="InFight"/>). Another
    /// opponent instead of the one they have doesn't change it.
    /// </summary>
    long JoinedFight { get; }

    /// <summary>
    /// What someone did to them costs them this many more passes of the combat round, in which they do nothing. Gone when
    /// the fight ends, and nothing without one. Not the same as <see cref="Wait"/>, which never stops a blow.
    /// </summary>
    void LosePasses(int passes);

    /// <summary>Whether they lose this pass. If they do, there is one less to lose.</summary>
    bool TakeLostPass();

    /// <summary>What the combatant carries (legacy ch->carrying). Container contents stay inside their container.</summary>
    IReadOnlyList<ObjectInstance> Inventory { get; }

    /// <summary>
    /// Puts the item among what they carry, in its place in the order (<see cref="ThingOrder"/>). It asks nothing about room.
    /// </summary>
    void AddToInventory(ObjectInstance item);

    /// <summary>Takes the item out of what they carry, and it is then nowhere; false if they don't carry it.</summary>
    bool RemoveFromInventory(ObjectInstance item);

    /// <summary>The combatant's gold coins, besides any that are things they carry (legacy GET_GOLD).</summary>
    Purse Purse { get; }

    /// <summary>What the combatant wears, wields and holds, by slot (legacy ch->equipment).</summary>
    IReadOnlyDictionary<EquipmentSlot, ObjectInstance> Equipment { get; }

    /// <summary>Takes the item out of a slot, and it is then nowhere; null when the slot is empty.</summary>
    ObjectInstance? Unequip(EquipmentSlot slot);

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
    /// Experience points. A kill gives a quarter of the victim's (legacy fight.c:1039). A mob's never change.
    /// </summary>
    int Experience { get; }
    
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
    /// The body's own triggers, in the order they are tried. Each goes before the chance its skill has in its file, and
    /// replaces it. Empty for a body that has none, which can still trigger the skills it knows by their own chance.
    /// </summary>
    IReadOnlyList<Trigger> Triggers { get; }

    /// <summary>
    /// Waits this many combat rounds more (legacy WAIT_STATE): what a player types stays queued, and no skill that costs
    /// waiting triggers. It never stops a blow.
    /// </summary>
    void Wait(int rounds);

    /// <summary>How many combat rounds are left to wait.</summary>
    int WaitState { get; }

    /// <summary>One combat round of the wait has passed.</summary>
    void DecrementWaitState();

    /// <summary>Whether there is nothing left to wait for.</summary>
    bool CanAct();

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
