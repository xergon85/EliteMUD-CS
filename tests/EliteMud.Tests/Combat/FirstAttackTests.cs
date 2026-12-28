using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>
/// How a mob starts a fight by itself (docs/intents/59-every-fight-starts-with-a-blow.md), as those in the room read it.
/// Its bite does 12. There are ways out. A first attack that is a bash, and a victim who is asleep, are in
/// <see cref="BashKeepsYouDownTests"/>.
/// </summary>
public sealed class FirstAttackTests() : MobFight(waysOut: true)
{
    private const string Hey = "'Hey!  You're the fiend that attacked me!!!', exclaims an orc.";

    // ===== 2. An aggressive mob =====

    [Fact]
    public async Task AnAggressiveMob_GivesABlowAtOnce_AndThorGoesFirstInTheNextRound()
    {
        var game = Game();
        var orc = Orc(MobFlags.Aggressive | MobFlags.AggressiveGood);
        var thor = Good(game, "Thor");
        var onlooker = Player(game, "Onlooker");

        await MobsDecide(game);
        Assert.Contains("bite", Assert.Single(thor.Lines()));
        Assert.StartsWith("An orc ", Assert.Single(onlooker.Lines()));
        Assert.Equal(988, thor.Context.Player.HitPoints);
        Assert.Same(orc, thor.Context.Player.Fighting);
        Assert.Same(thor.Context.Player, orc.Fighting);
        Assert.Equal((Position.Standing, 0), (orc.Position, orc.WaitState));

        await Round(game); // the orc gets into position, and nobody reads it
        Assert.StartsWith("Thor ", Assert.Single(onlooker.Lines()));
        Assert.Equal(Position.Fighting, orc.Position);

        await Round(game);
        var read = onlooker.Lines();
        Assert.Equal(2, read.Count);
        Assert.StartsWith("Thor ", read[0]);
        Assert.StartsWith("An orc ", read[1]);
    }

    [Fact]
    public async Task AnAggressiveMob_ThatMisses_HasStartedTheFightToo()
    {
        var game = Game();
        var orc = Orc(MobFlags.Aggressive);
        var thor = Good(game, "Thor");
        Dice100.Then(1, 20, 1);

        await MobsDecide(game);

        Assert.Contains("but misses", Assert.Single(thor.Lines()));
        Assert.Equal(1000, thor.Context.Player.HitPoints);
        Assert.Same(orc, thor.Context.Player.Fighting);
        Assert.Same(thor.Context.Player, orc.Fighting);
    }

    // ===== 4. The first blow ends it =====

    [Fact]
    public async Task AFirstBlowThatKills_LeavesNobodyFighting()
    {
        var game = Game();
        var orc = Orc(MobFlags.Aggressive | MobFlags.AggressiveGood);
        var runa = Good(game, "Runa");
        var onlooker = Player(game, "Onlooker");
        runa.Context.Player.HitPoints = 1;
        runa.Context.Player.Position = Position.Sleeping;

        await MobsDecide(game);

        var read = runa.Lines();
        Assert.Contains("snaps its teeth into your throat", read[0]);
        Assert.Contains("You are dead!  Sorry...", read);
        Assert.Equal(
            ["Runa is dead!  R.I.P.", "Your blood freezes as you hear Runa's death cry."], onlooker.Lines().TakeLast(2));
        Assert.DoesNotContain(runa.Context.Player, World.Population.Players);
        Assert.Null(orc.Fighting);
    }

    [Fact]
    public async Task AFirstBlowBelowHerWimpy_MakesHerFlee_AndSheSeesTheNewRoom()
    {
        var game = Game();
        var orc = Orc(MobFlags.Aggressive);
        var runa = Good(game, "Runa");
        runa.Context.Player.WimpyLevel = 995;

        await MobsDecide(game);

        var read = runa.Lines().ToList();
        Assert.Contains("bite", read[0]);
        Assert.True(read.IndexOf("You flee head over heels.") > 0);
        Assert.True(read.IndexOf("Alley") > read.IndexOf("You flee head over heels."));
        Assert.Equal((Alley, Yard), (runa.Context.Player.RoomId, orc.RoomId));
        Assert.Null(runa.Context.Player.Fighting);
        Assert.Null(orc.Fighting);
    }

