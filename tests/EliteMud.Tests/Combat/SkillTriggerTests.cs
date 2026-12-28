using System.Text.Json.Nodes;
using EliteMud.Application.Commands;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Skills;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Combat;

/// <summary>
/// Skills whose files say when they happen by themselves (docs/intents/61-skills-that-trigger-by-themselves.md), as those in
/// the room read them. The dice show their most unless a test says otherwise, so a skill's own chance fails by itself.
/// Players may fight each other here, and there are ways out.
/// </summary>
public sealed class SkillTriggerTests() : MobFight(RoomFlags.PkOk, waysOut: true)
{
    private const int UnfairFight = 363;
    private const int TailLash = 377;
    private const int Pounce = 385;
    private const int Gust = 990;
    private const int Squall = 991;

    private const string GustFile = "rules/skills/gust.json";
    private const string GetsUp = "You regain your senses and scramble to your feet.";
    private const string Pokes = "An elite guard pokes its fingers in your eyes.  Aaaaaah!"; // the dice draw the last set
    private const string Bites = "An elite guard bites you extremely hard. [88/100 HP]";
    private const string Bashed = "An elite guard sends you sprawling with a powerful bash! [10]";

    private static readonly SkillId SecondAttack = new(304);
    private static readonly SkillId Backstab = new(315);
    private static readonly SkillId DualWield = new(317);
    private static readonly SkillId ThirdAttack = new(326);
    private static readonly SkillId FourthAttack = new(327);
    private static readonly SkillId ClawSkill = new(384);

    // ===== 1. Unfair fight =====

    /// <summary>One draw for all three, and no number: it does no damage.</summary>
    [Theory]
    [InlineData(1, "You throw some sand into Runa's eyes.", "Thor throws something in your eyes. You can't see.",
        "Thor throws some sand into Runa's eyes.")]
    [InlineData(2, "You bite Runa's leg.", "Thor bites you hard on the leg.  Arrrgh!", "Thor bites Runa's leg real hard.")]
    [InlineData(3, "You twist Runa's nose.", "Thor twists your nose extremely hard.", "Thor twists Runa's nose wickedly.")]
    [InlineData(4, "You poke Runa in the eyes, getting an anguished scream.",
        "Thor pokes his fingers in your eyes.  Aaaaaah!", "Thor pokes Runa in the eyes.")]
    public async Task AnUnfairFight_IsToldByOneOfItsFourSets_AndHurtsNobody(
        int set, string attacker, string victim, string room)
    {
        var game = Game();
        var thor = Knowing(game, UnfairFight);
        var runa = Player(game, "Runa");
        var onlooker = Player(game, "Onlooker");
        Fight(thor.Context.Player, runa.Context.Player);
        Dice100.Then(1, 1000, 99).Then(1, 4, set);

        await Round(game);

        Assert.Equal([attacker], thor.Lines());
        Assert.Equal([victim], runa.Lines());
        Assert.Equal([room], onlooker.Lines());
        var player = runa.Context.Player;
        Assert.Equal((100, Position.Fighting, 2), (player.HitPoints, player.Position, player.WaitState));
        Assert.Equal((1000, 0), (thor.Context.Player.HitPoints, thor.Context.Player.WaitState));
    }

    [Fact]
    public async Task WhatItsVictimTypes_WaitsForTwoRounds()
    {
        var game = Game();
        var runa = Runa(game, GuardKnowing(UnfairFight), hitPoints: 4000);
        runa.Context.Player.SetSkill(Kick, 100);
        Dice100.Then(1, 1000, 99);
        await Round(game);
        Assert.Equal([Pokes], runa.Lines());

        game.Queue(runa, "kick guard");
        for (var round = 0; round < 2; round++)
        {
            await game.Pulse();
            Assert.Empty(runa.Lines());
            await Round(game);
            Assert.Contains("bites you", Assert.Single(runa.Lines()));
        }

        runa.Context.Player.Movement = 1; // she had none, so that she gave no blows
        await game.Pulse();
        Assert.Equal(["Your kick hits an elite guard in the solar plexus! [5]"], runa.Lines());
    }

