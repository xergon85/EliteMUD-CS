using System.Text.Json.Nodes;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Combat;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Skills;

/// <summary>
/// Skills that are made by their files (docs/intents/60-kick-and-bash-from-files.md), as those in the room read them.
/// Stomp is a file only these tests have. Players may fight each other here, and there are ways out.
/// </summary>
public sealed class ContentSkillTests() : MobFight(RoomFlags.PkOk, waysOut: true)
{
    private const string GetsUp = "You regain your senses and scramble to your feet.";
    private const string StompFile = "rules/skills/stomp.json";

    private static readonly SkillId Stomp = new(990);

    // ===== 1 to 4. Kick's texts =====

    /// <summary>One draw for all three, and the number after the attacker's and the victim's line, but for a miss.</summary>
    [Theory]
    [InlineData("hit", 1, "Your boots need polishing again -- blood all over... [5]",
        "Thor wipes his boots in your face! [5]", "Thor wipes his boots in the face of Runa!")]
    [InlineData("hit", 2, "Your kick hits Runa in the solar plexus! [5]",
        "You're hit in solar plexus, wow, this is breathtaking!! [5]",
        "Thor kicks Runa in solar plexus, Runa is rendered breathless!")]
    [InlineData("miss", 1, "Your beautiful full-circle kick misses Runa by a mile.",
        "Thor makes a nice ballet step which plants a foot a mile above your head.",
        "Thor makes a nice ballet step which plants a foot a mile above Runa's head.")]
    [InlineData("miss", 2, "You miss your kick at Runa's groin, much to his relief...",
        "Thor misses a kick at your groin, you breathe lighter now...",
        "Thor misses a kick at Runa's groin, much to Runa's relief...")]
    [InlineData("kill", 1, "Your kick at Runa's kidneys made him die. [5]",
        "Thor kills you by kicking your kidneys in! [5]", "Runa dies from Thor's last kick in his kidneys!")]
    [InlineData("kill", 2, "Your kick at Runa's face splits his head open -- YUMMY! [5]",
        "Thor aims a kick at your face. It splits your head in two! [5]",
        "Thor neatly kicks Runa's head into pieces -- YUMMY!")]
    public async Task AKick_IsToldByOneOfItsTwoSets(string outcome, int set, string attacker, string victim, string room)
    {
        var game = Game();
        var thor = Knowing(game, Kick);
        var runa = Player(game, "Runa");
        var onlooker = Player(game, "Onlooker");
        if (outcome == "kill")
        {
            runa.Context.Player.HitPoints = -8;
            runa.Context.Player.Position = Position.MortallyWounded;
        }

        Dice100.Then(1, 101, outcome == "miss" ? 101 : 1).Then(1, 2, set);

        await game.Type(thor, "kick runa");

        Assert.Equal([attacker, victim, room], new[] { thor, runa, onlooker }.Select(reader => reader.Lines()[0]));
        Assert.Equal(3, thor.Context.Player.WaitState);
        Assert.Equal(outcome == "kill" ? null : runa.Context.Player, thor.Context.Player.Fighting);
        Assert.Equal(outcome != "kill", World.Population.Players.Contains(runa.Context.Player));
    }

    /// <summary>What the hit did to him comes after its text.</summary>
    [Fact]
    public async Task AKillingKick_IsFollowedByWhatFollowsAnyDeath()
    {
        var game = Game();
        var orc = Orc(Bite);
        orc.HitPoints = 1;
        var thor = Knowing(game, Kick);
        Dice100.Then(1, 2, 1);

        await game.Type(thor, "kick orc");

        Assert.Equal(
            ["Your kick at an orc's kidneys made it die. [5]", "An orc is dead!  R.I.P."], thor.Lines().Take(2));
        Assert.DoesNotContain(orc, World.Population.MobsIn(Yard));
    }

    // ===== 6. A bash that misses =====

    [Fact]
    public async Task ABashThatMisses_IsTwoLinesForEveryone()
    {
        var game = Game();
        var thor = Basher(game);
        var runa = Player(game, "Runa");
        var onlooker = Player(game, "Onlooker");
        Dice100.Then(1, 101, 101);

        await game.Type(thor, "bash runa");

        Assert.Equal(
            [
                "You try to bash Runa but kiss the ground instead.",
                "As Runa avoids your bash, you topple over and fall to the ground!"
            ],
            thor.Lines());
        Assert.Equal(
            ["Thor tries to bash you but fails.", "You dodge a bash from Thor who loses his balance and falls!"],
            runa.Lines());
        Assert.Equal(
            [
                "Thor tries to bash Runa but ends up eating dirt.",
                "Runa avoids being bashed by Thor who loses his balance and falls!"
            ],
            onlooker.Lines());
        Assert.Equal((Position.Sitting, 100), (thor.Context.Player.Position, runa.Context.Player.HitPoints));
        Assert.Same(thor.Context.Player, runa.Context.Player.Fighting);
    }

    // ===== 13. A new skill is a file =====

    [Fact]
    public async Task ASkillWithAWord_IsTyped()
    {
        var game = Game(With(StompSkill()));
        var orc = Orc(Bite);
        var thor = Knowing(game, Stomp);

        await game.Type(thor, "stomp");
        Assert.Equal(["Stomp who?"], thor.Lines());

        await game.Type(thor, "stomp orc");
        Assert.Equal(["You stomp on an orc! [7]"], thor.Lines());
        Assert.Equal((993, Position.Stunned, 1), (orc.HitPoints, orc.Position, orc.WaitState));
    }

