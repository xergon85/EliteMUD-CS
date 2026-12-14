using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Stats;

/// <summary>
/// A stat the game doesn't have, written in one file and built with the generator in an assembly of its own: it is
/// found, wired and read like the game's own, and never enters the game's catalog (docs/intents/21-stat-foundation.md).
/// It knows no location code: its gear and affect contributions are typed modifiers.
/// </summary>
public sealed class OneFileStatTests
{
    private const string Luck = """
        using System;
        using EliteMud.Application.Stats;
        using EliteMud.Application.World;
        using EliteMud.Game;

        namespace Fixture;

        public sealed partial class Luck : IModifiableStat
        {
            public static string Key => "luck";

            public static int Base(PlayerState player) => 4;

            public static int Base(MobInstance mob) => 4;

            public static int Limit(int value, ICombatant combatant, RulesContent rules) => Math.Min(value, 8);
        }
        """;

    /// <summary>
    /// How a typed modifier reaches a character in this test: attached to an item or an affect, it counts while the
    /// character wears the item or has the affect. The formats of items and affects stay as they are.
    /// </summary>
    private const string Probe = """
        using System.Collections.Generic;
        using System.Linq;
        using EliteMud.Application.Stats;
        using EliteMud.Application.World;
        using EliteMud.Game;

        namespace Fixture;

        public sealed class Attached : IStatContributions
        {
            private readonly List<(object Holder, object Modifier)> _modifiers = [];

            public void Attach<TStat>(object holder, StatModifier<TStat> modifier) where TStat : IModifiableStat =>
                _modifiers.Add((holder, modifier));

            public IEnumerable<StatModifier<T>> Of<T>(ICombatant combatant) where T : IModifiableStat =>
                _modifiers
                    .Where(m => combatant.Equipment.Values.Contains(m.Holder) || combatant.Affects.Contains(m.Holder))
                    .Select(m => m.Modifier)
                    .OfType<StatModifier<T>>();
        }

        public static class Probe
        {
            public static int Read(RulesContent rules, ICombatant combatant, ObjectInstance charm, Affect blessing)
            {
                var attached = new Attached();
                attached.Attach(charm, new StatModifier<Luck>(3));
                attached.Attach(blessing, new StatModifier<Luck>(2));
                return new EffectiveStats(rules, contributions: [attached]).Read<Luck>(combatant).Value;
            }
        }
        """;

    private static readonly RulesContent Rules =
        RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;

    [Fact]
    public void AStatInOneFile_IsFound_AndCountsGearAndAffectsOnce_WithinItsLimit()
    {
        var build = StatCompilation.Of(("Luck.cs", Luck), ("Probe.cs", Probe));
        Assert.Empty(build.Errors);
        var fixture = build.Load();
        var read = fixture.GetType("Fixture.Probe")!.GetMethod("Read")!;

        var player = new PlayerState(1, "Tester", 3001, level: 10, "warrior", "human", sex: 1);
        var mob = new MobInstance(1, new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            [], new StatBlock(10, 10, 10, 10, 10, 10), [], 40, 100, 0, [], null));
        foreach (var character in new ICombatant[] { player, mob })
        {
            var charm = LuckyCharm();
            var blessing = new Affect
            {
                Type = AffectType.Bless, Location = AffectLocation.None, Modifier = 0, DurationHours = 5
            };
            Equip(character, charm);
            character.AddAffects([blessing]);

            Assert.Equal(8, read.Invoke(null, [Rules, character, charm, blessing])); // 4 + 3 + 2 = 9, at most 8

            Unequip(character);
            Assert.Equal(6, read.Invoke(null, [Rules, character, charm, blessing]));
        }

        var found = (StatInfo?)fixture.GetType("Fixture.StatCatalog")!.GetMethod("Find")!.Invoke(null, ["luck"]);
        Assert.Equal(new StatInfo("luck", fixture.GetType("Fixture.Luck")!, Modifiable: true), found);
        Assert.Null(EliteMud.Application.StatCatalog.Find("luck"));
        Assert.All(EliteMud.Application.StatCatalog.All,
            stat => Assert.Equal(typeof(IStat).Assembly, stat.Stat.Assembly));
    }

    private static ObjectInstance LuckyCharm() => new(1, new ObjectDefinition(
        1, "charm", "a lucky charm", "A lucky charm lies here.", "Desc", "Worn",
        [], [], null, [], 1, 100, []));

    private static void Equip(ICombatant character, ObjectInstance item)
    {
        switch (character)
        {
            case PlayerState player:
                player.Equip(item, EquipmentSlot.Neck1);
                break;
            case MobInstance mob:
                mob.Equip(item, EquipmentSlot.Neck1);
                break;
        }
    }

    private static void Unequip(ICombatant character)
    {
        switch (character)
        {
            case PlayerState player:
                player.Unequip(EquipmentSlot.Neck1);
                break;
            case MobInstance mob:
                mob.Unequip(EquipmentSlot.Neck1);
                break;
        }
    }
}
