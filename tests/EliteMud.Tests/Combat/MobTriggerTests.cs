using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>
/// A skill that triggers instead of a blow (docs/intents/55-triggers.md), as those in the room read it, and what it costs
/// in waiting. Players may fight each other here, so that Thor can bash someone the way the guard does.
/// </summary>
public sealed class MobTriggerTests() : MobFight(RoomFlags.PkOk)
{
    private const int CircleAround = 372;
    private const int TailLash = 398;
    private const int Soulhunter = 24006;

    private static readonly SkillId SecondAttack = new(304);

    private const string Bashed = "An elite guard easily bashes you! [10]";
    private const string Kicked = "An elite guard kicks you! [5]";
    private const string Circled = "An elite guard circles around you.";

    // ===== 1. Instead of the blow =====

    /// <summary>The same as when Thor types it: the lines, the hit points, the position and the wait.</summary>
    [Fact]
    public async Task AGuardsBash_TakesThePlaceOfItsBlow_AndIsTheSameAsThors()
    {
        var game = Game();
        var runa = Runa(game, Guard(new Trigger(Bash, 100)));
        var onlooker = Player(game, "Onlooker");

        await Round(game);

        var player = runa.Context.Player;
        var byTheGuard = (runa.Lines(), onlooker.Lines(), player.HitPoints, player.Position, player.WaitState);
        Assert.Equal([Bashed], byTheGuard.Item1);
        Assert.Equal(["An elite guard easily bashes Runa."], byTheGuard.Item2);
        Assert.Equal((90, 1), (byTheGuard.HitPoints, byTheGuard.WaitState));

        // Freya starts as Runa did: in a fight with the one who bashes her, and resting
        var thor = Basher(game);
        var freya = Player(game, "Freya");
        player = freya.Context.Player;
        player.Position = Position.Resting;
        player.Fighting = thor.Context.Player;
        await game.Type(thor, "bash freya");

        Assert.Equal(byTheGuard.Item1, freya.Lines().Select(line => line.Replace("Thor", "An elite guard")));
        Assert.Equal(byTheGuard.Item2,
            onlooker.Lines().Select(line => line.Replace("Thor", "An elite guard").Replace("Freya", "Runa")));
        Assert.Equal(
            (byTheGuard.HitPoints, byTheGuard.Position, byTheGuard.WaitState),
            (player.HitPoints, player.Position, player.WaitState));
    }

    // ===== 2. Waiting =====

    [Theory]
    [InlineData(324, Bashed, new[] { 1, 3, 5 })]
    [InlineData(323, Kicked, new[] { 1, 4, 7 })]
    public async Task ItTriggersAgain_WhenTheWaitIsOver_AndIsntRolledBefore(int skill, string read, int[] rounds)
    {
        var game = Game();
        var guard = Guard(new Trigger(new SkillId(skill), 100));
        var runa = Runa(game, guard, hitPoints: 4000);
        var triggered = new List<int>();

        for (var round = 1; round <= rounds[^1]; round++)
        {
            await RoundAtRest(game, runa);

            var line = Assert.Single(runa.Lines());
            if (line == read)
            {
                triggered.Add(round);
            }
            else
            {
                Assert.Contains("bites you", line);
            }
        }

        Assert.Equal(rounds, triggered);
        Assert.Equal(rounds.Length, Dice100.Rolls(1, 100));
    }

    // ===== 3. A bashed player waits =====

    [Fact]
    public async Task WhatABashedPlayerTypes_StaysQueuedUntilTheNextRound()
    {
        var game = Game();
        var runa = Runa(game, Guard(new Trigger(Bash, 100)), hitPoints: 4000);
        runa.Context.Player.SetSkill(Kick, 100);
        await Round(game);
        Assert.Equal([Bashed], runa.Lines());

        game.Queue(runa, "kick guard");
        await game.Pulse();
        Assert.Empty(runa.Lines());

        await RoundAtRest(game, runa);
        runa.Lines();
        await game.Pulse();
        Assert.Equal(["Your kick hits an elite guard [5]"], runa.Lines());
    }

