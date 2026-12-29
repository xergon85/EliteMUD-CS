using EliteMud.Application.Combat;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Combat;

/// <summary>
/// Who joins a friend's fight, and when (docs/intents/59-every-fight-starts-with-a-blow.md), as those in the room read it.
/// Every bite does 12.
/// </summary>
public sealed class HelpersTests() : MobFight(waysOut: true)
{
    private static readonly SkillId Backstab = new(315);
    private static readonly SpellId MagicMissile = new(32);

    // ===== 8. When a helper joins =====

    /// <summary>
    /// The orc gets into position in pass 1, and calls nobody. After its turn in pass 2 the wolf joins with a blow, gets into
    /// position in pass 3, and attacks before the orc in pass 4.
    /// </summary>
    [Fact]
    public async Task AWolf_JoinsAfterTheOrcsTurn_AndAttacksFromTheNextPassButOne()
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = Wolf();
        KnowsThreeMoreAttacks(orc);
        KnowsThreeMoreAttacks(wolf);
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");

        await game.Type(thor, "kill orc");
        Assert.Null(wolf.Fighting);
        onlooker.Lines();

        await Round(game);

        Assert.Equal(["Thor", "orc", "wolf", "orc", "wolf", "orc"], WhoActed(onlooker));
        Assert.Same(thor.Context.Player, wolf.Fighting);
        Assert.Same(orc, thor.Context.Player.Fighting);
        Assert.Equal(0, wolf.WaitState);
    }

    /// <summary>A helper joins with an attack like any other, so it can be a skill.</summary>
    [Fact]
    public async Task AHelpersFirstAttack_CanBeABash()
    {
        var game = Game();
        var orc = Orc(Bite);
        Guard(MobFlags.Helper, new Trigger(Bash, 100));
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);

        await Round(game);

        var read = thor.Lines();
        Assert.StartsWith("An orc ", read[0]);
        Assert.Equal("An elite guard sends you sprawling with a powerful bash! [10]", read[1]);
    }

    // ===== 9. However the fight started =====

    [Theory]
    [InlineData("kill orc")]
    [InlineData("kick orc")]
    [InlineData("bash orc")]
    [InlineData("backstab orc")]
    [InlineData("cast 'magic missile' orc")]
    public async Task AWolf_JoinsInTheRound_WhateverThorStartedTheFightWith(string line)
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = Wolf();
        var thor = Basher(game);
        thor.Context.Player.SetSkill(Kick, 100);
        thor.Context.Player.SetSkill(Backstab, 100);
        thor.Context.Player.SetSpell(MagicMissile, 100);
        thor.Context.Player.Equip(
            Item("Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 4, DamageType.Stab, 0) }), EquipmentSlot.Wield);

        await game.Type(thor, line);
        Assert.Same(thor.Context.Player, orc.Fighting);
        Assert.Null(wolf.Fighting);
        thor.Lines();

        await Round(game);
        Assert.Same(thor.Context.Player, wolf.Fighting);
        Assert.Single(thor.Lines(), read => read.StartsWith("A wolf "));
    }

    [Fact]
    public async Task AWolf_JoinsInTheRound_WhenTheOrcAttackedThor()
    {
        var game = Game();
        var orc = Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = MobFlags.Aggressive });
        var wolf = Wolf();
        var thor = Player(game, "Thor", hitPoints: 1000);

        await game.Tick();
        Assert.Same(thor.Context.Player, orc.Fighting);
        Assert.Null(wolf.Fighting);

        await Round(game);
        Assert.Same(thor.Context.Player, wolf.Fighting);
    }

    // ===== 8 and 9. Who calls nobody =====

    /// <summary>The orc is senseless for four passes and gets up in the fifth, so the wolf comes in the next round.</summary>
    [Fact]
    public async Task AnOrcThatIsSenseless_OrGetsUp_CallsNobody()
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = Wolf();
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);
        orc.Position = Position.Sitting;
        orc.LosePasses(4);

        await Round(game);
        Assert.Equal(Position.Fighting, orc.Position);
        Assert.Null(wolf.Fighting);

        await Round(game);
        Assert.Same(thor.Context.Player, wolf.Fighting);
    }

    // ===== 10. Who doesn't join =====

    [Theory]
    [InlineData(750, true)]
    [InlineData(751, false)]
    [InlineData(-750, true)]
    [InlineData(-751, false)]
    public async Task AHelper_JoinsAFriendWithin750OfItsAlignment(int alignment, bool joins)
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = Wolf(alignment);
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);

        await Round(game);

        Assert.Equal(joins, wolf.Fighting == thor.Context.Player);
        Assert.Equal(joins, thor.Lines().Any(line => line.Contains("wolf")));
    }

    [Theory]
    [InlineData("no flag")]
    [InlineData("another room")]
    [InlineData("stunned")]
    public async Task AMobThatCantHelp_StaysOut_AndNobodyReadsAnything(string why)
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = why == "no flag" ? Enter(Definition("wolf", "a wolf", Bite)) : Wolf();
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);
        switch (why)
        {
            case "another room":
                World.Population.Move(wolf, Alley);
                break;
            case "stunned":
                wolf.Position = Position.Stunned;
                break;
        }

        await Round(game);

        Assert.Null(wolf.Fighting);
        Assert.DoesNotContain(thor.Lines(), line => line.Contains("wolf"));
    }

    [Fact]
    public async Task AHelperThatWaits_JoinsWhenItsWaitIsOver()
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = Wolf();
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);
        wolf.Wait(2);

        await Round(game);
        Assert.Null(wolf.Fighting);

        await Round(game);
        Assert.Same(thor.Context.Player, wolf.Fighting);
    }

    [Fact]
    public async Task AHelperInAFightOfItsOwn_GoesOnWithIt()
    {
        var game = Game();
        var orc = Orc(Bite);
        var goblin = Enter(Definition("goblin", "a goblin", Bite));
        var wolf = Wolf();
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);
        Fight(goblin, wolf);
        Fight(wolf, goblin);

        await Round(game);

        Assert.Same(goblin, wolf.Fighting);
        Assert.Equal(988, thor.Context.Player.HitPoints);
    }

    // ===== 11. Several helpers =====

    [Fact]
    public async Task SeveralHelpers_EachJoinWithABlow()
    {
        var game = Game();
        var orc = Orc(Bite);
        var pack = new[] { Wolf(), Wolf(), Wolf() };
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);

        await Round(game);

        Assert.All(pack, wolf => Assert.Same(thor.Context.Player, wolf.Fighting));
        Assert.Equal(["orc", "wolf", "wolf", "wolf", "Thor"], WhoActed(onlooker));
    }

    /// <summary>The orc's bite stuns him, and the first wolf's kills him.</summary>
    [Fact]
    public async Task WhenTheFirstHelpersBlowKillsThor_TheOthersStayOut()
    {
        var game = Game();
        var orc = Orc(Bite);
        var pack = new[] { Wolf(), Wolf(), Wolf() };
        var thor = Player(game, "Thor");
        var onlooker = Player(game, "Onlooker");
        thor.Context.Player.HitPoints = 12;
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);

        await Round(game);

        var read = onlooker.Lines();
        Assert.Single(read, line => line.StartsWith("A wolf "));
        Assert.Equal(
            ["Thor is dead!  R.I.P.", "Your blood freezes as you hear Thor's death cry."], read.TakeLast(2));
        Assert.All(pack, wolf => Assert.Null(wolf.Fighting));
        Assert.Null(orc.Fighting);
    }

    // ===== 12. Friends of friends =====

    /// <summary>The bear is too far from the orc's alignment, and near the wolf's. The wolf can attack from pass 3.</summary>
    [Fact]
    public async Task AWolfThatHasJoined_CallsItsOwnFriends()
    {
        var game = Game();
        var orc = Orc(Bite);
        Wolf(alignment: 700);
        var bear = Enter(
            Definition("bear", "a bear", Bite) with { ParsedFlags = MobFlags.Helper, Alignment = 1000 });
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);

        await Round(game);

        Assert.Equal(["orc", "wolf", "Thor", "bear"], WhoActed(onlooker));
        Assert.Same(thor.Context.Player, bear.Fighting);
    }

    // ===== 13. Against a mob =====

    [Fact]
    public async Task AWolf_HelpsTheOrcAgainstAGoblin()
    {
        var game = Game();
        var orc = Orc(Bite);
        var goblin = Enter(Definition("goblin", "a goblin", Bite) with { Alignment = -1000 });
        var wolf = Wolf(alignment: 500);
        Fight(goblin, orc);
        Fight(orc, goblin);

        await Round(game);

        Assert.Same(goblin, wolf.Fighting);
        Assert.Equal(1000 - 12 - 12, goblin.HitPoints);
    }

    // ===== 15. One that fails =====

    [Fact]
    public async Task AHelperThatFails_IsLogged_AndThorsTurnStillComes()
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = Wolf();
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);
        var failure = new InvalidOperationException("broken");

        await game.Service<CombatRound>().RunAsync((_, actor) => actor == wolf ? throw failure : Task.CompletedTask);

        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.Same(failure, error.Exception);
        Assert.True(orc.HitPoints < 1000);
    }

    /// <summary>Whichever is asked first fails, and hasn't given a blow then. The other still joins.</summary>
    [Fact]
    public async Task WhenTheFirstHelperFails_TheLogNamesIt_AndTheSecondStillJoins()
    {
        var broken = new BreaksForTheFirst();
        var game = Game(broken);
        var orc = Orc(Bite);
        MobInstance[] pack = [Clumsy("wolf", "a wolf", broken.Id), Clumsy("bear", "a bear", broken.Id)];
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);

        await game.Service<Helpers>().JoinAsync(orc, (_, _) => Task.CompletedTask);

        var first = Assert.Single(pack, helper => helper == broken.First);
        var second = Assert.Single(pack, helper => helper != broken.First);
        Assert.Null(first.Fighting);
        Assert.Same(thor.Context.Player, second.Fighting);
        Assert.Equal(988, thor.Context.Player.HitPoints);

        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.Equal($"[Combat] Error when {first.Name} was joining a fight", error.Message);
    }

    [Fact]
    public async Task Cancelling_StopsTheHelpers()
    {
        var game = Game();
        var orc = Orc(Bite);
        MobInstance[] pack = [Wolf(), Wolf()];
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => game.Service<Helpers>().JoinAsync(orc, (_, _) => throw new OperationCanceledException()));

        Assert.Single(pack, wolf => wolf.Fighting is not null);
        Assert.DoesNotContain(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
    }

    /// <summary>A helper that uses that skill instead of its blow.</summary>
    private MobInstance Clumsy(string name, string shortDescription, SkillId skill)
    {
        var mob = Enter(Definition(name, shortDescription, Bite) with
        {
            ParsedFlags = MobFlags.Helper, Triggers = [new Trigger(skill, 100)]
        });
        mob.SetProficiency(skill, 100);
        return mob;
    }

    /// <summary>Fails for the first who uses it. Nobody else can use it, so they give a blow.</summary>
    private sealed class BreaksForTheFirst : IAttackSkill
    {
        public ICombatant? First { get; private set; }

        public SkillId Id { get; } = new(357); // taunt, which the game doesn't have yet

        public int WaitRounds => 0;

        public string? WhyNot(ICombatant attacker) => First is null || First == attacker ? null : "It is broken.";

        public SkillResult Use(Attack attack)
        {
            First = attack.Attacker;
            throw new InvalidOperationException("broken");
        }
    }

    /// <summary>In the fighting position. The one who is put in a fight last goes first.</summary>
    private static void Fight(ICombatant body, ICombatant opponent)
    {
        body.Fighting = opponent;
        body.Position = Position.Fighting;
    }

    private MobInstance Wolf(int alignment = 0) => Enter(
        Definition("wolf", "a wolf", Bite) with { ParsedFlags = MobFlags.Helper, Alignment = alignment });

    /// <summary>The second, third and fourth, and every roll for one gives it.</summary>
    private void KnowsThreeMoreAttacks(MobInstance mob)
    {
        foreach (var (skill, difficulty) in new[] { (304, 120), (326, 140), (327, 160) })
        {
            mob.SetProficiency(new SkillId(skill), 100);
            Dice100.Then(1, difficulty, Enumerable.Repeat(1, 10).ToArray());
        }
    }

    /// <summary>Who each line is about: "Thor" of "Thor hits an orc", and "orc" of "An orc bites Thor".</summary>
    private static List<string> WhoActed(TestConnection onlooker) => onlooker.Lines()
        .Select(line => line.Split(' '))
        .Select(words => words[0] is "A" or "An" ? words[1] : words[0])
        .ToList();
}