    // ===== 6. Someone who already fights =====

    [Theory]
    [InlineData(Position.Fighting)]
    [InlineData(Position.Sitting)]
    public async Task ATrollThatAttacksThor_GivesItsBlow_AndHeGoesOnFightingTheOrc(Position position)
    {
        var game = Game();
        var orc = Orc(MobFlags.None);
        var troll = Enter(Definition("troll", "a troll", Bite) with { ParsedFlags = MobFlags.Aggressive });
        var thor = Good(game, "Thor");
        thor.Context.Player.Fighting = orc;
        orc.Fighting = thor.Context.Player;
        thor.Context.Player.Position = position;

        await MobsDecide(game);

        Assert.StartsWith("A troll ", Assert.Single(thor.Lines()));
        Assert.Same(thor.Context.Player, troll.Fighting);
        Assert.Same(orc, thor.Context.Player.Fighting);
        Assert.Equal(position, thor.Context.Player.Position);
    }

    // ===== 7. A mob that remembers =====

    [Fact]
    public async Task AMobThatRemembersThor_SaysSoToTheRoom_AndThenHits()
    {
        var game = Game();
        var orc = Orc(MobFlags.Memory);
        var thor = Good(game, "Thor");
        var onlooker = Player(game, "Onlooker");
        orc.RememberPlayer(thor.Context.Player.Id);

        await MobsDecide(game);

        foreach (var read in new[] { thor.Lines(), onlooker.Lines() })
        {
            Assert.Equal(2, read.Count);
            Assert.Equal(Hey, read[0]);
            Assert.Contains("bite", read[1]);
        }

        Assert.Same(thor.Context.Player, orc.Fighting);
        Assert.Equal(0, orc.WaitState);
    }

    /// <summary>She is in the alley when the lines are sent, and still reads what was said before the blow.</summary>
    [Fact]
    public async Task WhoFleesFromTheMobThatRemembers_ReadsWhatItSaidFirst()
    {
        var game = Game();
        var orc = Orc(MobFlags.Memory);
        var runa = Good(game, "Runa");
        runa.Context.Player.WimpyLevel = 995;
        orc.RememberPlayer(runa.Context.Player.Id);

        await MobsDecide(game);

        Assert.Equal(Hey, runa.Lines()[0]);
        Assert.Equal(Alley, runa.Context.Player.RoomId);
        Assert.Null(orc.Fighting);
    }

    [Fact]
    public async Task AnAggressiveMobThatAlsoRemembers_StartsOneFight_WithOneBlow()
    {
        var game = Game();
        var orc = Orc(MobFlags.Aggressive | MobFlags.Memory);
        var thor = Good(game, "Thor");
        orc.RememberPlayer(thor.Context.Player.Id);

        await MobsDecide(game);

        Assert.Contains("bite", Assert.Single(thor.Lines()));
        Assert.Equal(988, thor.Context.Player.HitPoints);
    }

    private static Task MobsDecide(TestGame game) =>
        game.Service<GameTickService>().ProcessMobAiAsync(CancellationToken.None);

    private MobInstance Orc(MobFlags flags) => Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = flags });

    /// <summary>With 1000 hit points. A mob that is aggressive to the good leaves the others in the room alone.</summary>
    private TestConnection Good(TestGame game, string name)
    {
        var player = Player(game, name, hitPoints: 1000);
        player.Context.Player.Alignment = 500;
        return player;
    }
}

/// <summary>Nobody may fight here, and a mob that would says and does nothing.</summary>
public sealed class FirstAttackInALawfulRoomTests() : MobFight(RoomFlags.Lawful)
{
    [Theory]
    [InlineData(MobFlags.Aggressive)]
    [InlineData(MobFlags.Memory)]
    [InlineData(MobFlags.Aggressive | MobFlags.Memory)]
    public async Task AMobThatWouldAttack_SaysAndDoesNothing(MobFlags flags)
    {
        var game = Game();
        var orc = Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = flags });
        var thor = Player(game, "Thor");
        orc.RememberPlayer(thor.Context.Player.Id);

        await game.Tick();

        Assert.Empty(thor.Lines());
        Assert.Null(orc.Fighting);
        Assert.Null(thor.Context.Player.Fighting);
    }
}
