using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Stats;

/// <summary>
/// A stat the game doesn't have, written in one file and built with the generator in an assembly of its own: it is
/// found, wired and read like the game's own, and never enters the game's catalog (docs/intents/21-stat-foundation.md).
/// </summary>
public sealed class OneFileStatTests
{
    /// <summary>A location code no stat of the game's uses, for Luck's gear and affects.</summary>
    private const AffectLocation LuckLocation = (AffectLocation)90;

    private const string Luck = """
        using System;
        using EliteMud.Application.Stats;
        using EliteMud.Application.World;
        using EliteMud.Game;

        namespace Fixture;

        public sealed partial class Luck : IModifiableStat
        {
            public static string Key => "luck";

            public static AffectLocation Location => (AffectLocation)90;

            public static int Base(PlayerState player) => 4;

            public static int Base(MobInstance mob) => 4;

            public static int Limit(int value, ICombatant combatant, RulesContent rules) => Math.Min(value, 8);
        }

        public static class Probe
        {
            public static int Read(EffectiveStats stats, ICombatant combatant) => stats.Read<Luck>(combatant).Value;
        }
        """;

    private static readonly RulesContent Rules =
        RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;

    [Fact]
    public void AStatInOneFile_IsFound_AndCountsGearAndAffectsOnce_WithinItsLimit()
    {
        var build = StatCompilation.Of(("Luck.cs", Luck));
        Assert.Empty(build.Errors);
        var fixture = build.Load();
        var read = fixture.GetType("Fixture.Probe")!.GetMethod("Read")!;
        var stats = new EffectiveStats(Rules);

        var player = new PlayerState(1, "Tester", 3001, level: 10, "warrior", "human", sex: 1);
        var mob = new MobInstance(1, new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            [], new StatBlock(10, 10, 10, 10, 10, 10), [], 40, 100, 0, [], null));
        foreach (var character in new ICombatant[] { player, mob })
        {
            Equip(character, LuckyCharm());
            character.AddAffects([new Affect
            {
                Type = AffectType.Bless, Location = LuckLocation, Modifier = 2, DurationHours = 5
            }]);

            Assert.Equal(8, read.Invoke(null, [stats, character])); // 4 + 3 + 2 = 9, at most 8

            Unequip(character);
            Assert.Equal(6, read.Invoke(null, [stats, character]));
        }

        var found = (StatInfo?)fixture.GetType("Fixture.StatCatalog")!.GetMethod("Find")!.Invoke(null, ["luck"]);
        Assert.Equal(new StatInfo("luck", fixture.GetType("Fixture.Luck")!, Modifiable: true), found);
        Assert.Null(EliteMud.Application.StatCatalog.Find("luck"));
        Assert.All(EliteMud.Application.StatCatalog.All,
            stat => Assert.Equal(typeof(IStat).Assembly, stat.Stat.Assembly));
    }

    private static ObjectInstance LuckyCharm() => new(1, new ObjectDefinition(
        1, "charm", "a lucky charm", "A lucky charm lies here.", "Desc", "Worn",
        [], [], null, [], 1, 100, [new ObjectAffect(LuckLocation, 3)]));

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
