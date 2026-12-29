using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>
/// The five passes of a round, the same for players and mobs (docs/intents/58-one-round-for-everyone.md), as those in the
/// room read them. Players may fight each other here, and there are ways out.
/// </summary>
public sealed class CombatRoundPassTests() : MobFight(RoomFlags.PkOk, waysOut: true)
{
    private const int CostsNothing = 345; // one the game doesn't have yet

    private const string Bashed = "An elite guard sends you sprawling with a powerful bash! [10]";
    private const string GetsUp = "You regain your senses and scramble to your feet.";

    private static readonly SkillId SecondAttack = new(304);
    private static readonly SkillId ThirdAttack = new(326);
    private static readonly SkillId FourthAttack = new(327);
    private static readonly SkillId DualWield = new(317);
    private static readonly SkillId Rescue = new(325);

    // ===== 1. Interleaved =====

    /// <summary>An orc that was standing spends the first pass getting into the fighting position, and nobody reads it.</summary>
    [Fact]
    public async Task ThorStartsTheFight_AndTheOrcComesFirstInEachPass()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        KnowsEveryAttack(orc);
        KnowsEveryAttack(thor.Context.Player);

        await game.Type(thor, "kill orc");
        onlooker.Lines();
        await Round(game);
        Assert.Equal(["Thor", "orc", "Thor", "orc", "Thor", "orc", "Thor", "orc", "Thor"], WhoActed(onlooker));