    /// <summary>The first two attacks are lost, and the third and the fourth come. She never fell, so she doesn't get up.</summary>
    [Fact]
    public async Task ItsVictim_LosesTwoAttacks_AndGoesOnWithoutGettingUp()
    {
        var game = Game();
        var guard = GuardKnowing(UnfairFight);
        var runa = Runa(game, guard, hitPoints: 1000);
        runa.Context.Player.Movement = 100;
        foreach (var skill in new[] { SecondAttack, ThirdAttack, FourthAttack })
        {
            runa.Context.Player.SetSkill(skill, 100);
        }

        Dice100.Then(1, 1000, 99).Then(1, 120, 1).Then(1, 140, 1).Then(1, 160, 1);

        await Round(game);

        var lines = runa.Lines();
        Assert.Equal(Pokes, lines[0]);
        Assert.Equal(3, lines.Count);
        Assert.DoesNotContain(GetsUp, lines);
        Assert.Equal((0, 1, 1), (Dice100.Rolls(1, 120), Dice100.Rolls(1, 140), Dice100.Rolls(1, 160)));
        Assert.True(guard.HitPoints < 1000);
    }

    // ===== 2. The chances =====

    [Theory]
    [InlineData(UnfairFight, 1000, 100, 99, true)]
    [InlineData(UnfairFight, 1000, 100, 100, false)]
    [InlineData(UnfairFight, 1000, 50, 49, true)]
    [InlineData(UnfairFight, 1000, 50, 50, false)]
    [InlineData(TailLash, 1000, 100, 99, true)]
    [InlineData(TailLash, 1000, 100, 100, false)]
    [InlineData(Pounce, 2000, 100, 99, true)]
    [InlineData(Pounce, 2000, 100, 100, false)]
    public async Task ItHappens_WhenTheRollIsBelowThePercent(int skill, int sides, int percent, int roll, bool happens)
    {
        var game = Game();
        var guard = GuardKnowing(skill);
        guard.SetProficiency(new SkillId(skill), (byte)percent);
        var runa = Runa(game, guard);
        Dice100.Then(1, sides, roll);

        await Round(game);

        Assert.Equal(1, Dice100.Rolls(1, sides));
        Assert.Equal(happens, runa.Context.Player.WaitState > 0);
        Assert.Equal(!happens, runa.Lines().Contains(Bites));
    }

    // ===== 3 and 4. Tail lash and pounce =====

    /// <summary>Level 50 does 50. The orc loses one pass or two, and gets up in the next of the same round.</summary>
    [Theory]
    [InlineData(TailLash, 1000, "You lash an orc with your tail. [50]", 1)]
    [InlineData(Pounce, 2000, "You pounce on an orc. [50]", 2)]
    public async Task ItHurtsAsMuchAsTheLevel_AndStuns(int skill, int sides, string read, int waits)
    {
        var game = Game();
        var orc = Orc(Bite);
        using var thor = game.Connect(new PlayerState(50, "Thor", Yard, level: 50, "warrior", "human", sex: Sex.Male)
        {
            MaxHitPoints = 1000, HitPoints = 1000
        });
        thor.Context.Player.SetSkill(new SkillId(skill), 100);
        Fight(thor.Context.Player, orc);
        Dice100.Then(1, sides, 99);

        await Round(game);

        Assert.Equal([read, "An orc scrambles to its feet!"], thor.Lines());
        Assert.Equal((950, Position.Fighting, waits), (orc.HitPoints, orc.Position, orc.WaitState));
        Assert.Equal((1000, 0), (thor.Context.Player.HitPoints, thor.Context.Player.WaitState));
    }

    // ===== 5. It kills =====

