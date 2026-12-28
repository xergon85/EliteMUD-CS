using EliteMud.Application.Commands;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>
/// A mob gives the blows its file says (docs/intents/53-mob-attacks.md), as the player it fights reads it: the line
/// drawn, and the round after Thor has bashed it.
/// </summary>
public sealed class MobTriggerOrBlowTests : MobFight
{
    private const int Soulhunter = 24006;

    // ===== Its blow =====

    /// <summary>6d20+30 is 150 at most, and a strength of 18 adds 2. The sword adds its own 1d4, and it still bites.</summary>
    [Theory]
    [InlineData(false, "A wolf bites you hard. [3848/4000 HP]")]
    [InlineData(true, "A wolf bites you hard. [3844/4000 HP]")]
    public async Task AWolfFromAZoneFile_Bites_WithItsFilesDice(bool sword, string read)
    {
        using var zones = new ZoneFolder();
        zones.With([], ["""
            { "Id": 3098, "Name": "wolf", "ShortDescription": "a wolf", "Level": 20, "Race": "Hound",
              "Stats": { "Strength": 18 },
              "Attacks": [{ "Type": "bite", "Chance": 100, "DamageDice": "6d20+30" }] }
            """], []);
        var wolf = Enter(Assert.Single(ContentLoader.LoadFromZoneFiles(zones.Zones).Mobs));
        if (sword)
        {
            wolf.Equip(Item("Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 4, DamageType.Slash, 0) }),
                EquipmentSlot.Wield);
        }

        var game = Game();
        var runa = Runa(game, wolf, hitPoints: 4000);

        await Round(game);

        Assert.Equal([read], runa.Lines());
    }

    /// <summary>Its word and its dice come from the same line: 4 for the claw, 12 for the bite.</summary>
    [Theory]
    [InlineData(50, "An orc claws you hard. [96/100 HP]")]
    [InlineData(51, "An orc bites you extremely hard. [88/100 HP]")]
    public async Task TheDrawnBlow_IsTheOneGiven(int roll, string read)
    {
        var game = Game();
        var runa = Runa(game, Orc(Claw, Bite));
        Draw(roll);

        await Round(game);

        Assert.Equal([read], runa.Lines());
    }

    /// <summary>
    /// The real one has bite 10 and sting 70, and the bite also has the 20 that are left. It knows how to circle, but the
    /// game doesn't have that yet, so its trigger isn't rolled. Its bite does 150 and its sting 110, and its strength
    /// adds 7.
    /// </summary>
    [Theory]
    [InlineData(10, "The soulhunter bites you hard. [3843/4000 HP]")]
    [InlineData(11, "The soulhunter stings you. [3883/4000 HP]")]
    [InlineData(80, "The soulhunter stings you. [3883/4000 HP]")]
    [InlineData(81, "The soulhunter bites you hard. [3843/4000 HP]")]
    public async Task TheRealSoulhunter_BitesAndStings(int roll, string read)
    {
        var game = Game();
        var runa = Runa(game, Enter(RealWorld.State.MobDefinitions[Soulhunter]), hitPoints: 4000);
        Draw(roll);

        await Round(game);

        Assert.Equal([read], runa.Lines());
        Assert.Equal(1, Dice100.Rolls(1, 100));
    }

    [Fact]
    public async Task ASpell_BecomesItsFirstBlow()
    {
        var game = Game();
        var runa = Runa(game, Orc(
            new MobAttack.CastSpell(20, new SpellId(28), new MobAttack.SpellNumbers(6, "1d0+75")), Claw));
        Draw(20);

        await Round(game);

        Assert.Equal(["An orc claws you hard. [96/100 HP]"], runa.Lines());
    }

    // ===== After Thor's bash =====

    [Fact]
    public async Task AMobThorBashes_ScramblesToItsFeet_AndAttacksInTheRoundAfter()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Basher(game);

        await game.Type(thor, "bash orc");
        Assert.Equal(["You easily bash an orc.", "Your bash at an orc sends it sprawling! [10]"], thor.Lines());
        Assert.Equal(Position.Sitting, orc.Position);

        await Round(game);
        Assert.Equal(Position.Fighting, orc.Position);
        Assert.Contains("An orc scrambles to its feet!", thor.Lines());
        Assert.Equal(1000, thor.Context.Player.HitPoints);

        await Round(game);
        Assert.Equal(988, thor.Context.Player.HitPoints);
    }

    /// <summary>Bashing doesn't keep a mob from ever hitting back.</summary>
    [Fact]
    public async Task AMobThorBashesAsOftenAsHeCan_AttacksInEveryOtherRound()
    {
        var game = Game();
        Orc(Bite);
        var thor = Basher(game);
        var player = thor.Context.Player;
        var bashes = 0;
        var attacked = new List<bool>();

        for (var round = 0; round < 20; round++)
        {
            if (player.WaitState == 0)
            {
                await game.Type(thor, "bash orc");
                Assert.Contains("Your bash at an orc sends it sprawling! [10]", thor.Lines());
                bashes++;
            }

            var before = player.HitPoints;
            await Round(game);
            attacked.Add(player.HitPoints < before);
        }

        Assert.Equal(10, bashes);
        Assert.Equal(Enumerable.Range(0, 20).Select(round => round % 2 == 1), attacked);
    }

    // ===== Dice too large for any hit =====

    /// <summary>
    /// With a strength bonus, and doubled against someone asleep. All but the first come to the most that is accepted.
    /// </summary>
    [Theory]
    [InlineData("1500000000")]
    [InlineData("2147483647")]
    [InlineData("1d2147483646+1")]
    [InlineData("32767d65536+65535")]
    public async Task TheLargestDice_AreCappedLikeAnyHit(string dice)
    {
        var game = Game();
        var orc = Orc(new MobAttack.Blow(100, DamageType.Bite, Dice.Parse(dice)!));
        var strong = Enter(orc.Definition with { Stats = orc.Definition.Stats with { Strength = 18 } });
        var runa = Runa(game, strong, hitPoints: 4000);
        runa.Context.Player.Position = Position.Sleeping;

        await Round(game);

        Assert.Equal(3500, runa.Context.Player.HitPoints);
    }

    // ===== The first attack =====

    /// <summary>One draw, in the same place as in the rounds that follow.</summary>
    [Theory]
    [InlineData(50, "An orc claws you hard. [96/100 HP]")]
    [InlineData(51, "An orc bites you extremely hard. [88/100 HP]")]
    public void AMobThatStartsAFight_DrawsTheSameWay(int roll, string read)
    {
        var game = Game();
        var orc = Orc(Claw, Bite);
        var runa = Player(game, "Runa");
        Draw(roll);

        game.Run<KillCommand>(orc, "runa");

        Assert.Contains(read, runa.Lines());
        Assert.Same(runa.Context.Player, orc.Fighting);
        Assert.Equal(1, Dice100.Rolls(1, 100));
    }
}