        await Round(game);
        Assert.Equal(["orc", "Thor", "orc", "Thor", "orc", "Thor", "orc", "Thor", "orc", "Thor"], WhoActed(onlooker));
    }

    [Fact]
    public async Task TheOrcStartsTheFight_AndThorComesFirstInEachPass()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        KnowsEveryAttack(orc);
        KnowsEveryAttack(thor.Context.Player);

        game.Run<KillCommand>(orc, "thor");
        await Round(game);
        onlooker.Lines();

        await Round(game);
        Assert.Equal(["Thor", "orc", "Thor", "orc", "Thor", "orc", "Thor", "orc", "Thor", "orc"], WhoActed(onlooker));
    }

    // ===== 2. The same rule =====

    /// <summary>Both know it at 50, and get it when they roll below that.</summary>
    [Theory]
    [InlineData(304, 120)]
    [InlineData(326, 140)]
    [InlineData(327, 160)]
    [InlineData(317, 160)]
    public async Task WithTheSameSkillAndTheSameRoll_BothGetTheAttack_OrNeither(int skill, int difficulty)
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);
        orc.SetProficiency(new SkillId(skill), 50);
        thor.Context.Player.SetProficiency(new SkillId(skill), 50);
        orc.Equip(Weapon(DamageType.Slash), EquipmentSlot.Hold);
        thor.Context.Player.Equip(Weapon(DamageType.Slash), EquipmentSlot.Hold);
        Dice100.Then(1, difficulty, 49, 49, 50, 50);

        await Round(game);
        Assert.Equal(["orc", "Thor", "orc", "Thor"], WhoActed(onlooker));

        await Round(game);
        Assert.Equal(["orc", "Thor"], WhoActed(onlooker));
        Assert.Equal(4, Dice100.Rolls(1, difficulty));
    }

    // ===== 3 and 4. Someone dies in the middle =====

    /// <summary>His bare hands do 3, so his second blow kills it. The room reads its death last.</summary>
    [Fact]
    public async Task WhenThorKillsTheOrcInTheSecondPass_ItGivesNoMore_AndNobodyAttacksACorpse()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);
        KnowsEveryAttack(orc);
        KnowsEveryAttack(thor.Context.Player, offHand: false);
        orc.HitPoints = 4;

        await Round(game);

        var read = onlooker.Lines().ToList();
        Assert.Equal(["An orc is dead!  R.I.P.", "Your blood freezes as you hear an orc's death cry."], read[^2..]);
        Assert.Equal(["orc", "Thor", "orc", "Thor"], WhoActed(read[..^2]));
        Assert.Single(Corpses());
        Assert.Null(thor.Context.Player.Fighting);
    }

    /// <summary>The troll's third blow draws Thor in again. He is the newest then, and has his turn from the next pass.</summary>
    [Fact]
    public async Task WhenTheOrcIsDead_TheTrollAttacksOnInTheSameRound_AndThorTurnsToItWhenItHitsHim()
    {
        var game = Game();
        var orc = Orc(Bite);
        var troll = Enter(Definition("troll", "a troll", Bite));
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);
        Fight(troll, thor.Context.Player);
        foreach (var body in new ICombatant[] { orc, troll, thor.Context.Player })
        {
            KnowsEveryAttack(body, offHand: false);
        }

        orc.HitPoints = 4;

        await Round(game);

        Assert.Equal(
            ["troll", "orc", "Thor", "troll", "orc", "Thor", "troll", "Thor", "troll"],
            WhoActed(onlooker.Lines().Where(line => !line.Contains("R.I.P.") && !line.Contains("death cry"))));
        Assert.Same(troll, thor.Context.Player.Fighting);
    }

    // ===== 5. The off hand =====

    /// <summary>The orc's bite does 12, and 4 more with the sword in its off hand.</summary>
    [Theory]
    [InlineData("Weapon", true)]
    [InlineData("Light", false)]
    [InlineData(null, false)]
    public async Task TheFifthAttack_TakesAWeaponInTheOffHand(string? held, bool given)
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        Fight(thor.Context.Player, orc);
        Fight(orc, thor.Context.Player);
        orc.SetProficiency(DualWield, 100);
        thor.Context.Player.SetProficiency(DualWield, 100);
        thor.Context.Player.Equip(Weapon(DamageType.Slash), EquipmentSlot.Wield);
        if (held is not null)
        {
            orc.Equip(held == "Weapon" ? Weapon(DamageType.Stab) : Item(held), EquipmentSlot.Hold);
            thor.Context.Player.Equip(held == "Weapon" ? Weapon(DamageType.Stab) : Item(held), EquipmentSlot.Hold);
        }

        Dice100.Then(1, 160, 1, 1);

        await Round(game);

        var read = onlooker.Lines().ToList();
        string[] acted = given ? ["orc", "Thor", "orc", "Thor"] : ["orc", "Thor"];
        Assert.Equal(acted, WhoActed(read));
        Assert.Contains("slash", read[1]);
        Assert.Equal(given, read[^1].Contains("pierce"));
        Assert.Equal(given ? 1000 - 12 - 16 : 1000 - 12, thor.Context.Player.HitPoints);
        Assert.Equal(given ? 2 : 0, Dice100.Rolls(1, 160));
    }

    // ===== 6. Bashed between rounds =====

    /// <summary>Thor gives his four blows. The orc's first line is where it scrambles up.</summary>
    [Theory]
    [InlineData(1, new[] { "Thor", "orc", "Thor", "orc", "Thor", "orc", "Thor" })]
    [InlineData(2, new[] { "Thor", "Thor", "orc", "Thor", "orc", "Thor" })]
    public async Task AnOrcThorBashes_LosesAPassForEachBash_AndOneToGetUp(int bashes, string[] acted)
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Basher(game);
        var onlooker = Player(game, "Onlooker");
        KnowsEveryAttack(orc, offHand: false);
        KnowsEveryAttack(thor.Context.Player, offHand: false);
        for (var bash = 0; bash < bashes; bash++)
        {
            thor.Context.Player.WaitState = 0;
            await game.Type(thor, "bash orc");
        }

        onlooker.Lines();
        await Round(game);

        var read = onlooker.Lines().ToList();
        Assert.Equal(acted, WhoActed(read));
        Assert.Equal("An orc scrambles to its feet!", read.First(line => line.StartsWith("An orc")));
    }

    // ===== 7. Bashed in a pass =====

    /// <summary>The guard started the fight, so she comes first: a blow in pass 1, and the next in pass 4.</summary>
    [Fact]
    public async Task BashedAfterHerTurn_SheLosesTheNextTwoPasses()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 100));
        var runa = Player(game, "Runa", hitPoints: 1000);
        Fight(guard, runa.Context.Player);
        Fight(runa.Context.Player, guard);
        KnowsEveryAttack(runa.Context.Player, offHand: false);
        Dice100.Forget();

        await Round(game);

        var read = runa.Lines().ToList();
        Assert.Equal(4, read.Count);
        Assert.Contains("an elite guard", read[0]);
        Assert.Equal([Bashed, GetsUp], read[1..3]);
        Assert.Contains("an elite guard", read[3]);
        Assert.Equal((0, 0, 1), (Dice100.Rolls(1, 120), Dice100.Rolls(1, 140), Dice100.Rolls(1, 160)));
    }

    /// <summary>The guard's first attack is a blow, and its off hand's is the bash.</summary>
    [Fact]
    public async Task BashedInTheLastPass_SheGetsUpInTheFirstOfTheNextRound()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 50));
        guard.SetProficiency(DualWield, 100);
        guard.Equip(Weapon(DamageType.Slash), EquipmentSlot.Hold);
        var runa = Player(game, "Runa", hitPoints: 1000);
        Fight(runa.Context.Player, guard);
        Fight(guard, runa.Context.Player);
        Dice100.Then(1, 160, 1);
        Draw(51, 50);

        await Round(game);
        Assert.Equal(Bashed, runa.Lines()[^1]);
        Assert.Equal(Position.Sitting, runa.Context.Player.Position);
        var hitPoints = guard.HitPoints;
        Assert.True(hitPoints < 1000);

        await Round(game);
        Assert.Contains(GetsUp, runa.Lines());
        Assert.Equal((Position.Fighting, hitPoints), (runa.Context.Player.Position, guard.HitPoints));
    }

    // ===== 8. A bash that fails =====

    [Fact]
    public async Task AGuardThatFailsItsBash_ScramblesUpInTheNextPass_AndAttacksInTheOneAfter()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 100));
        KnowsEveryAttack(guard, offHand: false);
        guard.SetProficiency(FourthAttack, 0);
        Runa(game, guard, hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        Dice100.Then(1, 101, 101);

        await Round(game);

        var read = onlooker.Lines().ToList();
        Assert.Equal(4, read.Count);
        Assert.Equal("An elite guard tries to bash Runa but ends up eating dirt.", read[0]);
        Assert.Equal("Runa avoids being bashed by an elite guard who loses its balance and falls!", read[1]);
        Assert.Equal("An elite guard scrambles to its feet!", read[2]);
        Assert.Contains("bite", read[3]);
    }

    // ===== 9 and 10. Triggers and waiting =====

    [Fact]
    public async Task ASkillThatCostsWaiting_TriggersOnceInARound_AndTheRestAreBlows()
    {
        var game = Game();
        var guard = Guard(new Trigger(Kick, 100));
        KnowsEveryAttack(guard, offHand: false);
        var runa = Runa(game, guard, hitPoints: 1000);

        await Round(game);

        var read = runa.Lines().ToList();
        Assert.Equal(4, read.Count);
        Assert.Equal("You're hit in solar plexus, wow, this is breathtaking!! [5]", read[0]);
        Assert.All(read.Skip(1), line => Assert.Contains("bite", line));
    }

    [Fact]
    public async Task ASkillThatCostsNothing_TriggersInEveryPass()
    {
        var game = Game(new Free());
        var guard = Guard(new Trigger(new SkillId(CostsNothing), 100));
        KnowsEveryAttack(guard);
        var runa = Runa(game, guard, hitPoints: 1000);

        await Round(game);

        Assert.Equal(Enumerable.Repeat("An elite guard circles around you.", 5), runa.Lines());
    }

    [Fact]
    public async Task ATriggerIsRolledAtEachAttack()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 50));
        KnowsEveryAttack(guard, offHand: false);
        guard.SetProficiency(ThirdAttack, 0);
        guard.SetProficiency(FourthAttack, 0);
        var runa = Runa(game, guard, hitPoints: 1000);
        Draw(51, 50);

        await Round(game);

        var read = runa.Lines().ToList();
        Assert.Contains("bite", read[0]);
        Assert.Equal([Bashed, GetsUp], read[1..]);
    }

    [Fact]
    public async Task Waiting_IsCountedOnceARound_AndNotOnceAPass()
    {
        var game = Game();
        var guard = Guard(new Trigger(Bash, 100));
        KnowsEveryAttack(guard);
        var runa = Runa(game, guard, hitPoints: 4000);
        var bashes = new List<int>();

        for (var round = 1; round <= 5; round++)
        {
            await Round(game);
            bashes.Add(runa.Lines().Count(line => line == Bashed));
        }

        Assert.Equal([1, 0, 1, 0, 1], bashes);
    }

    // ===== 11. Wimpy =====

    /// <summary>Two bites of 12 take her below it. The last the room reads of her is that she panics.</summary>
    [Fact]
    public async Task WhoFleesInTheSecondPass_GivesNoMoreBlows_AndGetsNone()
    {
        var game = Game();
        var orc = Orc(Bite);
        var runa = Player(game, "Runa", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        Fight(runa.Context.Player, orc);
        Fight(orc, runa.Context.Player);
        KnowsEveryAttack(orc);
        KnowsEveryAttack(runa.Context.Player);
        runa.Context.Player.WimpyLevel = 980;

        await Round(game);

        var read = onlooker.Lines().ToList();
        Assert.Equal("Runa panics, and attempts to flee.", read[^1]);
        Assert.Equal(["orc", "Runa", "orc"], WhoActed(read[..^1]));
        Assert.Equal((Alley, 976), (runa.Context.Player.RoomId, runa.Context.Player.HitPoints));
        Assert.Equal(Yard, orc.RoomId);
        Assert.Null(orc.Fighting);
    }

    /// <summary>The orc spends the first pass getting into position, as anyone standing does, and attacks in the next three.</summary>
    [Fact]
    public async Task WhenTheBasherFlees_TheOrcLosesNoPassForItInItsNextFight()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Basher(game);
        var runa = Player(game, "Runa", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        KnowsEveryAttack(orc, offHand: false);

        await game.Type(thor, "bash orc");
        Assert.Equal(Position.Sitting, orc.Position);
        thor.Context.Player.WaitState = 0;
        await game.Type(thor, "flee");
        Assert.Equal(Alley, thor.Context.Player.RoomId);
        await game.Type(runa, "kill orc");
        onlooker.Lines();

        await Round(game);

        Assert.Equal(["Runa", "orc", "orc", "orc"], WhoActed(onlooker));
    }

    // ===== 12. The order =====

    [Fact]
    public async Task WhoeverJoinedLastGoesFirst_AndAnotherOpponentKeepsThePlace()
    {
        var game = Game();
        var orc = Orc(Bite);
        var other = Orc(Bite);
        var thor = Player(game, "Thor", hitPoints: 1000);
        var runa = Player(game, "Runa", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        orc.Position = Position.Fighting;
        World.Population.Move(other, Alley);
        await game.Type(thor, "kill orc");
        await game.Type(runa, "kill orc");
        onlooker.Lines();

        await Round(game);
        Assert.Equal(["Runa", "orc", "Thor"], WhoActed(onlooker));

        World.Population.Move(other, Yard);
        thor.Context.Player.Fighting = other;
        await Round(game); // Thor's hit draws the other orc in, as the newest
        Assert.Equal(["Runa", "orc", "Thor"], WhoActed(onlooker));

        CombatCalculator.StopFighting(thor.Context.Player);
        Fight(thor.Context.Player, orc);
        CombatCalculator.StopFighting(other);
        await Round(game);
        Assert.Equal(["Thor", "Runa", "orc"], WhoActed(onlooker));
    }

    /// <summary>The troll has no part in the fight when the round begins. Thor's first blow draws it in.</summary>
    [Fact]
    public async Task WhoeverIsDrawnInDuringAPass_HasTheirFirstTurnInTheNext_AndGoesFirstInIt()
    {
        var game = Game();
        var orc = Orc(Bite);
        var troll = Enter(Definition("troll", "a troll", Bite));
        var thor = Player(game, "Thor", hitPoints: 1000);
        var onlooker = Player(game, "Onlooker");
        Fight(thor.Context.Player, troll);
        Fight(orc, thor.Context.Player);
        troll.Position = Position.Fighting;
        foreach (var body in new ICombatant[] { orc, troll, thor.Context.Player })
        {
            KnowsEveryAttack(body, offHand: false);
        }

        await Round(game);

        Assert.Equal(
            ["orc", "Thor", "troll", "orc", "Thor", "troll", "orc", "Thor", "troll", "orc", "Thor"],
            WhoActed(onlooker));
    }

    /// <summary>The rescuer joins, then the mob, so it goes first; the one rescued is in no fight.</summary>
    [Fact]
    public async Task ARescue_IsANewFightForBoth()
    {
        var game = Game();
        var orc = Orc(Bite);
        var runa = Player(game, "Runa", hitPoints: 1000);
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.SetProficiency(Rescue, 100);
        Fight(orc, runa.Context.Player);
        Fight(runa.Context.Player, orc);
        var before = runa.Context.Player.JoinedFight;

        await game.Type(thor, "rescue runa");

        Assert.Null(runa.Context.Player.Fighting);
        Assert.Same(thor.Context.Player, orc.Fighting);
        Assert.True(thor.Context.Player.JoinedFight > before);
        Assert.True(orc.JoinedFight > thor.Context.Player.JoinedFight);
    }

    // ===== 13. Mob against mob =====

    /// <summary>The one that kills gains experience for it silently, as from a player, and the player who looks on none.</summary>
    [Fact]
    public async Task TwoMobsFight_AndTheOneThatDiesLeavesItsCorpse()
    {
        var game = Game();
        var goblin = Enter(Definition("goblin", "a goblin", Bite));
        var orc = Orc(Bite);
        var onlooker = Player(game, "Onlooker");
        Fight(goblin, orc);
        Fight(orc, goblin);
        KnowsEveryAttack(goblin);
        KnowsEveryAttack(orc, offHand: false);
        goblin.HitPoints = 20;
        goblin.Experience = 40;
        var experience = (Orc: orc.Experience, Onlooker: onlooker.Context.Player.Experience);

        await Round(game);

        var read = onlooker.Lines().ToList();
        Assert.Equal(["A goblin is dead!  R.I.P.", "Your blood freezes as you hear a goblin's death cry."], read[^2..]);
        Assert.Equal(["orc", "goblin", "orc"], WhoActed(read[..^2]));
        Assert.Single(Corpses());
        Assert.False(World.Population.IsInWorld(goblin));
        Assert.Null(orc.Fighting);

        // Two bites of 12 at a level 10 goblin are 120. The kill is a quarter of the goblin's own: its 40, and 60 for its bite
        Assert.Equal(experience.Orc + 120 + 25, orc.Experience);
        Assert.Equal(experience.Onlooker, onlooker.Context.Player.Experience);
    }

    // ===== 15. The real classes =====

    /// <summary>
    /// How well each class knows its attacks at level 50, and that it attacks as often as those chances say: a roll of 1 to
    /// the difficulty that is below the skill.
    /// </summary>
    [Theory]
    [InlineData("Warrior", 100, 100, 50)]
    [InlineData("MagicUser", 100, 100, 50)]
    [InlineData("Cleric", 100, 100, 50)]
    [InlineData("Normal", 100, 100, 50)]
    [InlineData("Thief", 50, 0, 0)]
    public async Task AMobOfLevel50_AttacksAsOftenAsItsClassSays(string mobClass, int second, int third, int fourth)
    {
        const int rounds = 2000;
        using var zones = new ZoneFolder();
        zones.With([], [$$"""
            { "Id": 3098, "Name": "fighter", "ShortDescription": "the fighter", "Level": 50, "Class": "{{mobClass}}",
              "Attacks": [{ "Type": "bite", "Chance": 100, "DamageDice": "1d4" }] }
            """], []);
        var content = ContentLoader.MobSkills(Path.Combine(RealWorld.RepositoryRoot, "content"));
        var fighter = Enter(Assert.Single(ContentLoader.LoadFromZoneFiles(zones.Zones, mobSkills: content).Mobs));
        Assert.Equal(
            (second, third, fourth),
            (fighter.GetProficiency(SecondAttack), fighter.GetProficiency(ThirdAttack),
                fighter.GetProficiency(FourthAttack)));

        // Counted and not read: reading a connection takes 50 ms, and these are thousands of rounds
        var attacks = new AttacksBy(fighter);
        using var game = new TestGame(World, new Random(20261227), listener: attacks);
        var runa = Runa(game, fighter, hitPoints: 4000);
        var combat = game.Service<CombatRound>();
        for (var round = 0; round < rounds; round++)
        {
            runa.Context.Player.HitPoints = 4000;
            await combat.RunAsync((_, _) => Task.CompletedTask);
        }

        var expected = 1 + Chance(second, 120) + Chance(third, 140) + Chance(fourth, 160);
        Assert.InRange((double)attacks.Count / rounds, expected - 0.08, expected + 0.08);

        static double Chance(int skill, int difficulty) => Math.Max(0, skill - 1) / (double)difficulty;
    }

    // ===== Helpers =====

    /// <summary>In the fighting position. The one who is put in a fight last goes first.</summary>
    private static void Fight(ICombatant body, ICombatant opponent)
    {
        body.Fighting = opponent;
        body.Position = Position.Fighting;
    }

    /// <summary>Knows the four extra attacks, and every roll for one gives it.</summary>
    /// <param name="offHand">With a sword in the off hand, for the fifth</param>
    private void KnowsEveryAttack(ICombatant body, bool offHand = true)
    {
        foreach (var skill in new[] { SecondAttack, ThirdAttack, FourthAttack, DualWield })
        {
            switch (body)
            {
                case MobInstance mob:
                    mob.SetProficiency(skill, 100);
                    break;
                case PlayerState player:
                    player.SetProficiency(skill, 100);
                    break;
            }
        }

        if (offHand)
        {
            _ = body switch
            {
                MobInstance mob => mob.Equip(Weapon(DamageType.Slash), EquipmentSlot.Hold),
                PlayerState player => player.Equip(Weapon(DamageType.Slash), EquipmentSlot.Hold),
                _ => false
            };
        }

        foreach (var difficulty in new[] { 120, 140, 160 })
        {
            Dice100.Then(1, difficulty, Enumerable.Repeat(1, 50).ToArray());
        }
    }

    private static ObjectInstance Weapon(DamageType damageType) =>
        Item("Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 4, damageType, 0) });

    private static List<string> WhoActed(TestConnection onlooker) => WhoActed(onlooker.Lines());

    /// <summary>Who each line is about: "Thor" of "Thor hits an orc", and "orc" of "An orc bites Thor".</summary>
    private static List<string> WhoActed(IEnumerable<string> lines) => lines
        .Select(line => line.Split(' '))
        .Select(words => words[0] is "A" or "An" ? words[1] : words[0])
        .ToList();

    private IEnumerable<ObjectInstance> Corpses() =>
        World.GetObjectsInRoom(Yard).Where(thing => thing.Definition.Name.Contains("corpse"));

    /// <summary>Counts one body's attacks, misses included.</summary>
    private sealed class AttacksBy(ICombatant body) : ICombatListener
    {
        public int Count { get; private set; }

        public void Hurt(ICombatant attacker, ICombatant victim)
        {
            if (attacker == body)
            {
                Count++;
            }
        }
    }

    /// <summary>A skill that costs no waiting.</summary>
    private sealed class Free : IAttackSkill
    {
        public SkillId Id { get; } = new(CostsNothing);

        public int WaitRounds => 0;

        public string? WhyNot(ICombatant attacker) => null;

        public SkillResult Use(Attack attack) => SkillResult.Succeeded(attack.Messages(
            toAttacker: "You circle around $N.",
            toVictim: "$n circles around you.",
            toOthers: "$n circles around $N."));
    }
}
