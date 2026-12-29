using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>What everyone in the room reads of a blow: its own word, in the right form (docs/intents/51-damage-type.md).</summary>
public sealed class DamageTypeMessageTests : IDisposable
{
    private const int Pit = 3;

    // Melee dice: a natural 20 always hits, a natural 1 never does
    private const int Hit = 20;
    private const int Miss = 1;

    private readonly ZoneFolder _zones = new();
    private readonly WorldState _world = new(
        new WorldDefinition(new Dictionary<int, RoomDefinition>
        {
            [Pit] = new(Pit, "Pit", "Blood.", new List<ExitDefinition>(), RoomFlags.PkOk)
        }),
        new Dictionary<int, MobDefinition>(),
        new Dictionary<int, ObjectDefinition>(),
        new Dictionary<int, List<MobInstance>> { [Pit] = [] },
        new Dictionary<int, List<ObjectInstance>> { [Pit] = [] },
        new List<ZoneDefinition>());

    public void Dispose() => _zones.Dispose();

    /// <summary>
    /// Thor swings the real long sword for 9 (1d8 rolling 8, and 1 for strength), which is a scratch or the strongest
    /// blow there is by how much the troll can take.
    /// </summary>
    [Theory]
    [InlineData(Miss, 100, "Your slash misses Troll and you nearly cut off your own leg.",
        "Thor waves his weapon like a feather duster, missing you entirely. [100/100 HP]",
        "Thor misses Troll with a slash, nearly hitting you.")]
    [InlineData(Hit, 600, "You scratch Troll as you slash them.",
        "Thor scratches you as they slash you. [591/600 HP]", "Thor scratches Troll with their slash.")]
    [InlineData(Hit, 200, "You slash Troll hard.",
        "Thor slashes you hard. [191/200 HP]", "Thor slashes Troll hard.")]
    [InlineData(Hit, 10, "You PAINT THE WALLS with Troll's head with your mindblowing slash!!!",
        "Thor PAINTS THE WALLS with your head with their mindblowing slash!!! [1/10 HP]",
        "Thor PAINTS THE WALLS WITH Troll's head with their mindblowing slash!!!")]
    public async Task ALongSword_Slashes(int roll, short hitPoints, string toThor, string toTroll, string toFreja)
    {
        using var game = new TestGame(_world, new FixedRandom(roll));
        using var thor = game.Connect(Player(1, "Thor", 100));
        using var troll = game.Connect(Player(2, "Troll", hitPoints));
        using var freja = game.Connect(Player(3, "Freja", 100));
        var sword = _zones.With(ItemModifierContentTests.RealObject(3022)).Load(3022);
        thor.Context.Player.Equip(new ObjectInstance(1, sword), EquipmentSlot.Wield);

        await game.Type(thor, "kill troll");

        // What follows the blow isn't about its word
        Assert.Equal(toThor, thor.Lines()[0]);
        Assert.Equal(toTroll, troll.Lines()[0]);
        Assert.Equal(toFreja, freja.Lines()[0]);
    }

    /// <summary>However hard the blow, only the word differs from a hit's.</summary>
    [Fact]
    public void EveryLine_HasTheWord_AndSaysHowHardAsForAHit()
    {
        foreach (var damage in new[] { 1, 10, 20, 30, 50, 80, 130, 210, 340, 550, 890 })
        {
            foreach (var perspective in Enum.GetValues<MessagePerspective>())
            {
                var hit = Line(DamageType.Hit);
                Assert.Contains("hit", hit);
                Assert.DoesNotContain("$", hit.Replace("$n", "").Replace("$N", "")); // the names are filled in when it is told
                Assert.Equal(hit.Replace("hits", "slashes").Replace("hit", "slash"), Line(DamageType.Slash));

                string Line(DamageType blow) => CombatMessageFormatter.FormatCombatMessage(
                    damage, victimMaxHp: 1000, blow, perspective);
            }
        }
    }

    /// <summary>Bare hands: the victim reads "as they hit you", not "as they hits you".</summary>
    [Fact]
    public void AScratch_IsInTheRightForm() =>
        Assert.Equal("#R$n scratches you as they hit you.#N", CombatMessageFormatter.FormatCombatMessage(
            10, victimMaxHp: 1000, DamageType.Hit, MessagePerspective.ToVict));

    private static PlayerState Player(int id, string name, short hitPoints) =>
        new(id, name, Pit, level: 10, "warrior", "human", sex: Sex.Male)
        {
            MaxHitPoints = hitPoints, HitPoints = hitPoints, Movement = 100
        };
}