    [Fact]
    public async Task WithoutAWord_ItIsNoCommand_ButStillTriggers()
    {
        var stomp = StompSkill();
        stomp.Remove("command");
        var game = Game(With(stomp));
        var runa = Runa(game, Guard(new Trigger(Stomp, 100)));
        var thor = Knowing(game, Stomp);

        await game.Type(thor, "stomp guard");
        Assert.StartsWith("Unknown command.", Assert.Single(thor.Lines()));

        await Round(game);
        Assert.Equal(
            [
                "An elite guard stomps on you! [7]",
                "You're stunned, but will probably regain consciousness again.", // as after any hit that leaves her stunned
                GetsUp
            ],
            runa.Lines());
    }

    // ===== 14. Stunned with hit points left =====

    /// <summary>She can't flee, and another's blow doesn't get her up. In the round she loses a pass, and gets up.</summary>
    [Fact]
    public async Task AStunnedPlayerWithHitPointsLeft_GetsUpInTheRound_AndNotBefore()
    {
        var game = Game(With(StompSkill()));
        var thor = Knowing(game, Stomp);
        var runa = Player(game, "Runa", hitPoints: 1000);
        var player = runa.Context.Player;

        await game.Type(thor, "stomp runa");
        Assert.Equal((993, Position.Stunned, 1), (player.HitPoints, player.Position, player.WaitState));

        player.WaitState = 0;
        await game.Type(runa, "flee");
        Assert.Equal((Yard, Position.Stunned), (player.RoomId, player.Position));

        game.Run<KillCommand>(Orc(Bite), "runa");
        Assert.True(player.HitPoints < 993);
        Assert.Equal(Position.Stunned, player.Position);
        runa.Lines();

        await Round(game);
        Assert.Single(runa.Lines(), line => line == GetsUp);
        Assert.Equal((Position.Fighting, 1000), (player.Position, thor.Context.Player.HitPoints));

        await Round(game);
        Assert.True(thor.Context.Player.HitPoints < 1000);
    }

    [Fact]
    public async Task AStunnedMobWithHitPointsLeft_GetsUpInTheRound()
    {
        var game = Game(With(StompSkill()));
        var orc = Orc(Bite);
        var thor = Knowing(game, Stomp);

        await game.Type(thor, "stomp orc");
        Assert.Equal(Position.Stunned, orc.Position);
        thor.Lines();

        await Round(game);
        Assert.Contains("An orc scrambles to its feet!", thor.Lines());
        Assert.Equal((Position.Fighting, 1000), (orc.Position, thor.Context.Player.HitPoints));

        await Round(game);
        Assert.Equal(988, thor.Context.Player.HitPoints);
    }

    /// <summary>With 7 hit points the stomp leaves her none, and then she stays down.</summary>
    [Theory]
    [InlineData(1000, Position.Standing)]
    [InlineData(7, Position.Stunned)]
    public async Task WhenTheAttackerIsGone_WhoeverHasHitPointsLeftStands(short hitPoints, Position after)
    {
        var game = Game(With(StompSkill()));
        var thor = Knowing(game, Stomp);
        var runa = Player(game, "Runa", hitPoints);
        await game.Type(thor, "stomp runa");
        Assert.Equal(Position.Stunned, runa.Context.Player.Position);

        World.Population.Leave(thor.Context.Player);

        Assert.Null(runa.Context.Player.Fighting);
        Assert.Equal(after, runa.Context.Player.Position);
    }

    // ===== A hit starts the fight, and an effect on a victim who has gone isn't applied =====