    [Theory]
    [InlineData(TailLash, 1000, "Your tail lash snaps Runa in half. [10]", "The last thing you see is a huge tail. [10]",
        "Thor's tail snaps Runa in half.")]
    [InlineData(Pounce, 2000, "You pounce on Runa and proceed to rip him apart. [10]",
        "The last thing you see is Thor pouncing on you. [10]", "Thor pounces on Runa and proceeds to rip him apart.")]
    public async Task OneThatKills_IsToldByItsKill(int skill, int sides, string attacker, string victim, string room)
    {
        var game = Game();
        var thor = Knowing(game, skill);
        var runa = Player(game, "Runa");
        var onlooker = Player(game, "Onlooker");
        Fight(thor.Context.Player, runa.Context.Player);
        runa.Context.Player.HitPoints = -8;
        runa.Context.Player.Position = Position.MortallyWounded;
        Dice100.Then(1, sides, 1);

        await Round(game);

        Assert.Equal([attacker, victim, room], new[] { thor, runa, onlooker }.Select(reader => reader.Lines()[0]));
        Assert.DoesNotContain(runa.Context.Player, World.Population.Players);
        Assert.Null(thor.Context.Player.Fighting);
    }

    // ===== 6. A stunned player =====

    /// <summary>Neither what heals her nor what she types gets her up. Her own turn does, when the lost pass is over.</summary>
    [Theory]
    [InlineData("a game hour")]
    [InlineData("a cure")]
    [InlineData("wake")]
    [InlineData("flee")]
    public async Task StunnedInAFightWithHitPointsLeft_SheGetsUpOnHerTurn_AndNotBefore(string what)
    {
        var game = Game();
        var runa = Lashed(game, hitPoints: 1000);
        var player = runa.Context.Player;
        Assert.Equal((990, Position.Stunned, 1), (player.HitPoints, player.Position, player.WaitState));
        Assert.Equal(
            [
                "An elite guard lashes you with its tail. [10]",
                "You're stunned, but will probably regain consciousness again."
            ],
            runa.Lines());

        player.WaitState = 0; // so that what she types isn't held back by that
        await Happens(game, runa, what);

        Assert.Equal((Yard, Position.Stunned), (player.RoomId, player.Position));
        var read = runa.Lines();
        Assert.DoesNotContain(read, line => line.Contains("You regain"));
        if (what == "wake")
        {
            Assert.Equal(["You can't wake up in your current state."], read);
        }

        await Round(game);

        Assert.Single(runa.Lines(), line => line == GetsUp);
        Assert.Equal(Position.Fighting, player.Position);
    }

    [Fact]
    public async Task StunnedInAFightWithNoneLeft_SheStillGetsUpWhenSheIsHealed()
    {
        var game = Game();
        var runa = Lashed(game, hitPoints: 10);
        var player = runa.Context.Player;
        Assert.Equal((0, Position.Stunned), (player.HitPoints, player.Position));
        Assert.NotNull(player.Fighting);

        await Happens(game, runa, "a cure");

        Assert.True(player.HitPoints > 0);
        Assert.Equal(Position.Standing, player.Position);
    }

    // ===== 7. In order =====

