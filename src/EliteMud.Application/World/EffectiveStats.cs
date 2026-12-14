using EliteMud.Application.Stats;
using EliteMud.Game;

namespace EliteMud.Application.World;

/// <summary>
/// The one place a character's effective stats are worked out (#80): base + affects + gear, for players and mobs
/// alike, kept within legacy's limits (stat_check, handler.c:219; #88). Ability scores stay between 0 and the race's
/// maximum for a player, 0 and 25 for a mob (legacy row 0); max hit points are at least 1, max mana and movement at
/// least 0. Armor class counts both the Armor and ArmorClass affect locations; lower is better.
/// Strength and hitroll are stats of their own (<see cref="Read{T}"/>); reading them here by location reads those.
/// The resistances (four saves and magic resistance) are each a percent chance, higher is better, and are rolled here.
/// </summary>
public sealed class EffectiveStats
{
    private const int MobAbilityMax = 25;
    private const int MagicResistanceMax = 85;

    private readonly RulesContent _rules;
    private readonly Random _random;
    private readonly StatReader _reader;

    /// <param name="contributions">Where typed modifiers come from, besides the gear and affects with location codes</param>
    public EffectiveStats(RulesContent rules, Random? random = null,
        IReadOnlyList<IStatContributions>? contributions = null)
    {
        _rules = rules;
        _random = random ?? Random.Shared;
        _reader = new StatReader(rules, new LegacyReads(this), [new LegacyLocations(), .. contributions ?? []]);
    }

    /// <summary>A stat's effective value, by its type.</summary>
    public Effective<T> Read<T>(ICombatant combatant) where T : IStat => _reader.Read<T>(combatant);

    /// <summary>
    /// The effective value of a stat: strength to charisma, hitroll, damroll, armor class, max hit points, mana,
    /// movement, a save or magic resistance.
    /// </summary>
    public int Get(ICombatant combatant, AffectLocation stat) =>
        LegacyLocations.TryRead(_reader, combatant, stat, out var value) ? value : ByLocation(combatant, stat);

    /// <summary>A stat worked out here by its location code: never a stat that has a type of its own.</summary>
    internal int ByLocation(ICombatant combatant, AffectLocation stat)
    {
        var value = Base(combatant, stat) + AffectBonus(combatant, stat) + GearBonus(combatant, stat);
        return stat switch
        {
            AffectLocation.Dexterity or AffectLocation.Intelligence or AffectLocation.Wisdom
                or AffectLocation.Constitution or AffectLocation.Charisma =>
                Math.Clamp(value, 0, AbilityMax(combatant, _rules, max => stat switch
                {
                    AffectLocation.Dexterity => max.Dexterity,
                    AffectLocation.Intelligence => max.Intelligence,
                    AffectLocation.Wisdom => max.Wisdom,
                    AffectLocation.Constitution => max.Constitution,
                    _ => max.Charisma
                })),
            AffectLocation.MaxHit => Math.Max(1, value),
            AffectLocation.MaxMana or AffectLocation.MaxMovement => Math.Max(0, value),
            _ => value
        };
    }

    /// <summary>
    /// Whether the victim's magic resistance stops a spell (legacy magic_resist, spell_parser.c:372). It counts at most
    /// 85, so at least 16 casts in 100 get through (rolls of 85 to 100), whatever it is.
    /// </summary>
    public bool MagicResists(ICombatant victim) =>
        _random.Next(1, 101) < Math.Min(MagicResistanceMax, Get(victim, AffectLocation.MagicResistance));

    /// <summary>Whether the victim makes a save of that kind (legacy saves_spell, spell_parser.c:328).</summary>
    public bool Saves(ICombatant victim, AffectLocation save) => _random.Next(1, 101) <= Get(victim, save);