    // ===== 4. A bashed mob =====

    [Fact]
    public async Task AGuardThorBashes_ScramblesUp_AndNoTriggerIsRolled()
    {
        var game = Game();
        Guard(new Trigger(Bash, 100));
        var thor = Basher(game);
        await game.Type(thor, "bash guard");
        thor.Lines();
        Dice100.Forget();

        await Round(game);

        Assert.Contains("An elite guard scrambles to its feet!", thor.Lines());
        Assert.Equal(1000, thor.Context.Player.HitPoints);
        Assert.Equal(0, Dice100.Rolls(1, 100));

        await Round(game);

        Assert.Contains("An elite guard easily bashes you! [10]", thor.Lines());
    }

    // ===== 5. In order =====

    [Fact]
    public async Task TheFirstThatSucceeds_IsUsed_AndNeitherIsRolledWhileItWaits()
    {
        var game = Game();
        var runa = Runa(game, Guard(new Trigger(Kick, 100), new Trigger(Bash, 100)), hitPoints: 4000);
        var read = new List<string>();

        for (var round = 1; round <= 4; round++)
        {
            await RoundAtRest(game, runa);
            read.Add(Assert.Single(runa.Lines()).Split(" [")[0]);
        }

        Assert.Equal("An elite guard kicks you!", read[0]);
        Assert.All(read[1..3], line => Assert.Contains("bites you", line));
        Assert.Equal("An elite guard kicks you!", read[3]);
        Assert.Equal(2, Dice100.Rolls(1, 100));
    }

    /// <summary>The last roll that succeeds is the chance itself.</summary>
    [Theory]
    [InlineData(50, 0, Kicked, 1)]
    [InlineData(51, 50, Bashed, 2)]
    [InlineData(51, 51, "an elite guard bites you extremely hard. [88/100 HP]", 2)]
    public async Task EachRollsForItself_AndWhenAllFailItGivesItsBlow(int kick, int bash, string read, int rolls)
    {
        var game = Game();
        var runa = Runa(game, Guard(new Trigger(Kick, 50), new Trigger(Bash, 50)));
        Draw(kick, bash);

        await Round(game);

        Assert.Equal([read], runa.Lines());
        Assert.Equal(rolls, Dice100.Rolls(1, 100));
    }

    [Fact]
    public async Task AChanceOf0_NeverTriggers()
    {
        var game = Game();
        var runa = Runa(game, Guard(new Trigger(Kick, 0)));
        Draw(1);

        await Round(game);

        Assert.Equal(["an elite guard bites you extremely hard. [88/100 HP]"], runa.Lines());
    }

    // ===== 6. It can't =====

    [Theory]
    [InlineData("no shield")]
    [InlineData("doesn't know it")]
    [InlineData("isn't available")]
    [InlineData("nothing handles it")]
    public async Task OneItCantUse_IsPassedOver_WithoutARollOrAWait_AndNobodyIsTold(string why)
    {
        var game = why == "isn't available"
            ? Game(new Circle(waitRounds: 2, whyNot: "That skill isn't available right now."))
            : Game();
        var skill = why is "isn't available" or "nothing handles it" ? new SkillId(CircleAround) : Bash;
        var guard = Guard(new Trigger(skill, 100));
        if (why == "no shield")
        {
            guard.Unequip(EquipmentSlot.Shield);
        }

        if (why == "doesn't know it")
        {
            guard.SetProficiency(Bash, 0);
        }

        var runa = Runa(game, guard);
        var onlooker = Player(game, "Onlooker");

        await Round(game);

        Assert.Equal(["an elite guard bites you extremely hard. [88/100 HP]"], runa.Lines());
        Assert.Single(onlooker.Lines());
        Assert.Equal((0, 0), (Dice100.Rolls(1, 100), guard.WaitState));
    }