    /// <summary>A mob's own goes first, whatever its number.</summary>
    [Fact]
    public async Task AMobsOwnTrigger_GoesBeforeWhatItsSkillsSay()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 50));
        guard.SetProficiency(new SkillId(UnfairFight), 100);
        var runa = Runa(game, guard);
        Draw(50);
        Dice100.Then(1, 1000, 1);

        await Round(game);
        Assert.Equal([Bashed, GetsUp], runa.Lines());
        Assert.Equal(0, Dice100.Rolls(1, 1000));
    }

    [Fact]
    public async Task WhenAMobsOwnTriggerFails_WhatItsSkillsSayIsTried()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 50));
        guard.SetProficiency(new SkillId(UnfairFight), 100);
        var runa = Runa(game, guard);
        Draw(51);
        Dice100.Then(1, 1000, 1);

        await Round(game);

        Assert.Equal([Pokes], runa.Lines());
    }

    [Fact]
    public async Task TheSkillsOwn_AreTriedByNumber()
    {
        var game = Game();
        var runa = Runa(game, GuardKnowing(Pounce, UnfairFight));
        Dice100.Then(1, 1000, 1).Then(1, 2000, 1);

        await Round(game);

        Assert.Equal([Pokes], runa.Lines());
        Assert.Equal(0, Dice100.Rolls(1, 2000));
    }

    // ===== 8. A mob's number replaces the skill's chance =====

    [Theory]
    [InlineData(30, 30, true)]
    [InlineData(30, 31, false)]
    [InlineData(0, 1, false)]
    public async Task AMobsOwnNumber_ReplacesTheSkillsChance_WhateverItsPercent(int number, int roll, bool happens)
    {
        var game = Game();
        var guard = Guard(new Trigger(new SkillId(UnfairFight), number));
        guard.SetProficiency(new SkillId(UnfairFight), 1);
        var runa = Runa(game, guard);
        Draw(roll);
        Dice100.Then(1, 1000, 0); // it would succeed, if it were rolled

        await Round(game);

        Assert.Equal([happens ? Pokes : Bites], runa.Lines());
        Assert.Equal((1, 0), (Dice100.Rolls(1, 100), Dice100.Rolls(1, 1000)));
    }

    // ===== 9. Not known =====

    [Fact]
    public async Task WhoeverDoesntKnowTheSkill_NeverRolls_AlsoWithANumberOfTheirOwn()
    {
        var game = Game();
        var guard = Guard(new Trigger(new SkillId(UnfairFight), 100));
        guard.SetProficiency(new SkillId(UnfairFight), 0);
        var runa = Runa(game, guard);

        await Round(game);

        Assert.Equal([Bites], runa.Lines());
        Assert.Equal((0, 0, 0), (Dice100.Rolls(1, 100), Dice100.Rolls(1, 1000), Dice100.Rolls(1, 2000)));
    }

    // ===== 10. Every attack =====

    [Fact]
    public async Task EveryPassAndTheOffHand_Roll()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Knowing(game, TailLash);
        var player = thor.Context.Player;
        player.SetSkill(SecondAttack, 100);
        player.SetSkill(DualWield, 100);
        player.Equip(Dagger(), EquipmentSlot.Wield);
        player.Equip(Dagger(), EquipmentSlot.Hold);
        Fight(player, orc);
        Dice100.Then(1, 120, 1).Then(1, 160, 1);

        await Round(game);

        Assert.Equal(3, Dice100.Rolls(1, 1000));
    }

    [Theory]
    [InlineData("kick orc", 0)]
    [InlineData("bash orc", 0)]
    [InlineData("backstab orc", 0)]
    [InlineData("kill orc", 1)]
    public async Task OnlyAnAttackNobodyPicked_Rolls(string line, int rolls)
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Basher(game);
        var player = thor.Context.Player;
        foreach (var skill in new[] { Kick, Backstab, new SkillId(TailLash) })
        {
            player.SetSkill(skill, 100);
        }

        player.Equip(Dagger(), EquipmentSlot.Wield);

        await game.Type(thor, line);

        Assert.Same(orc, player.Fighting);
        Assert.Equal(rolls, Dice100.Rolls(1, 1000));
    }

    // ===== 11. Waiting =====

    [Theory]
    [InlineData(0, true)]
    [InlineData(2, false)]
    public async Task WhileItsUserWaits_OnlyASkillThatCostsNothingIsTried(int cost, bool happens)
    {
        var gust = GustSkill();
        gust["waitStateRounds"] = cost;
        var game = Game(With(gust));
        var orc = Orc(Bite);
        var thor = Knowing(game, Gust);
        thor.Context.Player.WaitState = 2;
        Fight(thor.Context.Player, orc);

        await Round(game);

        Assert.Equal(happens, thor.Lines()[0] == "You blow an orc over! [7]");
        Assert.Equal(1, thor.Context.Player.WaitState);
    }

    // ===== 12. No command =====

    [Theory]
    [InlineData("pounce orc", Pounce)]
    [InlineData("unfair orc", UnfairFight)]
    [InlineData("tail orc", TailLash)]
    public async Task NoneOfThemCanBeTyped(string line, int skill)
    {
        var game = Game();
        Orc(Bite);
        var thor = Knowing(game, skill);

        await game.Type(thor, line);

        Assert.StartsWith("Unknown command.", Assert.Single(thor.Lines()));
        Assert.Null(thor.Context.Player.Fighting);
    }

    // ===== 13. Another skill is a file =====

    [Fact]
    public async Task AnotherSkillWithATrigger_IsOnlyAFile()
    {
        var game = Game(With(GustSkill()));
        var orc = Orc(Bite);
        var thor = Knowing(game, Gust);
        Fight(thor.Context.Player, orc);

        await Round(game);

        Assert.Equal(["You blow an orc over! [7]", "An orc scrambles to its feet!"], thor.Lines());
        Assert.Equal(993, orc.HitPoints);
    }

    [Fact]
    public async Task WithoutAKill_ItIsToldAsAHit()
    {
        var game = Game(With(GustSkill()));
        var orc = Orc(Bite);
        orc.HitPoints = 1;
        var thor = Knowing(game, Gust);
        Fight(thor.Context.Player, orc);

        await Round(game);

        Assert.Equal(["You blow an orc over! [7]", "An orc is dead!  R.I.P."], thor.Lines().Take(2));
    }

    // ===== 14. A formula that reads what isn't there =====

    [Fact]
    public void ATriggersFormulaThatReadsWhatIsntThere_StopsTheServer()
    {
        var gust = GustSkill();
        gust["trigger"]!["chance"] = "return skillPrecent > 5";
        using var content = new SkillContent();
        var root = content.Folder(With(gust), zones: false);

        var stopped = Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(root)));

        Assert.Contains($"{GustFile}, trigger.chance (skill 990 'gust')", stopped.Message);
        Assert.Contains("skillPrecent", stopped.Message);
    }

    // ===== 15. A formula that fails =====

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATriggersFormulaThatFails_IsLogged_AndTheNextIsTriedOrTheBlowComes(bool another)
    {
        var gust = GustSkill();
        gust["trigger"]!["chance"] = "return random(level, 5) > 0"; // no such range above level 5
        var skills = With(gust);
        var squall = GustSkill();
        squall["id"] = Squall;
        squall["slug"] = "squall";
        squall["name"] = "squall";
        skills.Add("squall.json", squall);
        var game = Game(skills);
        var guard = another ? GuardKnowing(Gust, Squall) : GuardKnowing(Gust);
        var runa = Runa(game, guard);
        game.Log.Clear();

        await Round(game);

        string[] read = another ? ["An elite guard blows you over! [7]", GetsUp] : [Bites];
        Assert.Equal(read, runa.Lines());
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.Contains("an elite guard", error.Message);
        Assert.Contains("skill 990", error.Message);
        Assert.Equal("gust.trigger.chance", Assert.IsType<FormulaEvaluationException>(error.Exception).FormulaName);
    }

    // ===== 16 and 18. The four mobs =====

    [Theory]
    [InlineData(12035)]
    [InlineData(12096)]
    [InlineData(13213)]
    [InlineData(14940)]
    public void TheFourMobs_KnowNoneOfTheRacialSkills(int id)
    {
        var mob = Enter(RealWorld.State.MobDefinitions[id]);

        Assert.All(new[] { ClawSkill, new SkillId(TailLash), new SkillId(Pounce) },
            skill => Assert.Equal(0, mob.GetProficiency(skill)));
    }

    [Theory]
    [InlineData(13213, 386, 90)] // ninjitsu
    [InlineData(13213, 321, 50)] // martial arts
    [InlineData(14940, 322, 100)] // critical hit
    [InlineData(14940, 339, 100)] // blindfight
    [InlineData(14940, 321, 100)]
    [InlineData(14940, 373, 100)] // pugilism
    public void TheirOtherSkills_AreAsBefore(int id, int skill, int percent) =>
        Assert.Equal(percent, Enter(RealWorld.State.MobDefinitions[id]).GetProficiency(new SkillId(skill)));

    [Theory]
    [InlineData(12035, 5, 4, 7, 3)]
    [InlineData(12096, 5, 1, 10, 11)]
    [InlineData(13213, 20, 1, 54, 55)]
    public void ThreeOfThem_ClawWithTheDiceOfTheirBlow(int id, int rolls, int count, int sides, int bonus)
    {
        var mob = RealWorld.State.MobDefinitions[id];
        var drawn = Enumerable.Range(1, 100).Select(mob.Draw).Cast<MobAttack.Blow>().ToList();

        Assert.Equal(rolls, drawn.Count(blow => blow.DamageType == DamageType.Claw));
        Assert.Equal(100 - rolls, drawn.Count(blow => blow.DamageType == DamageType.Hit));
        Assert.All(drawn, blow => Assert.Equal(new Dice(count, sides, bonus), blow.Dice));
    }

    [Fact]
    public async Task TheNinjasClaw_IsAnOrdinaryBlow()
    {
        var game = Game();
        var runa = Runa(game, Enter(RealWorld.State.MobDefinitions[13213]), hitPoints: 4000);
        Draw(81);

        await Round(game);

        Assert.Contains("claws you", Assert.Single(runa.Lines()));
        var player = runa.Context.Player;
        Assert.True(player.HitPoints < 4000);
        Assert.Equal((Position.Fighting, 0), (player.Position, player.WaitState));
        Assert.Empty(player.Affects);
    }

    // ===== 17. An administrator =====

    [Fact]
    public async Task ThorGetsTailLashFromAnAdministrator_AndItHappensByItself()
    {
        using var game = new TestGame(World, Dice100, admin: true);
        var orc = Orc(Bite);
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor", hitPoints: 1000);

        await game.Type(freya, "skillset thor \"tail lash\" 100");
        Fight(thor.Context.Player, orc);
        Dice100.Then(1, 1000, 99);
        await Round(game);

        Assert.Contains("You lash an orc with your tail. [10]", thor.Lines());
    }

    // ===== Helpers =====

    private TestConnection Knowing(TestGame game, int skill)
    {
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.SetSkill(new SkillId(skill), 100);
        return thor;
    }

    /// <summary>Without triggers of its own.</summary>
    private MobInstance GuardKnowing(params int[] skills)
    {
        var guard = Guard();
        foreach (var skill in skills)
        {
            guard.SetProficiency(new SkillId(skill), 100);
        }

        return guard;
    }

    /// <summary>Whoever joins last goes first.</summary>
    private static void Fight(ICombatant first, ICombatant second)
    {
        second.Position = Position.Fighting;
        second.Fighting = first;
        first.Position = Position.Fighting;
        first.Fighting = second;
    }

    /// <summary>Runa, whom a guard has just attacked with its tail, between two rounds.</summary>
    private TestConnection Lashed(TestGame game, short hitPoints)
    {
        var guard = GuardKnowing(TailLash);
        var runa = Player(game, "Runa", hitPoints);
        Dice100.Then(1, 1000, 99);
        game.Run<KillCommand>(guard, "runa");
        return runa;
    }

    private async Task Happens(TestGame game, TestConnection runa, string what)
    {
        switch (what)
        {
            case "a game hour":
                game.Regenerate();
                break;
            case "a cure":
                var freya = Player(game, "Freya");
                freya.Context.Player.SetSpell(new SpellId(16), 100);
                await game.Type(freya, "cast 'cure light' runa");
                Assert.Contains(freya.Lines(), line => line.StartsWith("You cast cure light on Runa"));
                break;
            default:
                await game.Type(runa, what);
                break;
        }
    }

    private static ObjectInstance Dagger() =>
        Item("Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 4, DamageType.Stab, 0) });

    private static SkillTree With(JsonObject gust)
    {
        var skills = SkillTree.Shipped();
        skills.Add("gust.json", gust);
        return skills;
    }

    /// <summary>It always happens and always hits: 7 damage, and the victim falls and loses a pass.</summary>
    private static JsonObject GustSkill() => JsonNode.Parse("""
        {
          "version": 1, "id": 990, "slug": "gust", "name": "gust", "status": "active",
          "targetType": "SingleEnemy",
          "minimumPosition": "Fighting",
          "trigger": { "when": "attack", "chance": "return skillPercent > 0" },
          "onHit": [
            { "kind": "damage", "amount": 7, "fallsTo": "Sitting" },
            { "kind": "wait", "rounds": 1 }
          ],
          "messages": [
            { "hit": { "attacker": "You blow $N over!", "victim": "$n blows you over!", "room": "$n blows $N over!" } }
          ]
        }
        """)!.AsObject();
}
