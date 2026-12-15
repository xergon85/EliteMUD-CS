using EliteMud.Application.Stats;
using EliteMud.Game;

namespace EliteMud.Application.World;

/// <summary>
/// The one place a character's effective stats are worked out (#80): base + affects + gear, for players and mobs
/// alike, kept within legacy's limits (stat_check, handler.c:219; #88). Each stat is a type of its own
/// (<see cref="Read{T}"/>), with its base and limits; reading one here by location code reads that type
/// (<see cref="LegacyLocations"/>). Worn items count through <see cref="WornItems"/>, active affects by their codes.
/// The resistances (four saves and magic resistance) are each a percent chance, higher is better, and are rolled here.
/// </summary>
public sealed class EffectiveStats
{
    private const int MobAbilityMax = 25;
    private const int MagicResistanceMax = 85;

    private readonly RulesContent _rules;
    private readonly Random _random;
    private readonly StatReader _reader;

    /// <param name="contributions">Where typed modifiers come from, besides worn items and active affects</param>
    public EffectiveStats(RulesContent rules, Random? random = null,
        IReadOnlyList<IStatContributions>? contributions = null)
    {
        _rules = rules;
        _random = random ?? Random.Shared;
        _reader = new StatReader(rules, new LegacyReads(this),
            [new WornItems(), new LegacyLocations(), .. contributions ?? []]);
    }

    /// <summary>A stat's effective value, by its type.</summary>
    public Effective<T> Read<T>(ICombatant combatant) where T : IStat => _reader.Read<T>(combatant);

    /// <summary>A modifiable stat's base, each modifier with where it comes from, and its effective value.</summary>
    public StatBreakdown Breakdown<T>(ICombatant combatant) where T : IModifiableStat => _reader.Breakdown<T>(combatant);

    /// <summary>
    /// The effective value of a stat by its location code: strength to charisma, hitroll, damroll, armor class, max hit
    /// points, mana, movement, a save or magic resistance. 0 for a code that stands for no stat.
    /// </summary>
    public int Get(ICombatant combatant, AffectLocation stat) =>
        LegacyLocations.TryRead(_reader, combatant, stat, out var value) ? value : 0;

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

    /// <summary>What spells and other affects add to a stat, by its location code.</summary>
    public int AffectBonus(ICombatant combatant, AffectLocation stat) =>
        LegacyLocations.Breakdown(_reader, combatant, stat)?.Affects ?? 0;

    /// <summary>What worn and wielded items add to a stat, by its location code.</summary>
    public int GearBonus(ICombatant combatant, AffectLocation stat) =>
        LegacyLocations.Breakdown(_reader, combatant, stat)?.Gear ?? 0;

    /// <summary>
    /// Legacy stat_check: a player's race maximum of an ability, picked from the race's; 25 for an unknown race or a mob.
    /// </summary>
    internal static int AbilityMax(ICombatant combatant, RulesContent rules, Func<StatBlock, int> ability) =>
        combatant is PlayerState player && rules.Races.TryGetValue(player.Race, out var race)
            ? ability(race.StatMax)
            : MobAbilityMax;
}
