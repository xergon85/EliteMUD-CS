using EliteMud.Application.Commands;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>
/// Whoever is bashed is down until their next attack (docs/intents/57-bash-keeps-you-down.md), as those in the room read
/// it. Players may fight each other here, and there are ways out.
/// </summary>
public sealed class BashKeepsYouDownTests() : MobFight(RoomFlags.PkOk, waysOut: true)
{
    private const string Bashed = "An elite guard easily bashes you! [10]";
    private const string BashedByThor = "Thor easily bashes you! [10]";
    private const string GetsUp = "You regain your senses and scramble to your feet.";
    private const string WimpsOut = "You wimp out, and attempt to flee!";
    private const string CantFlee = "You are in pretty bad shape, unable to flee!";

    private static readonly SkillId SecondAttack = new(304);
    private static readonly SpellId MagicMissile = new(32);

    // ===== 1. In a fight =====

    [Fact]
    public async Task ABashedPlayer_GetsUpInsteadOfHerNextFirstAttack_AndThenAttacksAsUsual()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 100));
        var runa = OnHerFeet(game, guard);
        var onlooker = Player(game, "Onlooker");

        await Round(game);
        Assert.Equal(Bashed, runa.Lines().Last());
        Assert.Equal(Position.Sitting, runa.Context.Player.Position);
        onlooker.Lines();
        var hitPoints = guard.HitPoints;

        await Round(game);
        Assert.Equal(GetsUp, runa.Lines()[0]);
        Assert.Equal("Runa scrambles to her feet!", onlooker.Lines()[0]);
        Assert.Equal(hitPoints, guard.HitPoints);
        Assert.Equal(Position.Fighting, runa.Context.Player.Position);

        await Round(game);
        Assert.DoesNotContain(GetsUp, runa.Lines());
        Assert.True(guard.HitPoints < hitPoints);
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

    [Fact]
    public async Task TheSecondAttack_StillComesInTheRoundSheGetsUp()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 100));
        var runa = OnHerFeet(game, guard);
        runa.Context.Player.SetSkill(SecondAttack, 100);
        await Round(game);
        runa.Lines();
        var hitPoints = guard.HitPoints;
        Dice100.Then(1, 120, 1); // she gets her second attack

        await Round(game);

        var lines = runa.Lines();
        Assert.Equal(GetsUp, lines[0]);
        Assert.Single(lines.Skip(1), line => line.StartsWith("You ") && line.Contains("an elite guard"));
        Assert.True(guard.HitPoints < hitPoints);
    }

    // ===== 4. Hurt while she is down =====

    [Fact]
    public async Task HurtWhileSheIsDown_SheStaysDown_AndGetsUpOnce()
    {
        var game = Game();
        var orc = Orc(Bite);
        var guard = Guard(new Trigger(Bash, 100)); // the newest mob attacks first
        var runa = OnHerFeet(game, guard);
        orc.Fighting = runa.Context.Player;
        orc.Position = Position.Fighting;

        await Round(game);
        var lines = runa.Lines().TakeLast(2).ToList();
        Assert.Equal(Bashed, lines[0]);
        Assert.StartsWith("an orc ", lines[1]);
        Assert.True(runa.Context.Player.HitPoints < 990);
        Assert.Equal(Position.Sitting, runa.Context.Player.Position);

        await Round(game);
        Assert.Single(runa.Lines(), GetsUp);
        Assert.Equal(Position.Fighting, runa.Context.Player.Position);
    }

    // ===== 5. Wimpy =====

    [Fact]
    public async Task BelowHerWimpy_SheCantFleeFromTheGround_ButDoesOnHerFeet()
    {
        var game = Game();
        var thor = Basher(game); // attacks before her
        var runa = Runa(game);
        var onlooker = Player(game, "Onlooker");
        var player = runa.Context.Player;
        player.WimpyLevel = 995;
        player.Experience = 5000;

        await game.Type(thor, "bash runa");
        Assert.Equal([BashedByThor, WimpsOut, CantFlee], runa.Lines());
        Assert.Equal(["Thor easily bashes Runa."], onlooker.Lines());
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

    [Theory]
    [InlineData(Position.Sitting)]
    [InlineData(Position.Resting)]
    [InlineData(Position.Sleeping)]
    public async Task AnAggressiveMob_FindsHerDown_AndSheIsUpBeforeItsFirstBlow(Position before)
    {
        var game = Game();
        var guard = Guard(MobFlags.Aggressive);
        var runa = Runa(game);
        runa.Context.Player.Position = before;

        await game.Tick();
        Assert.Same(guard, runa.Context.Player.Fighting);
        Assert.Equal((1000, Position.Fighting), (runa.Context.Player.HitPoints, runa.Context.Player.Position));

        Dice100.Then(1, 20, 20, 1); // she hits, and it misses
        await game.Tick();
        Assert.Equal((1000, Position.Fighting), (runa.Context.Player.HitPoints, runa.Context.Player.Position));
        Assert.True(guard.HitPoints < 1000);
    }

    [Fact]
    public async Task AnAggressiveMob_WhoseFirstBlowIsABash_PutsHerDownAgain()
    {
        var game = Game();
        var guard = Guard(MobFlags.Aggressive, new Trigger(Bash, 100));
        var runa = Runa(game);
        runa.Context.Player.Position = Position.Sleeping;

        await game.Tick();
        await game.Tick();

        Assert.True(guard.HitPoints < 1000);
        Assert.Equal((990, Position.Sitting), (runa.Context.Player.HitPoints, runa.Context.Player.Position));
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
    public async Task WhenTheGuardIsGone_SheStandsUp()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 100));
        var runa = OnHerFeet(game, guard);
        await Round(game);
        Assert.Equal(Position.Sitting, runa.Context.Player.Position);

        World.Population.Leave(guard);

        Assert.Null(runa.Context.Player.Fighting);
        Assert.Equal(Position.Standing, runa.Context.Player.Position);
    }

    /// <summary>With 1000 hit points, and in no fight.</summary>
    private TestConnection Runa(TestGame game)
    {
        var runa = Player(game, "Runa", hitPoints: 1000);
        runa.Context.Player.Sex = 2;
        return runa;
    }

    /// <summary>In a fight with the mob, and hitting back.</summary>
    private TestConnection OnHerFeet(TestGame game, MobInstance mob)
    {
        var runa = Runa(game, mob, hitPoints: 1000);
        runa.Context.Player.Sex = 2;
        runa.Context.Player.Position = Position.Fighting;
        return runa;
    }
}