/// <summary>Nobody may fight here.</summary>
public sealed class HelpersInALawfulRoomTests() : MobFight(RoomFlags.Lawful)
{
    [Fact]
    public async Task AHelper_WhoseFriendIsStillFighting_StaysOut_AndNobodyReadsAnything()
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = Wolf();
        var thor = Player(game, "Thor");
        InAFight(orc, thor);

        await game.Service<Helpers>().JoinAsync(orc, (_, _) => throw new InvalidOperationException("Something was shown"));

        Assert.Same(thor.Context.Player, orc.Fighting); // so the wolf was asked
        Assert.Null(wolf.Fighting);
        Assert.Equal(100, thor.Context.Player.HitPoints);
        Assert.DoesNotContain(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
    }

    [Fact]
    public async Task AFightThatWasGoingOn_EndsInTheRound_AndNobodyJoins()
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = Wolf();
        var thor = Player(game, "Thor");
        InAFight(orc, thor);

        await Round(game);

        Assert.Null(orc.Fighting);
        Assert.Null(wolf.Fighting);
        Assert.Equal(100, thor.Context.Player.HitPoints);
        Assert.DoesNotContain(thor.Lines(), line => line.Contains("wolf"));
    }

    private MobInstance Wolf() => Enter(Definition("wolf", "a wolf", Bite) with { ParsedFlags = MobFlags.Helper });

    private static void InAFight(MobInstance orc, TestConnection thor)
    {
        orc.Fighting = thor.Context.Player;
        orc.Position = Position.Fighting;
    }
}
