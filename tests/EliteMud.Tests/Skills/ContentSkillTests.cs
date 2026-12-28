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
    [InlineData("messages/0/miss", null, "messages[0].miss", "is missing; a skill with a chance can miss")]
    [InlineData("messages", "[]", "messages", "is an empty list")]
    [InlineData("messages", null, "messages", "needs messages")]
    [InlineData("chance", null, "chance", "a skill that can be typed needs a chance")]
    [InlineData("chance", "\" \"", "chance", "is blank")]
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
        Assert.Empty(rules.SkillRegistry.Commands);
        Assert.Equal(
            [
                ("rules/skills/kick.json", "command", $"is 'kick', which {StompFile} has too"),
                (StompFile, "command", "is 'kick', which rules/skills/kick.json has too")
            ],
            rules.SkillFindings.Select(finding => (finding.File, finding.Path, finding.Message)).Order());
        Assert.False(rules.SkillRegistry.IsAvailable(Kick));
        Assert.False(rules.SkillRegistry.IsAvailable(Stomp));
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
        stomp["chance"] = "return skillPrecent > 5";
        using var content = new SkillContent();
        var root = content.Folder(With(stomp), zones: false);

        var stopped = Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(root)));
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(root, output);

        foreach (var told in new[] { stopped.Message, output.ToString() })
        {
            Assert.Contains($"{StompFile}, chance (skill 990 'stomp')", told);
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
            foreach (var field in new[] { "targetType", "minimumPosition", "chance", "onHit", "messages" })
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
          "chance": "return random(1,101) <= skillPercent",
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