    /// <summary>
    /// A player's exceptional strength (18/xx), at most 100 (legacy stat_check); it only counts at 18
    /// (<see cref="StrengthApply"/>). Mobs have none.
    /// </summary>
    public int StrengthAdd(ICombatant combatant) =>
        combatant is PlayerState player ? Math.Clamp((int)player.StrengthAdd, 0, 100) : 0;

    /// <summary>
    /// Legacy get_thaco() (fight.c:1075): a mob's THAC0 is 20, a player's comes from their class (20 if it's
    /// unknown). Lower hits more often; the to-hit bonus comes off it in the roll.
    /// </summary>
    public int Thac0(ICombatant combatant) =>
        combatant is PlayerState player && _rules.Classes.TryGetValue(player.CharacterClass, out var playerClass)
            ? playerClass.Thac0(player.Level)
            : 20;

    /// <summary>What spells and other affects add to a stat.</summary>
    public int AffectBonus(ICombatant combatant, AffectLocation stat) =>
        combatant.Affects.Where(affect => Counts(affect.Location, stat)).Sum(affect => affect.Modifier);

    /// <summary>What worn and wielded items add to a stat.</summary>
    public int GearBonus(ICombatant combatant, AffectLocation stat) =>
        combatant.Equipment.Values
            .SelectMany(item => item.Definition.Affects)
            .Where(affect => Counts(affect.Location, stat))
            .Sum(affect => affect.Modifier);

    private static bool Counts(AffectLocation location, AffectLocation stat) =>
        location == stat || (stat == AffectLocation.ArmorClass && location == AffectLocation.Armor);

    private static int Base(ICombatant combatant, AffectLocation stat) => combatant switch
    {
        PlayerState player => stat switch
        {
            AffectLocation.Dexterity => player.Dexterity,
            AffectLocation.Intelligence => player.Intelligence,
            AffectLocation.Wisdom => player.Wisdom,
            AffectLocation.Constitution => player.Constitution,
            AffectLocation.Charisma => player.Charisma,
            AffectLocation.Damroll => player.Damroll,
            AffectLocation.ArmorClass => player.ArmorClass,
            AffectLocation.MaxHit => player.MaxHitPoints,
            AffectLocation.MaxMana => player.MaxMana,
            AffectLocation.MaxMovement => player.MaxMovement,
            _ => 0
        },
        MobInstance mob => stat switch
        {
            AffectLocation.Dexterity => mob.Definition.Stats.Dexterity,
            AffectLocation.Intelligence => mob.Definition.Stats.Intelligence,
            AffectLocation.Wisdom => mob.Definition.Stats.Wisdom,
            AffectLocation.Constitution => mob.Definition.Stats.Constitution,
            AffectLocation.Charisma => mob.Definition.Stats.Charisma,
            AffectLocation.Damroll => mob.Definition.Combat?.Damroll ?? 0,
            AffectLocation.ArmorClass => mob.Definition.ArmorClass,
            AffectLocation.MaxHit => mob.Definition.MaxHitPoints,
            // The mob's own, from its R line (db.c:1688), else legacy's default (db.c:1669)
            AffectLocation.SavingPhysical => mob.Definition.Saves?.Physical ?? mob.Level / 2,
            AffectLocation.SavingMental => mob.Definition.Saves?.Mental ?? mob.Level / 2,
            AffectLocation.SavingMagic => mob.Definition.Saves?.Magic ?? mob.Level / 2,
            AffectLocation.SavingPoison => mob.Definition.Saves?.Poison ?? mob.Level / 2,
            AffectLocation.MagicResistance => mob.Definition.Saves?.MagicResistance ?? 0,
            _ => 0
        },
        _ => 0
    };

    /// <summary>
    /// Legacy stat_check: a player's race maximum of an ability, picked from the race's; 25 for an unknown race or a mob.
    /// </summary>
    internal static int AbilityMax(ICombatant combatant, RulesContent rules, Func<StatBlock, int> ability) =>
        combatant is PlayerState player && rules.Races.TryGetValue(player.Race, out var race)
            ? ability(race.StatMax)
            : MobAbilityMax;
}