    // ===== 7. One that costs nothing =====

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task WhileItWaits_OnlyASkillThatCostsNothingTriggers(int waitRounds, bool triggers)
    {
        var game = Game(new Circle(waitRounds));
        var guard = Guard(new Trigger(Kick, 100), new Trigger(new SkillId(CircleAround), 100));
        var runa = Runa(game, guard, hitPoints: 4000);

        await RoundAtRest(game, runa);
        Assert.Equal([Kicked], runa.Lines());

        await RoundAtRest(game, runa);
        Assert.Equal(triggers, Assert.Single(runa.Lines()) == Circled);
        Assert.Equal(2, guard.WaitState);
    }

    // ===== 8. A player's body too =====

    /// <summary>The first of his two attacks is the tail, and the second a blow.</summary>
    [Fact]
    public async Task Smaug_LashesWithHisTail_InsteadOfOneOfHisBlows()
    {
        var game = Game(new Tail());
        var orc = Orc(Bite);
        var smaug = Smaug(game, new Trigger(new SkillId(TailLash), 50));
        smaug.Context.Player.SetSkill(SecondAttack, 100);
        smaug.Context.Player.Fighting = orc;
        smaug.Context.Player.Position = Position.Fighting;
        Dice100.Then(1, 120, 1); // he gets his second attack
        Draw(50, 51);

        await Round(game);

        var read = smaug.Lines();
        Assert.Equal(2, read.Count);
        Assert.Equal("You lash an orc with your tail.", read[0]);
        Assert.DoesNotContain("tail", read[1]);
        Assert.True(orc.HitPoints < 1000);
        Assert.Equal(0, smaug.Context.Player.WaitState);
    }

    [Fact]
    public async Task SomeoneTooWinded_TriggersNothing()
    {
        var game = Game(new Tail());
        var orc = Orc(Bite);
        var smaug = Smaug(game, new Trigger(new SkillId(TailLash), 100));
        smaug.Context.Player.Fighting = orc;
        smaug.Context.Player.Position = Position.Fighting;
        smaug.Context.Player.Movement = 0;

        await Round(game);

        Assert.Empty(smaug.Lines());
        Assert.Equal(0, Dice100.Rolls(1, 100));
    }

    // ===== 9. The first attack =====

    [Theory]
    [InlineData(50, Kicked, 95)]
    [InlineData(51, "an elite guard bites you extremely hard. [88/100 HP]", 88)]
    public void AGuardThatStartsAFight_CanTriggerToo(int roll, string read, int hitPoints)
    {
        var game = Game();
        var guard = Guard(new Trigger(Kick, 50));
        var runa = Player(game, "Runa");
        Draw(roll);

        game.Run<KillCommand>(guard, "runa");

        Assert.Contains(read, runa.Lines());
        Assert.Equal(hitPoints, runa.Context.Player.HitPoints);
        Assert.Same(runa.Context.Player, guard.Fighting);
        Assert.Equal(1, Dice100.Rolls(1, 100));
    }

    /// <summary>What "kill" itself costs doesn't stop a skill that costs waiting in the same attack; both are waited.</summary>
    [Fact]
    public async Task TheWaitForKill_DoesntStopATriggerInTheSameAttack()
    {
        var game = Game(new Circle(waitRounds: 2));
        Orc(Bite);
        var smaug = Smaug(game, new Trigger(new SkillId(CircleAround), 100));

        await game.Type(smaug, "kill orc");

        Assert.Contains("You circle around an orc.", smaug.Lines());
        Assert.Equal(3, smaug.Context.Player.WaitState);
    }

    // ===== 10. A new skill is one class =====

    [Theory]
    [InlineData(20, "The soulhunter circles around you.")]
    [InlineData(21, "The soulhunter bites you hard. [3843/4000 HP]")]
    public async Task TheRealSoulhunter_Circles_WhenAClassHandlesIt(int roll, string read)
    {
        var game = Game(new Circle());
        var runa = Runa(game, Enter(RealWorld.State.MobDefinitions[Soulhunter]), hitPoints: 4000);
        Draw(roll, 1);

        await Round(game);

        Assert.Equal([read], runa.Lines());
    }