    /// <summary>Without damage: the orc was idle, and still loses its pass and gets up by itself.</summary>
    [Fact]
    public async Task AHitWithoutDamage_StartsTheFight_AndTheOrcLosesItsPass()
    {
        var stomp = StompSkill();
        Write(stomp, "onHit", """[{"kind": "fall", "who": "victim", "to": "Sitting"}, {"kind": "wait", "rounds": 1}]""");
        var game = Game(With(stomp));
        var orc = Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = MobFlags.Memory });
        var thor = Knowing(game, Stomp);

        await game.Type(thor, "stomp orc");

        Assert.Equal(["You stomp on an orc!"], thor.Lines());
        Assert.Same(thor.Context.Player, orc.Fighting);
        Assert.Same(orc, thor.Context.Player.Fighting);
        Assert.Equal((1000, Position.Sitting, 1), (orc.HitPoints, orc.Position, orc.WaitState));
        Assert.Contains(thor.Context.Player.Id, orc.Memory);

        await Round(game);
        Assert.Contains("An orc scrambles to its feet!", thor.Lines());
        Assert.Equal((Position.Fighting, 1000), (orc.Position, thor.Context.Player.HitPoints));

        await Round(game);
        Assert.Equal(988, thor.Context.Player.HitPoints);
    }

    /// <summary>What listens to fights hears of one attack, whether it hits with damage, without, or misses.</summary>
    [Theory]
    [InlineData("""[{"kind": "damage", "amount": 7}]""", 1)]
    [InlineData("""[{"kind": "fall", "who": "victim", "to": "Sitting"}]""", 1)]
    [InlineData("""[{"kind": "damage", "amount": 7}]""", 101)]
    public async Task AUse_IsOneAttack(string onHit, int roll)
    {
        var stomp = StompSkill();
        Write(stomp, "onHit", onHit);
        using var content = new SkillContent();
        var attacks = new Attacks();
        using var game = new TestGame(
            World, Dice100, listener: attacks, content: content.Folder(With(stomp), zones: false));
        Orc(Bite);
        var thor = Knowing(game, Stomp);
        Dice100.Then(1, 101, roll);

        await game.Type(thor, "stomp orc");

        Assert.Equal(1, attacks.Count);
        Assert.Single(thor.Lines());
    }

    /// <summary>
    /// Hurt or missed below her wimpy level, she flees before the rest of the effects. Those on her aren't applied, and the
    /// one on Thor is. If she stays, all of them are.
    /// </summary>
    [Theory]
    [InlineData("onHit", true)]
    [InlineData("onHit", false)]
    [InlineData("onMiss", true)]
    [InlineData("onMiss", false)]
    public async Task EffectsOnAVictimWhoFled_ArentApplied_AndThoseOnTheAttackerAre(string outcome, bool flees)
    {
        const string After = """
            {"kind": "fall", "who": "victim", "to": "Resting"}, {"kind": "wait", "rounds": 5},
            {"kind": "fall", "who": "self", "to": "Sitting"}
            """;
        var stomp = StompSkill();
        Write(stomp, "onHit", outcome == "onHit" ? $$"""[{"kind": "damage", "amount": 7}, {{After}}]""" : null);
        if (outcome == "onMiss")
        {
            Write(stomp, "onHit", """[{"kind": "damage", "amount": 7}]""");
            Write(stomp, "onMiss", $"[{After}]");
        }

        var game = Game(With(stomp));
        var thor = Knowing(game, Stomp);
        var runa = Player(game, "Runa");
        var player = runa.Context.Player;
        player.WimpyLevel = (short)(flees ? 1000 : 0);
        Dice100.Then(1, 101, outcome == "onHit" ? 1 : 101);

        await game.Type(thor, "stomp runa");

        Assert.Equal(flees ? (Alley, Position.Standing) : (Yard, Position.Resting), (player.RoomId, player.Position));
        Assert.Equal(!flees, player.WaitState >= 5);
        Assert.Equal(Position.Sitting, thor.Context.Player.Position);
    }

    [Fact]
    public async Task WhoeverMissesABash_FallsAlsoWhenTheVictimFled()
    {
        var game = Game();
        var thor = Basher(game);
        var runa = Player(game, "Runa");
        runa.Context.Player.WimpyLevel = 1000;
        Dice100.Then(1, 101, 101);

        await game.Type(thor, "bash runa");

        Assert.Equal((Alley, Position.Standing), (runa.Context.Player.RoomId, runa.Context.Player.Position));
        Assert.Equal((Position.Sitting, 2), (thor.Context.Player.Position, thor.Context.Player.WaitState));
    }

    // ===== Checks, asked in order (docs/intents/65-backstab-from-a-file.md) =====

    /// <summary>
    /// A file alone gives stomp a second check. It has three effects on a hit, and when a check fails none of them is done.
    /// Armor isn't asked about after a roll that failed.
    /// </summary>
    [Theory]
    [InlineData(1, 20, true, 1)]
    [InlineData(1, 1, false, 1)]
    [InlineData(101, 20, false, 0)]
    public async Task ChecksAreAskedInOrder_AndAfterOneThatFails_NoEffectIsDone(
        int roll, int armorRoll, bool hits, int armorRolls)
    {
        var stomp = StompSkill();
        Write(stomp, "checks",
            """[{"kind": "skill_roll", "chance": "return random(1,101) <= skillPercent"}, {"kind": "armor_roll"}]""");
        Write(stomp, "onHit", """
            [
              {"kind": "damage", "amount": 7}, {"kind": "wait", "rounds": 1},
              {"kind": "fall", "who": "self", "to": "Sitting"}
            ]
            """);
        var game = Game(With(stomp));
        var orc = Orc(Bite);
        var thor = Knowing(game, Stomp);
        Dice100.Then(1, 101, roll).Then(1, 20, armorRoll);

        await game.Type(thor, "stomp orc");

        Assert.Equal([hits ? "You stomp on an orc! [7]" : "You stomp beside an orc."], thor.Lines());
        Assert.Equal(hits ? (993, 1) : (1000, 0), (orc.HitPoints, orc.WaitState));
        Assert.Equal(hits ? Position.Sitting : Position.Fighting, thor.Context.Player.Position);
        Assert.Equal(armorRolls, Dice100.Rolls(1, 20));
        Assert.Same(thor.Context.Player, orc.Fighting);
    }

    /// <summary>What it takes of the victim is asked before a trigger too, so the guard still gives its blow.</summary>
    [Fact]
    public async Task ATriggerThatTakesAVictimInNoFight_LeavesTheBlow()
    {
        var stomp = StompSkill();
        Write(stomp, "requires", """[{"victim": "notFighting", "message": "Too alert!"}]""");
        var game = Game(With(stomp));
        var runa = Runa(game, Guard(new Trigger(Stomp, 100)));

        await Round(game);

        Assert.Contains("bites you", Assert.Single(runa.Lines()));
        Assert.Equal(0, Dice100.Rolls(1, 100));
    }

    /// <summary>What a skill takes of the wielded weapon is asked of one for both hands too, and the texts name it.</summary>
    [Theory]
    [InlineData("stab", "You stomp on an orc with a thing! [7]", 993)]
    [InlineData("slash", "Not with that!", 1000)]
    public async Task AWeaponForBothHands_IsAWieldedWeapon(string damageType, string told, int hitPoints)
    {
        var stomp = StompSkill();
        Write(stomp, "requires", """[{"wielding": "stab", "message": "Not with that!"}]""");
        Write(stomp, "messages/0/hit/attacker", "\"You stomp on $N with $p!\"");
        var game = Game(With(stomp));
        var orc = Orc(Bite);
        var thor = Knowing(game, Stomp);
        thor.Context.Player.Equip(
            Item("Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 4, DamageType.Find(damageType)!, 0) }),
            EquipmentSlot.BothHands);

        await game.Type(thor, "stomp orc");

        Assert.Equal(told, thor.Lines()[0]);
        Assert.Equal(hitPoints, orc.HitPoints);
    }

    // ===== What the victim wields (docs/intents/69-disarm-from-a-file.md) =====

    /// <summary>
    /// Any skill can take a victim who wields something, name both weapons, and read the victim's level. A refusal names
    /// the victim, and costs nothing.
    /// </summary>
    [Fact]
    public async Task AnySkill_CanTakeAVictimWhoWields_AndNameBothWeapons()
    {
        var stomp = StompSkill();
        Write(stomp, "requires",
            """[{"wearing": "Wield", "message": "With what?"}, {"victim": "wielding", "message": "$N has $S hands free."}]""");
        Write(stomp, "messages/0/hit/attacker", "\"You parry $P with $p!\"");
        Write(stomp, "checks/0/chance", "\"return victimLevel == 10 and level == 10\"");
        var game = Game(With(stomp));
        var orc = Orc(Bite);
        var thor = Knowing(game, Stomp);
        thor.Context.Player.Equip(Item("Weapon"), EquipmentSlot.Wield);

        await game.Type(thor, "stomp orc");
        Assert.Equal(["An orc has its hands free."], thor.Lines());
        Assert.Equal((1000, null), (orc.HitPoints, orc.Fighting));

        var club = Item("Weapon").Definition with { ShortDescription = "a club" };
        orc.Equip(new ObjectInstance(2, club), EquipmentSlot.BothHands);
        await game.Type(thor, "stomp orc");
        Assert.Equal(["You parry a club with a thing! [7]"], thor.Lines());
    }

    /// <summary>The swing of a heavy dagger takes 10 movement, unless a formula fails: then the use costs nothing.</summary>
    [Theory]
    [InlineData("return 1", 90, 3)]
    [InlineData("if level > 5 then return 1/0 end return 1", 100, 0)]
    public async Task ABackstabWhoseFormulaFails_CostsNoMovementEither(string times, int movement, int wait)
    {
        var skills = SkillTree.Shipped();
        skills.Skill(315)["onHit"]![0]!["times"] = times;
        var game = Game(skills);
        var orc = Orc(Bite);
        var thor = Knowing(game, new SkillId(315));
        var player = thor.Context.Player;
        player.Movement = 100;
        var dagger = Item("Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 4, DamageType.Stab, 0) });
        player.Equip(new ObjectInstance(2, dagger.Definition with { Weight = 80 }), EquipmentSlot.Wield);

        await game.Type(thor, "backstab orc");

        Assert.Equal((movement, wait), (player.Movement, player.WaitState));
        Assert.Equal(wait == 0, orc.HitPoints == 1000);
        Assert.Equal(wait == 0, orc.Fighting is null);
    }

    // ===== A skill that uses another (docs/intents/68-circle-uses-backstab.md) =====

    /// <summary>Its own hit or miss is read first, and then the kick, with a roll of its own.</summary>
    [Theory]
    [InlineData("onHit", 1, "You stomp on an orc!")]
    [InlineData("onMiss", 101, "You stomp beside an orc.")]
    public async Task AnySkill_CanUseAnother(string outcome, int roll, string told)
    {
        var stomp = StompSkill();
        Write(stomp, outcome, """[{"kind": "use_skill", "skill": "kick"}]""");
        var game = Game(With(stomp));
        var orc = Orc(Bite);
        var thor = Knowing(game, Stomp);
        thor.Context.Player.SetSkill(Kick, 100);
        Dice100.Then(1, 101, roll, 1).Then(1, 2, 1);

        await game.Type(thor, "stomp orc");

        Assert.Equal([told, "Your boots need polishing again -- blood all over... [5]"], thor.Lines());
        Assert.Equal((995, 0), (orc.HitPoints, thor.Context.Player.WaitState)); // stomp's wait, which is none, not kick's
    }

    /// <summary>The effects of a miss are still done, though it starts no fight.</summary>
    [Fact]
    public async Task AMissThatStartsNoFight_IsOnlyTold_AndDoesWhatItsFileSays()
    {
        var stomp = StompSkill();
        Write(stomp, "missStartsFight", "false");
        Write(stomp, "onMiss", """[{"kind": "fall", "who": "self", "to": "Sitting"}]""");
        var game = Game(With(stomp));
        var orc = Orc(Bite);
        var thor = Knowing(game, Stomp);
        Dice100.Then(1, 101, 101);

        await game.Type(thor, "stomp orc");

        Assert.Equal(["You stomp beside an orc."], thor.Lines());
        Assert.Equal((null, null), (orc.Fighting, thor.Context.Player.Fighting));
        Assert.Equal(Position.Sitting, thor.Context.Player.Position);
    }

    [Fact]
    public void APreparedUse_IsAppliedOnce()
    {
        var applied = 0;
        var use = new PreparedUse(() =>
        {
            applied++;
            return [];
        });

        Assert.Equal(0, applied);
        use.Apply();
        Assert.Throws<InvalidOperationException>(() => use.Apply());
        Assert.Equal(1, applied);
    }

    // ===== 17. A formula that fails =====

    /// <summary>The wait's formula, which comes after the damage: that isn't done either.</summary>
    [Fact]
    public async Task AFormulaThatFails_ChangesNothing_AndIsLoggedWithTheSkillAndWhoUsedIt()
    {
        var stomp = StompSkill();
        Write(stomp, "onHit/1/rounds", "\"if level > 5 then return 1/0 end return 1\"");
        var game = Game(With(stomp));
        var orc = Orc(Bite);
        var thor = Knowing(game, Stomp);
        game.Log.Clear();

        await game.Type(thor, "stomp orc");

        Assert.Equal([InputPulse.BrokenFormula], thor.Lines());
        Assert.Equal((1000, Position.Standing, 0), (orc.HitPoints, orc.Position, orc.WaitState));
        Assert.Equal((null, 0), (thor.Context.Player.Fighting, thor.Context.Player.WaitState));
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.StartsWith("Thor used stomp (skill 990)", error.Message);
        Assert.Equal("stomp.onHit[1].rounds", Assert.IsType<FormulaEvaluationException>(error.Exception).FormulaName);
    }

    // ===== 18. Mistakes in a file =====

    /// <summary>Only that skill is left out, the server starts, and --validate tells the same.</summary>
    [Theory]
    [InlineData("onHit/0/kind", "\"sparkle\"", "onHit[0].kind", "unknown kind 'sparkle'")]
    [InlineData("onHit/0/amuont", "5", "onHit[0].amuont", "damage doesn't take")]
    [InlineData("onHit/0/fallsTo", "\"Floor\"", "onHit[0].fallsTo", "it takes one of: ")]
    [InlineData("onHit", """[{"kind": "heal", "amount": 5}]""", "onHit[0]", "effects are for an enemy")]
    [InlineData("onHit", "[]", "onHit", "is an empty list")]
    [InlineData("onMiss", """[{"kind": "fall", "who": "self", "to": "Standing"}]""", "onMiss[0].to", "it takes one of: ")]
    [InlineData("requires", """[{"wearing": "Elbow", "message": "No."}]""", "requires[0].wearing", "no place to wear something")]
    [InlineData("messages/0/hit/room", null, "messages[0].hit.room", "is missing")]
    [InlineData("messages/0/miss/victim", "\"\"", "messages[0].miss.victim", "is blank")]
    [InlineData("messages/0/kill/attacker", """["One.", " "]""", "messages[0].kill.attacker[1]", "is blank")]
    [InlineData("messages/0/hit", null, "messages[0].hit", "is missing")]
    [InlineData("messages/0/miss", null, "messages[0].miss", "is missing; a skill with checks can miss")]
    [InlineData("messages", "[]", "messages", "is an empty list")]
    [InlineData("messages", null, "messages", "needs messages")]
    [InlineData("checks", null, "checks", "a skill that can be typed needs a check whose kind is skill_roll")]
    [InlineData("checks", """[{"kind": "armor_roll"}]""", "checks",
        "a skill that can be typed needs a check whose kind is skill_roll")]
    [InlineData("checks", "\"skill_roll\"", "checks", "a list of checks")]
    [InlineData("checks", """[{"kind": "luck"}]""", "checks[0].kind", "is 'luck'; it takes skill_roll or armor_roll")]
    [InlineData("checks", """[{"kind": "roll", "chance": "return true"}]""", "checks[0].kind",
        "is 'roll'; it takes skill_roll or armor_roll")]
    [InlineData("checks", """[{"kind": "armor"}]""", "checks[0].kind", "is 'armor'; it takes skill_roll or armor_roll")]
    [InlineData("checks", """[{"chance": "return true"}]""", "checks[0].kind", "a check needs a kind")]
    [InlineData("checks", """[{"kind": "skill_roll"}]""", "checks[0].chance", "a skill_roll needs a chance")]
    [InlineData("checks/0/chance", "\" \"", "checks[0].chance", "a skill_roll needs a chance")]
    [InlineData("checks",
        """[{"kind": "skill_roll", "chance": "return true"}, {"kind": "armor_roll", "chance": "return true"}]""",
        "checks[1].chance", "isn't a field")]
    [InlineData("chance", "\"return true\"", "chance", "belongs in checks")]
    [InlineData("requires", """[{"wielding": "stba", "message": "No."}]""", "requires[0].wielding", "did you mean 'stab'?")]
    [InlineData("requires", """[{"victim": "asleep", "message": "No."}]""", "requires[0].victim",
        "is 'asleep'; it takes notFighting or wielding")]
    [InlineData("targetType", "\"Everyone\"", "targetType", "is 'Everyone'; a skill with onHit takes SingleEnemy or Opponent")]
    [InlineData("targetType", null, "targetType", "needs a targetType, SingleEnemy or Opponent")]
    [InlineData("messages/0/hit/room", "\"$P flies!\"", "messages[0].hit.room", "names what the victim wields, $P")]
    [InlineData("messages/0/miss/attacker", "[\"One.\", \"Not $P!\"]", "messages[0].miss.attacker[1]",
        "names what the victim wields, $P")]
    [InlineData("onNobody", "\"Nobody is wielding $P.\"", "onNobody", "names a weapon, $P, which only the texts in messages can")]
    [InlineData("onYourself", "\"Not with your $p!\"", "onYourself", "names a weapon, $p, which only the texts in messages can")]
    [InlineData("requires", """[{"victim": "wielding", "message": "$N isn't wielding $P."}]""", "requires[0].message",
        "names a weapon, $P, which only the texts in messages can")]
    [InlineData("requires", """[{"message": "No."}]""", "requires[0]", "requires nothing")]
    [InlineData("requires", """[{"wearing": "Shield", "victim": "notFighting", "message": "No."}]""",
        "requires[0]", "each has an entry of its own")]
    [InlineData("messages/0/hit/attacker", "\"You hit $N with $p!\"", "messages[0].hit.attacker", "names the wielded weapon, $p")]
    [InlineData("onYourself", "\" \"", "onYourself", "is blank")]
    [InlineData("onNobody", "\" \"", "onNobody", "is blank")]
    [InlineData("onNobody", "5", "onNobody", "it takes text")]
    [InlineData("missStartsFight", "\"no\"", "missStartsFight", "it takes true or false")]
    [InlineData("messages/0/hit/victim", "\"\"", "messages[0].hit.victim", "is blank")]
    [InlineData("messages/0/hit/attacker", null, "messages[0].hit.attacker", "is missing")]
    [InlineData("messages/0/miss/attacker", null, "messages[0].miss.attacker", "is missing")]
    [InlineData("messages/0/kill/victim", null, "messages[0].kill.victim", "is missing")]
    [InlineData("onHit", """[{"kind": "use_skill"}]""", "onHit[0]", "has no skill")]
    [InlineData("onHit", """[{"kind": "use_skill", "skill": 323}]""", "onHit[0].skill", "it takes text")]
    [InlineData("onHit", """[{"kind": "use_skill", "skill": "sparkle"}]""", "onHit[0].skill", "is 'sparkle', which is no skill")]
    [InlineData("onHit", """[{"kind": "use_skill", "skill": "tumble"}]""", "onHit[0].skill",
        "is 'tumble', which is planned; it takes an active skill")]
    [InlineData("onHit", """[{"kind": "use_skill", "skill": "rescue"}]""", "onHit[0].skill", "is 'rescue', which has no onHit")]
    [InlineData("onHit", """[{"kind": "use_skill", "skill": "circle-around"}]""", "onHit[0].skill",
        "is 'circle-around', which uses a skill itself")]
    [InlineData("onHit", """[{"kind": "use_skill", "skill": "stomp"}]""", "onHit[0].skill", "is 'stomp', the skill itself")]
    [InlineData("onMiss", """[{"kind": "use_skill", "skill": "sparkle"}]""", "onMiss[0].skill", "which is no skill")]
    [InlineData("command", """["stomp", "st"]""", "command", "it takes text")]
    [InlineData("trigger", """{"when": "death", "chance": "return true"}""", "trigger.when", "is 'death'; it takes attack")]
    [InlineData("trigger", """{"chance": "return true"}""", "trigger.when", "needs when")]
    [InlineData("trigger", """{"when": "attack"}""", "trigger.chance", "a trigger needs a chance")]
    [InlineData("trigger", """{"when": "attack", "chance": 30}""", "trigger.chance", "it takes text")]
    [InlineData("trigger", """{"when": "attack", "chance": "return true", "who": "elf"}""", "trigger.who", "isn't a field")]
    [InlineData("trigger", "\"attack\"", "trigger", "it takes an object with when and chance")]
    [InlineData("command", "\"bash\"", "command", "is a command already")]
    [InlineData("command", "\"north\"", "command", "is a command already")]
    [InlineData("command", "\"two words\"", "command", "it takes one word")]
    [InlineData("mechanics", "{}", "mechanics", "keep one")]
    [InlineData("chnce", "\"return true\"", "chnce", "isn't a field")]
    [InlineData("aliases", """["st"]""", "aliases", "isn't a field")]
    public void AMistake_IsAnErrorAtItsPlace(string field, string? written, string path, string why)
    {
        var stomp = StompSkill();
        Write(stomp, field, written);
        using var content = new SkillContent();
        var root = content.Folder(With(stomp), zones: false);

        var rules = ServerBootstrap.BuildRules(root);
        ServerBootstrap.StopOnBrokenRules(rules);
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(root, output);

        var finding = Assert.Single(rules.SkillFindings);
        Assert.Equal((StompFile, path), (finding.File, finding.Path));
        Assert.Contains(why, finding.Message);
        Assert.Contains($"{StompFile}, {path} (", output.ToString());
        Assert.False(rules.SkillRegistry.IsAvailable(Stomp));
        Assert.True(rules.SkillRegistry.IsAvailable(Kick));
    }

    /// <summary>A line that can't be read doesn't move the places of those after it.</summary>
    [Fact]
    public void MistakesInOneList_AreEachToldAtTheirLine()
    {
        var stomp = StompSkill();
        Write(stomp, "messages/0/hit/attacker", """[null, "$P flies!", " "]""");
        using var content = new SkillContent();

        var rules = ServerBootstrap.BuildRules(content.Folder(With(stomp), zones: false));

        Assert.Equal(
            [
                ("messages[0].hit.attacker[0]", "is null; it takes text"),
                ("messages[0].hit.attacker[1]",
                    "names what the victim wields, $P, which this skill doesn't require (requires, victim wielding)"),
                ("messages[0].hit.attacker[2]", "is blank; it takes a line of text")
            ],
            rules.SkillFindings.Select(finding => (finding.Path, finding.Message)));
    }

    [Fact]
    public void TwoSkillsWithOneWord_AreBothLeftOut()
    {
        var stomp = StompSkill();
        stomp["command"] = "KICK";
        using var content = new SkillContent();

        var root = content.Folder(With(stomp), zones: false);

        var rules = ServerBootstrap.BuildRules(root);
        ServerBootstrap.StopOnBrokenRules(rules);
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(root, output);

        Assert.Contains($"{StompFile}, command (", output.ToString());
        Assert.Contains("rules/skills/kick.json, command (", output.ToString());
        Assert.Equal(["backstab", "circle around", "disarm foe"], rules.SkillRegistry.Commands.Select(skill => skill.Name).Order());
        Assert.Equal(
            [
                ("rules/skills/kick.json", "command", $"is 'kick', which {StompFile} has too"),
                (StompFile, "command", "is 'kick', which rules/skills/kick.json has too")
            ],
            rules.SkillFindings.Select(finding => (finding.File, finding.Path, finding.Message)).Order());
        Assert.False(rules.SkillRegistry.IsAvailable(Kick));
        Assert.False(rules.SkillRegistry.IsAvailable(Stomp));
    }

    /// <summary>
    /// Circle can't do without backstab, whatever is wrong with it: a field that can't be read, an effect that can't be
    /// bound, a word another skill has too, or that it is turned off. The server and --validate say why.
    /// </summary>
    [Theory]
    [InlineData("field", "which is left out for a mistake in its own file")]
    [InlineData("effect", "which is left out for a mistake in its own file")]
    [InlineData("word", "which is left out for a mistake in its own file")]
    [InlineData("disabled", "which is disabled; it takes an active skill")]
    public void WithoutBackstab_CircleIsLeftOutToo(string mistake, string why)
    {
        var stomp = StompSkill();
        var skills = With(stomp);
        var backstab = skills.Skill(315);
        switch (mistake)
        {
            case "field":
                backstab["requires"]![0] = null;
                break;
            case "effect":
                backstab["onHit"]![0]!["kind"] = "sparkle";
                break;
            case "word":
                stomp["command"] = "backstab";
                break;
            case "disabled":
                backstab["status"] = "disabled";
                break;
        }

        using var content = new SkillContent();
        var root = content.Folder(skills, zones: false);

        var rules = ServerBootstrap.BuildRules(root);
        ServerBootstrap.StopOnBrokenRules(rules);
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(root, output);

        var finding = Assert.Single(rules.SkillFindings, finding => finding.Id == 372);
        Assert.Equal(
            ("rules/skills/circle-around.json", "onHit[0].skill", $"is 'backstab', {why}"),
            (finding.File, finding.Path, finding.Message));
        Assert.Contains("rules/skills/circle-around.json, onHit[0].skill (", output.ToString());
        Assert.False(rules.SkillRegistry.IsAvailable(new SkillId(372)));
        Assert.False(rules.SkillRegistry.IsAvailable(new SkillId(315)));
        Assert.DoesNotContain(rules.SkillRegistry.Commands, skill => skill.Name == "circle around");
        Assert.True(rules.SkillRegistry.IsAvailable(Kick));
    }

    /// <summary>
    /// Stomp and backstab ask for one word, and circle for kick's. Circle can't do without backstab, so it asks for
    /// nothing, and kick works.
    /// </summary>
    [Fact]
    public void ASkillLeftOutByAnother_TakesNoWordFromOneThatWorks()
    {
        var stomp = StompSkill();
        stomp["command"] = "backstab";
        var skills = With(stomp);
        skills.Skill(372)["command"] = "kick";
        using var content = new SkillContent();
        var root = content.Folder(skills, zones: false);

        var rules = ServerBootstrap.BuildRules(root);

        Assert.Equal(
            [
                ("rules/skills/backstab.json", "command", $"is 'backstab', which {StompFile} has too"),
                ("rules/skills/circle-around.json", "onHit[0].skill",
                    "is 'backstab', which is left out for a mistake in its own file"),
                (StompFile, "command", "is 'backstab', which rules/skills/backstab.json has too")
            ],
            rules.SkillFindings.Select(finding => (finding.File, finding.Path, finding.Message)).Order());
        Assert.True(rules.SkillRegistry.IsAvailable(Kick));
        Assert.Contains(rules.SkillRegistry.Commands, skill => skill.Id == Kick);
    }

    /// <summary>Circle asking for backstab's own word is a clash as any other: both are told, and left out.</summary>
    [Fact]
    public void ASkillThatTakesTheWordOfTheOneItUses_LeavesBothOut()
    {
        var skills = SkillTree.Shipped();
        skills.Skill(372)["command"] = "backstab";
        using var content = new SkillContent();
        var root = content.Folder(skills, zones: false);

        var rules = ServerBootstrap.BuildRules(root);

        Assert.Equal(
            [
                ("rules/skills/backstab.json", "command", "is 'backstab', which rules/skills/circle-around.json has too"),
                ("rules/skills/circle-around.json", "command", "is 'backstab', which rules/skills/backstab.json has too")
            ],
            rules.SkillFindings.Select(finding => (finding.File, finding.Path, finding.Message)).Order());
    }

    /// <summary>A file that is left out for a mistake has no claim to the word: the shipped kick keeps it, and works.</summary>
    [Fact]
    public async Task ABrokenFileThatAsksForAWord_LeavesItToTheSkillThatWorks()
    {
        var stomp = StompSkill();
        stomp["command"] = "kick";
        Write(stomp, "onHit/0/kind", "\"sparkle\"");
        using var content = new SkillContent();
        var root = content.Folder(With(stomp), zones: false);

        var rules = ServerBootstrap.BuildRules(root);
        ServerBootstrap.StopOnBrokenRules(rules);
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(root, output);

        var finding = Assert.Single(rules.SkillFindings);
        Assert.Equal((StompFile, "onHit[0].kind"), (finding.File, finding.Path));
        Assert.Contains($"{StompFile}, onHit[0].kind (", output.ToString());
        Assert.DoesNotContain("rules/skills/kick.json", output.ToString());
        Assert.False(rules.SkillRegistry.IsAvailable(Stomp));
        Assert.True(rules.SkillRegistry.IsAvailable(Kick));

        var game = Game(With(stomp));
        var orc = Orc(Bite);
        var thor = Knowing(game, Kick);
        await game.Type(thor, "kick orc");
        Assert.Equal((995, 3), (orc.HitPoints, thor.Context.Player.WaitState));
    }

    /// <summary>A formula that can't be worked out stops the server, as any does.</summary>
    [Fact]
    public void AChanceThatReadsWhatIsntThere_StopsTheServer()
    {
        var stomp = StompSkill();
        Write(stomp, "checks/0/chance", "\"return skillPrecent > 5\"");
        using var content = new SkillContent();
        var root = content.Folder(With(stomp), zones: false);

        var stopped = Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(root)));
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(root, output);

        foreach (var told in new[] { stopped.Message, output.ToString() })
        {
            Assert.Contains($"{StompFile}, checks[0].chance (skill 990 'stomp')", told);
            Assert.Contains("skillPrecent", told);
        }
    }

    // ===== 19. Turned off =====

    [Theory]
    [InlineData("disabled")]
    [InlineData("planned")]
    public async Task ASkillThatIsTurnedOff_IsntTypedOrTriggered(string status)
    {
        var stomp = StompSkill();
        stomp["status"] = status;
        if (status == "planned")
        {
            foreach (var field in new[] { "targetType", "minimumPosition", "checks", "onHit", "messages" })
            {
                stomp.Remove(field);
            }
        }

        var game = Game(With(stomp));
        var runa = Runa(game, Guard(new Trigger(Stomp, 100)));
        var thor = Knowing(game, Stomp);

        await game.Type(thor, "stomp guard");
        Assert.Equal(["The stomp skill isn't available right now."], thor.Lines());
        Assert.Null(thor.Context.Player.Fighting);

        await Round(game);
        Assert.Contains("bites you", Assert.Single(runa.Lines()));
        Assert.Equal(0, Dice100.Rolls(1, 100));
    }

    // ===== Helpers =====

    /// <summary>Counts every attack, misses included.</summary>
    private sealed class Attacks : ICombatListener
    {
        public int Count { get; private set; }

        public void Hurt(ICombatant attacker, ICombatant victim) => Count++;
    }

    private TestConnection Knowing(TestGame game, SkillId skill)
    {
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.SetSkill(skill, 100);
        return thor;
    }

    private static SkillTree With(JsonObject stomp)
    {
        var skills = SkillTree.Shipped();
        skills.Add("stomp.json", stomp);
        return skills;
    }

    /// <summary>It hits for 7, stuns, and makes the victim wait a round. Whoever uses it doesn't wait.</summary>
    private static JsonObject StompSkill() => JsonNode.Parse("""
        {
          "version": 1, "id": 990, "slug": "stomp", "name": "stomp", "status": "active", "command": "stomp",
          "targetType": "SingleEnemy",
          "minimumPosition": "Fighting",
          "checks": [ { "kind": "skill_roll", "chance": "return random(1,101) <= skillPercent" } ],
          "onHit": [
            { "kind": "damage", "amount": 7, "fallsTo": "Stunned" },
            { "kind": "wait", "rounds": 1 }
          ],
          "messages": [
            {
              "hit": { "attacker": "You stomp on $N!", "victim": "$n stomps on you!", "room": "$n stomps on $N!" },
              "miss": { "attacker": "You stomp beside $N.", "victim": "$n stomps beside you.", "room": "$n stomps beside $N." },
              "kill": { "attacker": "You stomp $N flat!", "victim": "$n stomps you flat!", "room": "$n stomps $N flat!" }
            }
          ]
        }
        """)!.AsObject();

    /// <summary>Writes a field, by its path with slashes, or takes it away.</summary>
    private static void Write(JsonObject skill, string at, string? json)
    {
        var steps = at.Split('/');
        JsonNode owner = skill;
        foreach (var step in steps[..^1])
        {
            owner = int.TryParse(step, out var index) ? owner[index]! : owner[step]!;
        }

        if (json is null)
        {
            owner.AsObject().Remove(steps[^1]);
        }
        else
        {
            owner[steps[^1]] = JsonNode.Parse(json);
        }
    }
}
