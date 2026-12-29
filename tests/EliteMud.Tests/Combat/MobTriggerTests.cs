using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>
/// A skill that triggers instead of a blow (docs/intents/56-triggers.md), as those in the room read it, and what it costs
/// in waiting. Players may fight each other here, so that Thor can bash someone the way the guard does.
/// </summary>
public sealed class MobTriggerTests() : MobFight(RoomFlags.PkOk)
{
    private const int Taunt = 357; // the game doesn't have it yet
    private const int TailLash = 398;
    private const int Cityguard = 3060;
    private const int Soulhunter = 24006;
    private const int VampireDragonlord = 18224;

    private static readonly SkillId SecondAttack = new(304);
    private static readonly SkillId Backstab = new(315);
    private static readonly SkillId CircleAround = new(372);
    private static readonly SkillId DisarmFoe = new(345);

    private const string Bashed = "An elite guard sends you sprawling with a powerful bash! [10]";
    private const string Kicked = "You're hit in solar plexus, wow, this is breathtaking!! [5]"; // the dice draw the last set
    private const string Taunted = "An elite guard taunts you.";
    private const string GetsUp = "You regain your senses and scramble to your feet.";

    // ===== 1. Instead of the blow =====

    /// <summary>
    /// The same as when Thor types it: the lines, the hit points and the wait. The guard's comes in a round, so Runa is up
    /// again before it ends, and Freya is still on the ground.
    /// </summary>
    [Fact]
    public async Task AGuardsBash_TakesThePlaceOfItsBlow_AndIsTheSameAsThors()
    {
        var game = Game();
        var runa = Runa(game, Guard(new Trigger(Bash, 100)));
        var onlooker = Player(game, "Onlooker");

        await Round(game);

        var player = runa.Context.Player;
        Assert.Equal([Bashed, GetsUp], runa.Lines());
        Assert.Equal(
            [
                "An elite guard easily bashes Runa.", "An elite guard sends Runa sprawling with a powerful bash!",
                "Runa scrambles to his feet!"
            ],
            onlooker.Lines());
        Assert.Equal((90, 1), (player.HitPoints, player.WaitState));

        // Freya starts as Runa did: in a fight with the one who bashes her
        var thor = Basher(game);
        var freya = Player(game, "Freya");
        player = freya.Context.Player;
        player.Position = Position.Fighting;
        player.Fighting = thor.Context.Player;
        await game.Type(thor, "bash freya");

        Assert.Equal([Bashed], freya.Lines().Select(line => line.Replace("Thor", "An elite guard")));
        Assert.Equal(["Thor easily bashes Freya.", "Thor sends Freya sprawling with a powerful bash!"], onlooker.Lines());
        Assert.Equal((90, 1, Position.Sitting), (player.HitPoints, player.WaitState, player.Position));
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
            await Round(game);

            var line = Assert.Single(OfTheGuard(runa));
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

    /// <summary>Also when she is on her feet again in the same round: what she types waits for rounds, not passes.</summary>
    [Fact]
    public async Task WhatABashedPlayerTypes_StaysQueuedUntilTheNextRound()
    {
        var game = Game();
        var runa = Runa(game, Guard(new Trigger(Bash, 100)), hitPoints: 4000);
        runa.Context.Player.SetSkill(Kick, 100);
        await Round(game);
        Assert.Equal([Bashed, GetsUp], runa.Lines());

        game.Queue(runa, "kick guard");
        await game.Pulse();
        Assert.Empty(runa.Lines());

        await Round(game);
        Assert.Contains("bites you", Assert.Single(runa.Lines()));
        runa.Context.Player.Movement = 1; // she had none, so that she gave no blows
        await game.Pulse();
        Assert.Equal(["Your kick hits an elite guard in the solar plexus! [5]"], runa.Lines());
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

        Assert.Contains(Bashed, thor.Lines());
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
            await Round(game);
            read.Add(Assert.Single(runa.Lines()));
        }

        Assert.Equal(Kicked, read[0]);
        Assert.All(read[1..3], line => Assert.Contains("bites you", line));
        Assert.Equal(Kicked, read[3]);
        Assert.Equal(2, Dice100.Rolls(1, 100));
    }

    /// <summary>The last roll that succeeds is the chance itself.</summary>
    [Theory]
    [InlineData(50, 0, Kicked, 1)]
    [InlineData(51, 50, Bashed, 2)]
    [InlineData(51, 51, "An elite guard bites you extremely hard. [88/100 HP]", 2)]
    public async Task EachRollsForItself_AndWhenAllFailItGivesItsBlow(int kick, int bash, string read, int rolls)
    {
        var game = Game();
        var runa = Runa(game, Guard(new Trigger(Kick, 50), new Trigger(Bash, 50)));
        Draw(kick, bash);

        await Round(game);

        Assert.Equal([read], OfTheGuard(runa));
        Assert.Equal(rolls, Dice100.Rolls(1, 100));
    }

