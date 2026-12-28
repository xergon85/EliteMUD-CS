using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
namespace EliteMud.Tests.Stats;

/// <summary>
/// Strength owns its base and its limits; gear and affects count while they last, whichever goes first, and the base
/// never changes. A troll's maximum is 20, a human's 18; a mob's and an unknown race's 25.
/// </summary>
public sealed class StrengthTests
{
    private static readonly RulesContent Rules =
        RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;

    private readonly EffectiveStats _stats = new(Rules);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GearAndAnAffect_CountUntilTheyGo_WhicheverGoesFirst(bool affectExpiresFirst)
    {
        var player = new PlayerState(1, "Tester", 3001, level: 10, "warrior", "troll", sex: Sex.Male) { Strength = 13 };
        player.Equip(Gauntlets(7), EquipmentSlot.Hands);
        player.AddAffect(StrengthAffect(5, hoursLeft: 0)); // gone on the next tick

        Assert.Equal(20, Read(player)); // 13 + 7 + 5 = 25, at most 20

        if (affectExpiresFirst)
        {
            player.TickAffects();
            Assert.Equal(20, Read(player));
            player.Unequip(EquipmentSlot.Hands);
        }
        else
        {
            player.Unequip(EquipmentSlot.Hands);
            Assert.Equal(18, Read(player));
            player.TickAffects();
        }

        Assert.Empty(player.Affects);
        Assert.Equal(13, Read(player));
        Assert.Equal(13, player.Strength);
    }

    [Fact]
    public void Strength_NeverGoesBelow0()
    {
        var player = new PlayerState(1, "Tester", 3001, level: 10, "warrior", "human", sex: Sex.Male) { Strength = 3 };
        player.AddAffect(StrengthAffect(-10, hoursLeft: 5));

        Assert.Equal(0, Read(player));
    }

    [Fact]
    public void AMobsAndAnUnknownRacesStrength_StopAt25()
    {
        var mob = new MobInstance(1, new MobDefinition(
            100, "ogre", "an ogre", "An ogre is here.", "Desc", 20, "Giant", "None",
            [], new StatBlock(20, 10, 10, 10, 10, 10), [], 40, 100, 0, [], null));
        var stranger = new PlayerState(1, "Tester", 3001, level: 10, "warrior", "no-such-race", sex: Sex.Male)
        {
            Strength = 20
        };

        foreach (var character in new ICombatant[] { mob, stranger })
        {
            character.AddAffect(StrengthAffect(10, hoursLeft: 5));
            Assert.Equal(25, Read(character));
        }
    }

    private int Read(ICombatant character) => _stats.Read<Strength>(character).Value;

    private static ObjectInstance Gauntlets(int strength) => new(1, new ObjectDefinition(
        1, "gauntlets", "some gauntlets", "Some gauntlets lie here.", "Desc", "Armor",
        [], [], null, [], 10, 100, [new StatModifier<Strength>(strength)]));

    private static Affect StrengthAffect(int modifier, int hoursLeft) =>
        TestAffects.Lasting(hoursLeft, new StatModifier<Strength>(modifier));
}
