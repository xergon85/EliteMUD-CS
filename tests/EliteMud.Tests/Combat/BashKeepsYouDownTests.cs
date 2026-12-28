using EliteMud.Application.Commands;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>
/// Whoever is bashed is down until they get up in the round (docs/intents/57-bash-keeps-you-down.md and
/// 58-one-round-for-everyone.md), as those in the room read it. Players may fight each other here, and there are ways out.
/// </summary>
public sealed class BashKeepsYouDownTests() : MobFight(RoomFlags.PkOk, waysOut: true)
{
    private const string Bashed = "An elite guard sends you sprawling with a powerful bash! [10]";
    private const string BashedByThor = "Thor sends you sprawling with a powerful bash! [10]";
    private const string GetsUp = "You regain your senses and scramble to your feet.";
    private const string WimpsOut = "You wimp out, and attempt to flee!";
    private const string CantFlee = "You are in pretty bad shape, unable to flee!";

    private static readonly SkillId SecondAttack = new(304);
    private static readonly SkillId ThirdAttack = new(326);
    private static readonly SkillId FourthAttack = new(327);
    private static readonly SpellId MagicMissile = new(32);

    // ===== 1. In a fight =====

    /// <summary>The guard goes first, so its bash costs her the attack of the pass it comes in, and she gets up in the next.</summary>
    [Fact]
    public async Task ABashedPlayer_LosesHerFirstAttack_GetsUp_AndAttacksAsUsualInTheNextRound()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 100));
        var runa = OnHerFeet(game, guard);
        var onlooker = Player(game, "Onlooker");

        await Round(game);
        Assert.Equal([Bashed, GetsUp], runa.Lines());
        Assert.Equal(
            [
                "An elite guard easily bashes Runa.", "An elite guard sends Runa sprawling with a powerful bash!",
                "Runa scrambles to her feet!"
            ],
            onlooker.Lines());
        Assert.Equal(1000, guard.HitPoints);
        Assert.Equal(Position.Fighting, runa.Context.Player.Position);

        await Round(game);
        Assert.DoesNotContain(GetsUp, runa.Lines());
        Assert.True(guard.HitPoints < 1000);
    }

    // ===== 2. The bash starts the fight =====

    [Theory]
    [InlineData(Position.Standing)]
    [InlineData(Position.Sitting)]
    [InlineData(Position.Resting)]
    [InlineData(Position.Sleeping)]
    public async Task ABashThatStartsTheFight_KeepsHerDownToo(Position before)
    {
        var game = Game();
        var thor = Basher(game);
        var runa = Runa(game);
        runa.Context.Player.Position = before;

        await game.Type(thor, "bash runa");
        Assert.Equal([BashedByThor], runa.Lines());
        Assert.Equal(Position.Sitting, runa.Context.Player.Position);
        Assert.Same(thor.Context.Player, runa.Context.Player.Fighting);

        await Round(game);
        Assert.Contains(GetsUp, runa.Lines());
        Assert.Equal(1000, thor.Context.Player.HitPoints);

        await Round(game);
        Assert.DoesNotContain(GetsUp, runa.Lines());
        Assert.True(thor.Context.Player.HitPoints < 1000);
    }

    // ===== 3. The extra attacks =====

    /// <summary>Bashed between two rounds she loses the first pass and gets up in the second, whether it had an attack or not.</summary>
    [Fact]
    public async Task TheThirdAndFourthAttacks_StillComeInTheRoundSheGetsUp()
    {
        var game = Game();
        var thor = Basher(game);
        var runa = Runa(game);
        foreach (var skill in new[] { SecondAttack, ThirdAttack, FourthAttack })
        {
            runa.Context.Player.SetSkill(skill, 100);
        }

        await game.Type(thor, "bash runa");
        runa.Lines();
        Dice100.Forget();
        Dice100.Then(1, 120, 1).Then(1, 140, 1).Then(1, 160, 1);

        await Round(game);

        var hers = runa.Lines().Where(line => line.StartsWith("You ")).ToList();
        Assert.Equal(3, hers.Count);
        Assert.Equal(GetsUp, hers[0]);
        Assert.All(hers.Skip(1), line => Assert.Contains("Thor", line));
        Assert.Equal((0, 1, 1), (Dice100.Rolls(1, 120), Dice100.Rolls(1, 140), Dice100.Rolls(1, 160)));
    }

    // ===== 4. Hurt while she is down =====

    [Fact]
    public async Task HurtWhileSheIsDown_SheStaysDown_AndGetsUpOnce()
    {
        var game = Game();
        var orc = Orc(Bite);
        var guard = Guard(new Trigger(Bash, 100));
        var runa = OnHerFeet(game, orc);
        guard.Fighting = runa.Context.Player; // joined last, and goes first
        guard.Position = Position.Fighting;

        await Round(game);
        var lines = runa.Lines();
        Assert.Equal(3, lines.Count);
        Assert.Equal(Bashed, lines[0]);
        Assert.StartsWith("An orc ", lines[1]);
        Assert.Equal(GetsUp, lines[2]);
        Assert.True(runa.Context.Player.HitPoints < 990);

        await Round(game);
        Assert.DoesNotContain(GetsUp, runa.Lines());
        Assert.Equal(Position.Fighting, runa.Context.Player.Position);
    }

    // ===== 5. Wimpy =====

    [Fact]
    public async Task BelowHerWimpy_SheCantFleeFromTheGround_ButDoesOnHerFeet()
    {
        var game = Game();
        var thor = Basher(game); // hits her in the pass she loses, before she gets up
        var runa = Runa(game);
        var onlooker = Player(game, "Onlooker");
        var player = runa.Context.Player;
        player.WimpyLevel = 995;
        player.Experience = 5000;

        await game.Type(thor, "bash runa");
        Assert.Equal([BashedByThor, WimpsOut, CantFlee], runa.Lines());
        Assert.Equal(["Thor easily bashes Runa.", "Thor sends Runa sprawling with a powerful bash!"], onlooker.Lines());
        Assert.Equal((Yard, 5000), (player.RoomId, player.Experience));

        await Round(game);
        var lines = runa.Lines();
        Assert.Equal([WimpsOut, CantFlee, GetsUp], lines.Skip(1).Take(3));
        Assert.DoesNotContain(onlooker.Lines(), line => line.Contains("panics"));
        Assert.Equal(Yard, player.RoomId);

        await Round(game);
        Assert.Contains("You flee head over heels.", runa.Lines());
        Assert.Equal(Alley, player.RoomId);
    }

    // ===== 6. An ordinary attack =====

    [Theory]
    [InlineData("kill runa", Position.Sitting)]
    [InlineData("kill runa", Position.Resting)]
    [InlineData("kill runa", Position.Sleeping)]
    [InlineData("kick runa", Position.Sitting)]
    [InlineData("kick runa", Position.Resting)]
    [InlineData("kick runa", Position.Sleeping)]
    [InlineData("cast 'magic missile' runa", Position.Sitting)]
    [InlineData("cast 'magic missile' runa", Position.Resting)]
    [InlineData("cast 'magic missile' runa", Position.Sleeping)]
    public async Task AnotherAttackThatStartsTheFight_GetsHerUpAtOnce(string line, Position before)
    {
        var game = Game();
        var thor = Basher(game);
        thor.Context.Player.SetSkill(Kick, 100);
        thor.Context.Player.SetSpell(MagicMissile, 100);
        var runa = Runa(game);
        runa.Context.Player.Position = before;

        await game.Type(thor, line);
        Assert.True(runa.Context.Player.HitPoints < 1000);
        Assert.Equal(Position.Fighting, runa.Context.Player.Position);

        await Round(game);
        Assert.DoesNotContain(GetsUp, runa.Lines());
        Assert.True(thor.Context.Player.HitPoints < 1000);
    }

    // ===== 7. An aggressive mob =====

    /// <summary>A bite of 12, and twice that asleep. In the round she goes first, and the guard gets into position.</summary>
    [Theory]
    [InlineData(Position.Sitting, 988)]
    [InlineData(Position.Resting, 988)]
    [InlineData(Position.Sleeping, 976)]
    public async Task AnAggressiveMob_FindsHerDown_AndSheIsUpAfterItsFirstBlow(Position before, int hitPoints)
    {
        var game = Game();
        var guard = Guard(MobFlags.Aggressive);
        var runa = Runa(game);
        runa.Context.Player.Position = before;

        await game.Tick();
        Assert.Contains("bite", Assert.Single(runa.Lines()));
        Assert.Same(guard, runa.Context.Player.Fighting);
        Assert.Equal((hitPoints, Position.Fighting), (runa.Context.Player.HitPoints, runa.Context.Player.Position));

        await game.Tick();
        Assert.DoesNotContain(GetsUp, runa.Lines());
        Assert.Equal((hitPoints, Position.Fighting), (runa.Context.Player.HitPoints, runa.Context.Player.Position));
        Assert.True(guard.HitPoints < 1000);
    }

    /// <summary>She loses the first pass of the round, and gets up in the second.</summary>
    [Fact]
    public async Task AnAggressiveMob_WhoseFirstBlowIsABash_KeepsHerDown()
    {
        var game = Game();
        var guard = Guard(MobFlags.Aggressive, new Trigger(Bash, 100));
        var runa = Runa(game);
        runa.Context.Player.Position = Position.Sleeping;

        await game.Tick();
        Assert.Equal([Bashed], runa.Lines());
        Assert.Equal((990, Position.Sitting), (runa.Context.Player.HitPoints, runa.Context.Player.Position));

        await game.Tick();
        Assert.Equal([GetsUp], runa.Lines());
        Assert.Equal((1000, 990), (guard.HitPoints, runa.Context.Player.HitPoints));
    }

    // ===== 8. A bash that fails =====

    [Fact]
    public async Task ThorWhoFailsHisBash_StaysDownWhenHurt_AndGetsUpInsteadOfHisFirstAttack()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Basher(game);
        thor.Context.Player.SetSkill(Bash, 0);
        await game.Type(thor, "bash orc");
        Assert.Equal(Position.Sitting, thor.Context.Player.Position);

        game.Run<KillCommand>(Orc(Bite), "thor");
        Assert.True(thor.Context.Player.HitPoints < 1000);
        Assert.Equal(Position.Sitting, thor.Context.Player.Position);
        thor.Lines();

        await Round(game);
        Assert.Contains(GetsUp, thor.Lines());
        Assert.Equal(1000, orc.HitPoints);

        await Round(game);
        Assert.True(orc.HitPoints < 1000);
    }

    // ===== 9. A bash that nearly kills =====

    [Theory]
    [InlineData(10, Position.Stunned, "You're stunned, but will probably regain consciousness again.")]
    [InlineData(5, Position.Incapacitated, "You are incapacitated and will slowly die, if not aided.")]
    [InlineData(2, Position.MortallyWounded, "You are mortally wounded, and will die soon, if not aided.")]
    public async Task ABashThatNearlyKills_LeavesHerAsHerHitPointsSay(int hitPoints, Position after, string read)
    {
        var game = Game();
        var thor = Basher(game);
        var runa = Runa(game);
        runa.Context.Player.HitPoints = (short)hitPoints;
        runa.Context.Player.WimpyLevel = 100;

        await game.Type(thor, "bash runa");

        Assert.Equal([BashedByThor, read], runa.Lines());
        Assert.Equal(after, runa.Context.Player.Position);
    }

    // ===== 10. The fight ends =====

    [Fact]
    public async Task WhenThorIsGone_SheStandsUp()
    {
        var game = Game();
        var thor = Basher(game);
        var runa = Runa(game);
        await game.Type(thor, "bash runa");
        Assert.Equal(Position.Sitting, runa.Context.Player.Position);

        World.Population.Leave(thor.Context.Player);

        Assert.Null(runa.Context.Player.Fighting);
        Assert.Equal(Position.Standing, runa.Context.Player.Position);
    }

    /// <summary>With 1000 hit points, and in no fight.</summary>
    private TestConnection Runa(TestGame game)
    {
        var runa = Player(game, "Runa", hitPoints: 1000);
        runa.Context.Player.Sex = Sex.Female;
        return runa;
    }

    /// <summary>In a fight with the mob, and hitting back.</summary>
    private TestConnection OnHerFeet(TestGame game, MobInstance mob)
    {
        var runa = Runa(game, mob, hitPoints: 1000);
        runa.Context.Player.Sex = Sex.Female;
        runa.Context.Player.Movement = 100;
        return runa;
    }
}