    [Fact]
    public async Task AChanceOf0_NeverTriggers()
    {
        var game = Game();
        var runa = Runa(game, Guard(new Trigger(Kick, 0)));
        Draw(1);

        await Round(game);

        Assert.Equal(["An elite guard bites you extremely hard. [88/100 HP]"], runa.Lines());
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
            ? Game(new Taunting(waitRounds: 2, whyNot: "That skill isn't available right now."))
            : Game();
        var skill = why is "isn't available" or "nothing handles it" ? new SkillId(Taunt) : Bash;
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

        Assert.Equal(["An elite guard bites you extremely hard. [88/100 HP]"], runa.Lines());
        Assert.Single(onlooker.Lines());
        Assert.Equal((0, 0), (Dice100.Rolls(1, 100), guard.WaitState));
    }

    // ===== 7. One that costs nothing =====

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task WhileItWaits_OnlyASkillThatCostsNothingTriggers(int waitRounds, bool triggers)
    {
        var game = Game(new Taunting(waitRounds));
        var guard = Guard(new Trigger(Kick, 100), new Trigger(new SkillId(Taunt), 100));
        var runa = Runa(game, guard, hitPoints: 4000);

        await Round(game);
        Assert.Equal([Kicked], runa.Lines());

        await Round(game);
        Assert.Equal(triggers, Assert.Single(runa.Lines()) == Taunted);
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
    [InlineData(51, "An elite guard bites you extremely hard. [88/100 HP]", 88)]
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
        var game = Game(new Taunting(waitRounds: 2));
        Orc(Bite);
        var smaug = Smaug(game, new Trigger(new SkillId(Taunt), 100));

        await game.Type(smaug, "kill orc");

        Assert.Contains("You taunt an orc.", smaug.Lines());
        Assert.Equal(3, smaug.Context.Player.WaitState);
    }

    /// <summary>Its miss starts no fight when it is typed, but a trigger is somebody's attack (fight.c:1340).</summary>
    [Fact]
    public void ATriggerThatMisses_StartsTheFight_WhenItIsTheFirstAttack()
    {
        var game = Game();
        var guard = Guard(new Trigger(CircleAround, 100));
        guard.SetProficiency(CircleAround, 1);
        guard.Equip(Dagger(), EquipmentSlot.Wield);
        var runa = Player(game, "Runa");
        Dice100.Then(1, 101, 101);

        game.Run<KillCommand>(guard, "runa");

        Assert.Equal("An elite guard tries to circle around you but fails.", Assert.Single(runa.Lines()));
        Assert.Same(runa.Context.Player, guard.Fighting);
        Assert.Same(guard, runa.Context.Player.Fighting);
    }

    // ===== 10. Circle (docs/intents/68-circle-uses-backstab.md) =====

