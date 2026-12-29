using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Application.Commands.Look;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Skills;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Combat;

/// <summary>
/// Claw, and the blindness it leaves (docs/intents/70-claw-blinds.md), as those in the room read them. The dice show their
/// most unless a test says otherwise, so claw's own chance fails by itself, and nobody makes a save.
/// </summary>
public sealed class ClawTests() : MobFight(RoomFlags.PkOk, waysOut: true)
{
    private const int Hex = 992;
    private const string BlindnessFile = "rules/affects/blindness.json";
    private const string ClawFile = "rules/skills/claw.json";
    private const string CantSee = "You can't see!!!.";
    private const string WearsOff = "You feel a cloak of blindness disolve.";

    private static readonly SkillId ClawSkill = new(384);

    // ===== 1 to 4. Claw =====

    [Fact]
    public async Task ItHurtsAsMuchAsTheLevel_BlindsTheVictim_AndTakesThePlaceOfTheBlow()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Thor(game);
        var runa = Player(game, "Runa");
        Fight(thor.Context.Player, orc);
        Dice100.Then(1, 1000, 99);

        await Round(game);

        var read = thor.Lines();
        Assert.Equal("You claw an orc's eyes. [20]", read[0]);
        Assert.DoesNotContain(read, line => line.Contains("blind"));
        Assert.Equal(["Thor claws an orc's eyes out.", "An orc flails around blindly!"], runa.Lines().Take(2));
        Assert.Equal((980, true), (orc.HitPoints, Blindness.Is(orc)));
        Assert.Equal(0, thor.Context.Player.WaitState);
    }

    [Theory]
    [InlineData(95, 94, true)]
    [InlineData(95, 95, false)]
    public async Task ItHappens_WhenTheRollIsBelowThePercent(int percent, int roll, bool happens)
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Thor(game);
        thor.Context.Player.SetSkill(ClawSkill, (byte)percent);
        Fight(thor.Context.Player, orc);
        Dice100.Then(1, 1000, roll);

        await Round(game);

        Assert.Equal(happens, thor.Lines().Contains("You claw an orc's eyes. [20]"));
        Assert.Equal(happens, Blindness.Is(orc));
    }

    [Fact]
    public async Task AVictimWhoResists_IsHurt_AndNotBlinded()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Thor(game);
        var runa = Player(game, "Runa");
        Fight(thor.Context.Player, orc);
        Dice100.Then(1, 1000, 99).Then(1, 100, 1);

        await Round(game);

        Assert.Equal((980, false), (orc.HitPoints, Blindness.Is(orc)));
        Assert.DoesNotContain(runa.Lines(), line => line.Contains("blindly"));
    }

    /// <summary>Also scenario 11: it is a mob that claws her.</summary>
    [Fact]
    public async Task ClawedByAMob_SheReadsTheClaw_AndThenThatShesBlind()
    {
        var game = Game();
        var runa = Runa(game, GuardKnowing(ClawSkill));
        Dice100.Then(1, 1000, 99);

        await Round(game);

        Assert.Equal(["An elite guard claws your eyes out. [10]", CantSee], runa.Lines());
        Assert.Equal((90, true), (runa.Context.Player.HitPoints, Blindness.Is(runa.Context.Player)));
    }

    // ===== 5 to 7. Blind =====

    [Fact]
    public async Task Blind_SheHasLessHitrollAndMoreArmorClass_UntilItEnds()
    {
        var game = Game();
        var runa = await Blinded(game);
        var player = runa.Context.Player;
        Assert.Equal((-4, 40), Numbers(game, player));

        game.Regenerate();
        Assert.Empty(runa.Lines());
        Assert.True(Blindness.Is(player));

        game.Regenerate();
        Assert.Equal([WearsOff], runa.Lines());
        Assert.False(Blindness.Is(player));
        Assert.Equal((0, 0), Numbers(game, player));
        await game.Type(runa, "look");
        Assert.Contains("Yard", runa.Lines());
    }

    [Theory]
    [InlineData("look")]
    [InlineData("look guard")]
    [InlineData("look in bag")]
    [InlineData("examine guard")]
    public async Task Blind_WhateverSheLooksAt_SheSeesNothing(string line)
    {
        var game = Game();
        var runa = await Blinded(game);

        await game.Type(runa, line);

        Assert.Equal([LookHandler.Blinded], runa.Lines());
    }

    [Fact]
    public async Task Blind_SheSeesNothingOfTheRoomSheWalksInto()
    {
        var game = Game();
        var runa = await Blinded(game);
        runa.Context.Player.Movement = 100;

        await game.Type(runa, "north");

        Assert.Equal(Alley, runa.Context.Player.RoomId);
        var read = runa.Lines();
        Assert.Contains("You can see - nothing, you're blinded!", read);
        Assert.DoesNotContain("Alley", read);
    }

    [Theory]
    [InlineData(Position.Sleeping, "You can't see anything, you're sleeping!")]
    [InlineData(Position.Stunned, "You can't see anything but stars!")]
    public async Task BlindAndSenseless_SheReadsWhatSheReadsToday(Position position, string read)
    {
        var game = Game();
        var runa = await Blinded(game);
        runa.Context.Player.Position = position;

        await game.Type(runa, "look");
        Assert.Equal([read], runa.Lines());

        await game.Type(runa, "examine guard");
        Assert.DoesNotContain(LookHandler.Blinded, runa.Lines());
    }

    [Fact]
    public async Task ScoreAndAffects_ShowIt()
    {
        var game = Game();
        var runa = await Blinded(game);

        await game.Type(runa, "score");
        Assert.Single(runa.Lines(), line => line == "You have been blinded!");
        await game.Type(runa, "affects");
        Assert.Contains(runa.Lines(), line => line.Contains("Blindness"));

        game.Regenerate();
        game.Regenerate();
        runa.Lines();
        await game.Type(runa, "score");
        Assert.DoesNotContain("You have been blinded!", runa.Lines());
    }

    // ===== 8. Twice =====

    [Fact]
    public async Task BlindedAgain_SheIsBlindOnce_ForTheAverageOfTheHours()
    {
        var game = Game();
        var runa = Runa(game, GuardKnowing(ClawSkill));
        var player = runa.Context.Player;
        Dice100.Then(1, 1000, 99, 99);
        await Round(game);
        Assert.Single(player.Affects).DurationHours = 5;

        await Round(game);

        Assert.Equal(3, Assert.Single(player.Affects).DurationHours);
        Assert.Equal((-4, 40), Numbers(game, player));
    }

    // ===== 9. It kills =====

    [Fact]
    public async Task OneThatKills_IsToldByItsKill_AndBlindsNobody()
    {
        var game = Game();
        var orc = Orc(Bite);
        orc.HitPoints = 1;
        var thor = Thor(game);
        var runa = Player(game, "Runa");
        Fight(thor.Context.Player, orc);
        Dice100.Then(1, 1000, 99);

        await Round(game);

        Assert.Equal("You rip an orc's head off. [20]", thor.Lines()[0]);
        var read = runa.Lines();
        Assert.Equal("Thor rips an orc's head off.", read[0]);
        Assert.DoesNotContain(read, line => line.Contains("blindly"));
        Assert.Empty(orc.Affects);
    }

    // ===== 10. Saved =====

    [Fact]
    public async Task SheIsStillBlindWhenSheComesBack_UnlessTheFileIsGone()
    {
        var game = Game();
        var runa = await Blinded(game);
        var character = new Character
        {
            CharacterId = 7, AccountId = 1, Name = "Runa", Race = "human", CharacterClass = "warrior", Sex = "Male",
            Level = 10, RoomId = Yard, CreatedAt = DateTime.UtcNow
        };
        CharacterMapper.UpdateCharacterFromPlayerState(character, runa.Context.Player);
        Assert.Equal(
            """{"Version":2,"Affects":[{"Source":{"Kind":"affect","Id":1},"Hours":1,"Level":10,"Origin":{"Kind":"skill","Id":384}}]}""",
            character.Affects);

        var log = new FakeLogger();
        var back = CharacterMapper.ToPlayerState(character, World, game.Service<AffectDefinitions>(), log);
        Assert.Equal((true, 1), (Blindness.Is(back), Assert.Single(back.Affects).DurationHours));
        Assert.Equal((-4, 40), Numbers(game, back));
        Assert.Equal(WearsOff, back.Affects[0].WearOffMessage);
        Assert.Empty(log.Collector.GetSnapshot());

        var without = CharacterMapper.ToPlayerState(
            character, World, AffectDefinitions.Of(game.Service<SpellRegistry>()), log);
        Assert.Empty(without.Affects);
        Assert.Contains("(affect 1) is an affect the game can't use now", Assert.Single(log.Collector.GetSnapshot()).Message);
    }

    // ===== 12. Another affect =====

    /// <summary>A skill with nothing but the affect still tells its hit, before the affect's own lines.</summary>
    [Fact]
    public async Task AnotherAffectInAFile_IsGivenByAnotherSkill_WithoutBlinding_AndBesideBlindness()
    {
        using var content = new SkillContent();
        var root = content.Folder(With(HexSkill()), zones: false);
        Write(root, "rules/affects/curses/dazed.json", """
            { "version": 1, "id": 2, "slug": "dazed", "name": "dazed",
              "modifiers": [ { "stat": "damroll", "modifier": "return -level" } ] }
            """);
        using var game = new TestGame(World, Dice100, content: root);
        var runa = Runa(game, GuardKnowing(ClawSkill, new SkillId(Hex)));
        var onlooker = Player(game, "Onlooker");
        var player = runa.Context.Player;

        await Round(game);

        Assert.Equal(["An elite guard hexes you.", "You feel dazed."], runa.Lines());
        Assert.Equal(["An elite guard hexes Runa.", "Runa staggers."], onlooker.Lines());
        var dazed = Assert.Single(player.Affects);
        Assert.Equal((AffectSource.File(2), "Dazed", 3), (dazed.Source, dazed.Name, dazed.DurationHours));
        Assert.Equal(-10, game.Service<EffectiveStats>().Breakdown<Damroll>(player).Affects);
        Assert.False(Blindness.Is(player));

        Dice100.Then(1, 1000, 99);
        await Round(game);

        Assert.Equal(2, player.Affects.Count);
        Assert.True(Blindness.Is(player));
        Assert.Equal(-10, game.Service<EffectiveStats>().Breakdown<Damroll>(player).Affects);
    }

    // ===== 13. Mistakes =====

    [Theory]
    [InlineData("hue", "1", "hue", "isn't a field of an affect")]
    [InlineData("version", "2", "version", "an affect file is version 1")]
    [InlineData("id", "0", "id", "numbered from 1")]
    [InlineData("slug", "\" \"", "slug", "needs a nonblank slug")]
    [InlineData("name", null, "name", "needs a nonblank name")]
    [InlineData("blinds", "\"yes\"", "blinds", "it takes true or false")]
    [InlineData("blinds", "false", null, null)]
    [InlineData("wearOff", "5", "wearOff", "it takes text")]
    [InlineData("modifiers", "[]", "modifiers", "is an empty list")]
    [InlineData("modifiers", """[{"stat": "luck", "modifier": 1}]""", "modifiers[0].stat", "is 'luck', which is no stat")]
    [InlineData("modifiers", """[{"stat": "hitroll"}]""", "modifiers[0]", "has no modifier")]
    public void AMistakeInAnAffect_IsToldAtItsPlace_AndLeavesOutWhatGivesIt(
        string field, string? written, string? path, string? why)
    {
        using var content = new SkillContent();
        var root = content.Folder(SkillTree.Shipped(), zones: false);
        var affect = JsonNode.Parse(File.ReadAllText(Path.Combine(root, BlindnessFile)))!.AsObject();
        affect.Remove(field);
        if (written is not null)
        {
            affect[field] = JsonNode.Parse(written);
        }

        Write(root, BlindnessFile, affect.ToJsonString());

        var (rules, output) = Check(root);

        if (path is null)
        {
            Assert.Empty(rules.AffectFindings);
            Assert.Empty(rules.SkillFindings);
            return;
        }

        var finding = Assert.Single(rules.AffectFindings);
        Assert.StartsWith($"{BlindnessFile}, {path}", finding.Location);
        Assert.Contains(why!, finding.Message);
        Assert.Contains($"{finding.Location}\t{finding.Message}", output);
        AssertClawIsLeftOut(rules, "onHit[1].affect", field == "slug"
            ? "no affect has that slug"
            : "is 'blindness', which is left out for a mistake in its own file");
    }

    [Fact]
    public void AnAffectThatDoesNothing_IsAMistake()
    {
        using var content = new SkillContent();
        var root = content.Folder(SkillTree.Shipped(), zones: false);
        Write(root, "rules/affects/nothing.json", """{ "version": 1, "id": 2, "slug": "nothing", "name": "nothing" }""");

        var (rules, _) = Check(root);

        var finding = Assert.Single(rules.AffectFindings);
        Assert.Equal("rules/affects/nothing.json, modifiers (affect 2 'nothing')", finding.Location);
        Assert.Empty(rules.SkillFindings);
    }

    [Theory]
    [InlineData(1, "other", "id")]
    [InlineData(2, "blindness", "slug")]
    public void TwoAffectsWithOneIdOrSlug_AreBothLeftOut(int id, string slug, string path)
    {
        using var content = new SkillContent();
        var root = content.Folder(SkillTree.Shipped(), zones: false);
        Write(root, "rules/affects/other.json",
            $$"""{ "version": 1, "id": {{id}}, "slug": "{{slug}}", "name": "other", "blinds": true }""");

        var (rules, _) = Check(root);

        Assert.Equal(
            [
                $"{BlindnessFile}, {path} (affect 1 'blindness')",
                $"rules/affects/other.json, {path} (affect {id} 'other')"
            ],
            rules.AffectFindings.Select(finding => finding.Location).Order());
        Assert.Empty(rules.Affects.Definitions);
        AssertClawIsLeftOut(rules, "onHit[1].affect", "which is left out for a mistake in its own file");
    }

    [Theory]
    [InlineData("affect", null, "onHit[1]", "has no affect")]
    [InlineData("affect", "\"deafness\"", "onHit[1].affect", "is 'deafness', but no affect has that slug")]
    [InlineData("affect", "1", "onHit[1].affect", "it takes the slug of an affect")]
    [InlineData("save", "\"luck\"", "onHit[1].save", "is 'luck', which is no stat")]
    [InlineData("duration", "-1", "onHit[1].duration", "at least 0")]
    [InlineData("duration", null, "onHit[1]", "has no duration")]
    public void AMistakeInAfflict_IsToldAtItsPlace(string field, string? written, string path, string why)
    {
        var skills = SkillTree.Shipped();
        var afflict = skills.Skill(ClawSkill.Value)["onHit"]![1]!.AsObject();
        afflict.Remove(field);
        if (written is not null)
        {
            afflict[field] = JsonNode.Parse(written);
        }

        using var content = new SkillContent();
        var (rules, _) = Check(content.Folder(skills, zones: false));

        Assert.Empty(rules.AffectFindings);
        AssertClawIsLeftOut(rules, path, why);
    }

    /// <summary>As any formula that can't be worked out.</summary>
    [Fact]
    public void AnAffectsFormulaThatReadsWhatIsntThere_StopsTheServer()
    {
        using var content = new SkillContent();
        var root = content.Folder(SkillTree.Shipped(), zones: false);
        Write(root, BlindnessFile, File.ReadAllText(Path.Combine(root, BlindnessFile)).Replace("-4", "\"return levle\""));

        var stopped = Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(root)));

        Assert.Contains($"{BlindnessFile}, modifiers[0].modifier (affect 1 'blindness')", stopped.Message);
    }

    // ===== 14. No folder =====

    [Fact]
    public void WithoutTheFolder_ThereAreNoAffects_AndNoMistake()
    {
        var skills = SkillTree.Shipped();
        skills.Remove(ClawSkill.Value);
        using var content = new SkillContent();
        var root = content.Folder(skills, zones: false);
        Directory.Delete(Path.Combine(root, "rules", "affects"), recursive: true);

        var (rules, _) = Check(root);

        Assert.Empty(rules.Affects.Definitions);
        Assert.Empty(rules.AffectFindings);
        Assert.Empty(rules.SkillFindings);
    }

    // ===== Helpers =====

    /// <summary>Level 20, and as good at it as one gets.</summary>
    private TestConnection Thor(TestGame game)
    {
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.Level = 20;
        thor.Context.Player.SetSkill(ClawSkill, 100);
        return thor;
    }

    private MobInstance GuardKnowing(params SkillId[] skills)
    {
        var guard = Guard();
        foreach (var skill in skills)
        {
            guard.SetProficiency(skill, 100);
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

    /// <summary>Runa, blinded by a guard's claw, after the fight.</summary>
    private async Task<TestConnection> Blinded(TestGame game)
    {
        var guard = GuardKnowing(ClawSkill);
        var runa = Runa(game, guard);
        Dice100.Then(1, 1000, 99);
        await Round(game);
        Assert.Contains(CantSee, runa.Lines());
        var player = runa.Context.Player;
        (guard.Fighting, guard.Position) = (null, Position.Standing);
        (player.Fighting, player.Position) = (null, Position.Standing);
        return runa;
    }

    /// <summary>What affects do to the hitroll and the armor class.</summary>
    private static (int Hitroll, int ArmorClass) Numbers(TestGame game, ICombatant who)
    {
        var stats = game.Service<EffectiveStats>();
        return (stats.Breakdown<Hitroll>(who).Affects, stats.Breakdown<ArmorClass>(who).Affects);
    }

    /// <summary>The server starts with such content, and --validate prints what it tells.</summary>
    private static (ServerBootstrap.LoadedRules Rules, string Output) Check(string root)
    {
        var rules = ServerBootstrap.BuildRules(root);
        ServerBootstrap.StopOnBrokenRules(rules);
        var log = new FakeLogger();
        ServerBootstrap.ReportAffects(rules, log);
        Assert.Equal(
            rules.AffectFindings.Select(finding => $"Affect content: {finding.Location}: {finding.Message}"),
            log.Collector.GetSnapshot().SkipLast(1).Select(record => record.Message));
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(root, output);
        return (rules, output.ToString());
    }

    private static void AssertClawIsLeftOut(ServerBootstrap.LoadedRules rules, string path, string why)
    {
        var finding = Assert.Single(rules.SkillFindings);
        Assert.Equal((ClawFile, path), (finding.File, finding.Path));
        Assert.Contains(why, finding.Message);
        Assert.False(rules.SkillRegistry.IsAvailable(ClawSkill));
        Assert.True(rules.SkillRegistry.IsAvailable(Kick));
    }

    private static void Write(string root, string file, string text)
    {
        var path = Path.Combine(root, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static SkillTree With(JsonObject hex)
    {
        var skills = SkillTree.Shipped();
        skills.Add("hex.json", hex);
        return skills;
    }

    /// <summary>It always happens, and does nothing but give the affect.</summary>
    private static JsonObject HexSkill() => JsonNode.Parse("""
        {
          "version": 1, "id": 992, "slug": "hex", "name": "hex", "status": "active",
          "targetType": "SingleEnemy",
          "minimumPosition": "Fighting",
          "trigger": { "when": "attack", "chance": "return skillPercent > 0" },
          "onHit": [
            { "kind": "afflict", "affect": "dazed", "duration": 3,
              "messages": { "victim": "You feel dazed.", "room": "$N staggers." } }
          ],
          "messages": [
            { "hit": { "attacker": "You hex $N.", "victim": "$n hexes you.", "room": "$n hexes $N." } }
          ]
        }
        """)!.AsObject();
}