    /// <summary>Every real mob that can trigger a bash, with what its class and its file give it.</summary>
    [Fact]
    public async Task EveryRealMobWithBashAmongItsTriggers_BashesWithAShield()
    {
        var game = Game();
        var runa = Player(game, "Runa", hitPoints: 4000);
        var player = runa.Context.Player;
        var definitions = RealWorld.State.MobDefinitions.Values
            .Where(mob => mob.Triggers.Any(trigger => trigger.Skill == Bash))
            .ToList();
        Assert.NotEmpty(definitions);

        foreach (var definition in definitions)
        {
            var mob = Enter(definition);
            mob.Equip(Item("Armor"), EquipmentSlot.Shield);
            player.HitPoints = 4000;
            player.WaitState = 0;
            player.Position = Position.Resting;
            player.Fighting = mob;
            mob.Fighting = player;
            mob.Position = Position.Fighting;
            // A kick before it is rolled first, and fails
            var before = definition.Triggers.TakeWhile(trigger => trigger.Skill != Bash);
            Draw([.. before.Where(trigger => trigger.Skill == Kick).Select(_ => 100), 1]);

            await Round(game);

            Assert.Contains(runa.Lines(), line => line.Contains("bash"));
            Assert.True(mob.WaitState == 2, $"mob {definition.Id}");
            CombatCalculator.StopFighting(mob);
            World.Population.Leave(mob);
        }
    }

    [Fact]
    public void TwoAttackSkillsWithOneNumber_AreRefused() =>
        Assert.Throws<InvalidOperationException>(() => new AttackSkills([new Circle(), new Circle()]));

    /// <summary>Being hurt gets her up; she rests again, so that she doesn't hit back.</summary>
    private static Task RoundAtRest(TestGame game, TestConnection runa)
    {
        runa.Context.Player.Position = Position.Resting;
        return Round(game);
    }

    /// <summary>With a shield, and every skill its triggers name. Its blow is a bite.</summary>
    private MobInstance Guard(params Trigger[] triggers)
    {
        var guard = Enter(Definition("guard", "an elite guard", Bite) with { Triggers = triggers });
        guard.Equip(Item("Armor"), EquipmentSlot.Shield);
        foreach (var trigger in triggers)
        {
            guard.SetProficiency(trigger.Skill, 100);
        }

        return guard;
    }

    private TestConnection Smaug(TestGame game, Trigger trigger)
    {
        var smaug = Player(game, "Smaug", hitPoints: 1000, race: "dragon");
        smaug.Context.Player.SetSkill(trigger.Skill, 100);
        smaug.Context.Player.Triggers = [trigger];
        return smaug;
    }

    /// <summary>What circle will be one day: a class of its own, and nothing else changes.</summary>
    private sealed class Circle(int waitRounds = 0, string? whyNot = null) : IAttackSkill
    {
        public SkillId Id { get; } = new(CircleAround);

        public int WaitRounds => waitRounds;

        public string? WhyNot(ICombatant attacker) => whyNot;

        public SkillResult Use(Attack attack)
        {
            attack.Attacker.Wait(WaitRounds);
            return SkillResult.Succeeded(attack.Messages(
                toAttacker: "You circle around $N.",
                toVictim: "$n circles around you.",
                toOthers: "$n circles around $N."));
        }
    }

    private sealed class Tail : IAttackSkill
    {
        public SkillId Id { get; } = new(TailLash);

        public int WaitRounds => 0;

        public string? WhyNot(ICombatant attacker) => null;

        public SkillResult Use(Attack attack) => SkillResult.Succeeded(attack.Messages(
            toAttacker: "You lash $N with your tail.",
            toVictim: "$n lashes you with $s tail.",
            toOthers: "$n lashes $N with $s tail."));
    }
}