    /// <summary>It stabs instead of its blow, and she reads only the stab. Without a weapon or the skill it isn't rolled.</summary>
    [Theory]
    [InlineData("can")]
    [InlineData("no weapon")]
    [InlineData("doesn't know it")]
    public async Task AGuardWithAStabbingWeapon_CirclesInsteadOfItsBlow(string how)
    {
        var game = Game();
        var guard = Guard(new Trigger(CircleAround, 100));
        guard.SetProficiency(Backstab, 100);
        if (how != "no weapon")
        {
            guard.Equip(Dagger(), EquipmentSlot.Wield);
        }

        if (how == "doesn't know it")
        {
            guard.SetProficiency(CircleAround, 0);
        }

        var runa = Runa(game, guard, hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");

        await Round(game);

        var circles = how == "can";
        Assert.Contains(
            circles ? "Suddenly, an elite guard stabs you in the back! [" : "you as they bite",
            Assert.Single(runa.Lines()));
        Assert.Equal(circles, onlooker.Lines()[0] == "An elite guard easily circles around Runa.");
        Assert.Equal(circles ? (1, 2) : (0, 0), (Dice100.Rolls(1, 100), guard.WaitState));
    }

    /// <summary>
    /// Given a dagger. The soulhunter can't backstab, so it gets around and misses; one above its chance is its blow, with
    /// the dagger's 4 added. The dragonlord knows both.
    /// </summary>
    [Theory]
    [InlineData(Soulhunter, 20, "soulhunter tries to backstab you, but you avoid")]
    [InlineData(Soulhunter, 21, "soulhunter bites you hard. [3839/4000 HP]")]
    [InlineData(VampireDragonlord, 10, "Vampire Dragonlord stabs you in the back!")]
    public async Task ARealMobWithADagger_Circles(int id, int roll, string read)
    {
        var game = Game();
        var mob = Enter(RealWorld.State.MobDefinitions[id]);
        mob.Equip(Dagger(), EquipmentSlot.Wield);
        var runa = Runa(game, mob, hitPoints: 4000);
        Draw(roll, 1);

        await Round(game);

        Assert.Contains(runa.Lines(), line => line.Contains(read));
    }

    // ===== 11. Disarm (docs/intents/69-disarm-from-a-file.md) =====

    /// <summary>It knocks her weapon away instead of its blow. When it can't, it isn't rolled, and she is bitten.</summary>
    [Theory]
    [InlineData("can")]
    [InlineData("she wields nothing")]
    [InlineData("doesn't know it")]
    public async Task AGuard_DisarmsInsteadOfItsBlow(string how)
    {
        var game = Game();
        var guard = Guard(new Trigger(DisarmFoe, 100));
        if (how == "doesn't know it")
        {
            guard.SetProficiency(DisarmFoe, 0);
        }

        var runa = Runa(game, guard, hitPoints: 1000);
        var weapon = Item("Weapon");
        if (how != "she wields nothing")
        {
            runa.Context.Player.Equip(weapon, EquipmentSlot.Wield);
        }

        var onlooker = Player(game, "Onlooker");

        await Round(game);

        var disarms = how == "can";
        Assert.Contains(
            disarms ? "An elite guard makes a quick manouver, disarming you." : "you as they bite",
            Assert.Single(runa.Lines()));
        Assert.Equal(
            disarms, Assert.Single(onlooker.Lines()) == "An elite guard easily disarms Runa, sending a thing flying.");
        Assert.Equal(disarms, World.GetObjectsInRoom(Yard).Contains(weapon));
        Assert.Equal(disarms ? (1, 2) : (0, 0), (Dice100.Rolls(1, 100), guard.WaitState));
    }

    /// <summary>It has no opponent to disarm until the fight has started, so its first attack is its blow.</summary>
    [Fact]
    public void AGuardsFirstAttack_IsItsBlow_AndNotADisarm()
    {
        var game = Game();
        var guard = Guard(new Trigger(DisarmFoe, 100));
        var runa = Player(game, "Runa", hitPoints: 1000);
        runa.Context.Player.Equip(Item("Weapon"), EquipmentSlot.Wield);

        game.Run<KillCommand>(guard, "runa");

        Assert.Contains("you as they bite", Assert.Single(runa.Lines()));
        Assert.NotNull(runa.Context.Player.Wielded());
        Assert.Same(runa.Context.Player, guard.Fighting);
        Assert.Equal(0, Dice100.Rolls(1, 100));
    }

    /// <summary>Its chance is 10, and it knows the skill from its class.</summary>
    [Theory]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public async Task ARealCityguard_Disarms(int roll, bool disarms)
    {
        var game = Game();
        var runa = Runa(game, Enter(RealWorld.State.MobDefinitions[Cityguard]), hitPoints: 4000);
        runa.Context.Player.Equip(Item("Weapon"), EquipmentSlot.Wield);
        Draw(roll);

        await Round(game);

        Assert.Equal(disarms, runa.Lines().Contains("The Cityguard makes a quick manouver, disarming you."));
        Assert.Equal(disarms, runa.Context.Player.Wielded() is null);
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
            player.Position = Position.Fighting;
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
        Assert.Throws<InvalidOperationException>(() => new AttackSkills([new Taunting(), new Taunting()]));

    private static ObjectInstance Dagger() =>
        Item("Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 4, DamageType.Stab, 0) });

    /// <summary>What she has read, except that she scrambled up after a bash.</summary>
    private static List<string> OfTheGuard(TestConnection runa) => runa.Lines().Where(line => line != GetsUp).ToList();

    private TestConnection Smaug(TestGame game, Trigger trigger)
    {
        var smaug = Player(game, "Smaug", hitPoints: 1000, race: "dragon");
        smaug.Context.Player.SetSkill(trigger.Skill, 100);
        smaug.Context.Player.Triggers = [trigger];
        return smaug;
    }

    /// <summary>A skill with a class of its own, by the number of one the game doesn't have yet.</summary>
    private sealed class Taunting(int waitRounds = 0, string? whyNot = null) : IAttackSkill
    {
        public SkillId Id { get; } = new(Taunt);

        public int WaitRounds => waitRounds;

        public string? WhyNot(ICombatant attacker) => whyNot;

        public SkillResult Use(Attack attack)
        {
            attack.Attacker.Wait(WaitRounds);
            return SkillResult.Succeeded(attack.Messages(
                toAttacker: "You taunt $N.",
                toVictim: "$n taunts you.",
                toOthers: "$n taunts $N."));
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
