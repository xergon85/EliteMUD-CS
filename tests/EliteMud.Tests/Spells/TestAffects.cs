using EliteMud.Application;
using EliteMud.Application.Affects;
using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Spells;

/// <summary>Affects made by hand for tests, and their bonuses by stat key.</summary>
internal static class TestAffects
{
    public static readonly AffectSource ArmorSource = AffectSource.Spell(new SpellId(1));
    public static readonly AffectSource BlessSource = AffectSource.Spell(new SpellId(3));

    private static int _ids;

    /// <summary>The affects of the content's spells, as the server has them.</summary>
    public static readonly AffectDefinitions Definitions = DefinitionsOf(
        ContentLoader.LoadSpells(Path.Combine(RealWorld.RepositoryRoot, "content")));

    /// <summary>The affects of these spells.</summary>
    public static AffectDefinitions DefinitionsOf(IReadOnlyDictionary<int, SpellMetadata> spells)
    {
        var formulas = new FormulaEvaluator();
        return AffectDefinitions.Of(new SpellRegistry(new SpellMetadataRegistry(spells),
            GameEffects.Catalog(formulas, new EffectiveStats(RulesContent.Empty), NoCombat.Here)));
    }

    /// <summary>Armor as the spell gives it.</summary>
    public static Affect Armor(int hours, int armorClass = -20) => new()
    {
        Source = ArmorSource,
        Name = "Armor",
        Modifiers = [new StatModifier<ArmorClass>(armorClass)],
        DurationHours = hours,
        InvocationLevel = 10,
        WearOffMessage = "You feel less protected."
    };

    /// <summary>Bless as the spell gives it.</summary>
    public static Affect Bless(int hours) => new()
    {
        Source = BlessSource,
        Name = "Bless",
        Modifiers = [new StatModifier<Hitroll>(2), new StatModifier<SavingMagic>(5)],
        DurationHours = hours,
        InvocationLevel = 10,
        WearOffMessage = "You feel less righteous."
    };

    /// <summary>An affect of a source of its own, so that it replaces no other, with these bonuses.</summary>
    public static Affect Of(params IStatModifier[] modifiers) => Lasting(5, modifiers);

    /// <summary>An affect of a source of its own with these bonuses, for that many hours more.</summary>
    public static Affect Lasting(int hours, params IStatModifier[] modifiers) => new()
    {
        Source = new AffectSource("test", Interlocked.Increment(ref _ids)),
        Name = "Test",
        Modifiers = modifiers,
        DurationHours = hours,
        InvocationLevel = 10
    };

    /// <summary>A bonus to the stat with that key.</summary>
    public static IStatModifier Bonus(string stat, int amount) => StatCatalog.Find(stat)!.Modifier(amount)!;

    /// <summary>An affect's bonuses, by stat key, in order.</summary>
    public static (string Stat, int Amount)[] Bonuses(Affect affect) =>
        affect.Modifiers.Select(modifier => (StatCatalog.All.First(stat => stat.Makes(modifier)).Key, modifier.Amount))
            .ToArray();

    /// <summary>The effective value of the stat with that key, as <see cref="EffectiveStats.Read{T}"/> gives it.</summary>
    public static int Read(this EffectiveStats stats, ICombatant combatant, string stat)
    {
        var effective = typeof(EffectiveStats).GetMethod(nameof(EffectiveStats.Read))!
            .MakeGenericMethod(StatCatalog.Find(stat)!.Stat).Invoke(stats, [combatant])!;
        return (int)effective.GetType().GetProperty("Value")!.GetValue(effective)!;
    }

    /// <summary>The breakdown of the stat with that key, as <see cref="EffectiveStats.Breakdown{T}"/> gives it.</summary>
    public static StatBreakdown Breakdown(this EffectiveStats stats, ICombatant combatant, string stat) =>
        (StatBreakdown)typeof(EffectiveStats).GetMethod(nameof(EffectiveStats.Breakdown))!
            .MakeGenericMethod(StatCatalog.Find(stat)!.Stat).Invoke(stats, [combatant])!;
}
