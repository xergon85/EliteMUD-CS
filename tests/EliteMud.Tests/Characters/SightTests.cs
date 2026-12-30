using System.Text.Json.Nodes;
using EliteMud.Application.Characters;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Combat;
using EliteMud.Tests.Server;
using EliteMud.Tests.Skills;
using Microsoft.Extensions.DependencyInjection;

namespace EliteMud.Tests.Characters;

/// <summary>
/// Who a blind character can see (docs/intents/71-who-a-blind-character-can-see.md), as those in the room read it. The dice
/// show their most unless a test says otherwise, so every blow hits. Players may fight each other here.
/// </summary>
public sealed class SightTests() : MobFight(RoomFlags.PkOk, waysOut: true)
{
    private const string Hey = "'Hey!  You're the fiend that attacked me!!!', exclaims ";

    private static readonly SkillId Backstab = new(315);
    private static readonly SkillId Rescue = new(325);
    private static readonly SkillId Track = new(333);
    private static readonly SkillId Disarm = new(345);
    private static readonly SkillId Circle = new(372);
    private static readonly SkillId ClawSkill = new(384);

    // ===== 1 and 2. A fight =====

    [Fact]
    public async Task InAFight_SheReadsSomeone_AndFreyaBothNames()
    {
        var game = Game();
        var orc = Orc(Bite);
        var runa = Player(game, "Runa", hitPoints: 1000);
        var freya = Player(game, "Freya");
        Fight(runa.Context.Player, orc);
        Blind(runa.Context.Player);

        await Round(game);

        var read = runa.Lines();
        Assert.Contains(read, line => line.StartsWith("Someone ") && line.Contains("bite"));
        Assert.Contains(read, line => line.StartsWith("You ") && line.Contains(" someone"));
        Assert.DoesNotContain(read, line => line.Contains("orc"));
        var seen = freya.Lines();
        Assert.Contains(seen, line => line.StartsWith("An orc ") && line.Contains("Runa"));
        Assert.Contains(seen, line => line.StartsWith("Runa ") && line.Contains("an orc"));
    }

    [Fact]
    public async Task OfTwoOthersFighting_SheReadsThatSomeoneHitsSomeone()
    {
        var game = Game();
        Fight(Orc(Bite), Player(game, "Thor", hitPoints: 1000).Context.Player);
        var runa = BlindPlayer(game, "Runa");

        await Round(game);

        var read = runa.Lines();
        Assert.NotEmpty(read);
        Assert.All(read, line => Assert.Matches("^Someone .*someone", line));
    }

    // ===== 3 and 4. Finding someone =====

    [Theory]
    [InlineData("kill orc", "You don't see 'orc' here.")]
    [InlineData("kick orc", "Kick who?")]
    [InlineData("cast 'magic missile' orc", "Nobody here by that name.")]
    [InlineData("rescue thor", "You don't see 'thor' here.")]
    [InlineData("rescue orc", "You don't see 'orc' here.")]
    [InlineData("tell thor hi", "No such player around.")]
    [InlineData("consider orc", "Consider killing who?")]
    [InlineData("track orc", "You can't find a trail to 'orc'.")]
    public async Task WhomSheCantSee_SheCantFind(string line, string answer)
    {
        var game = Game();
        var orc = Orc(Bite);
        Player(game, "Thor");
        var runa = Player(game, "Runa");
        var player = runa.Context.Player;
        player.SetSkill(Kick, 100);
        player.SetSkill(Rescue, 100);
        player.SetSkill(Track, 100);
        player.SetSpell(new SpellId(32), 100);
        player.MaxMana = player.Mana = 100;
        // What she reads today for a name that isn't there
        await game.Type(runa, line.Replace("orc", "nobody").Replace("thor", "nobody"));
        var today = runa.Lines().Select(read => read.Replace("nobody", line.Contains("orc") ? "orc" : "thor"));
        Blind(player);

        await game.Type(runa, line);

        var read = runa.Lines();
        Assert.Equal(today, read);
        Assert.Equal([answer], read);
        Assert.Null(orc.Fighting);
        Assert.Null(player.Fighting);
    }

    [Fact]
    public async Task AnOrcInAnotherRoom_SheTracksOnceSheSeesAgain()
    {
        var game = Game();
        World.Population.Move(Orc(Bite), Alley);
        var runa = BlindPlayer(game, "Runa");
        runa.Context.Player.SetSkill(Track, 100);

        await game.Type(runa, "track orc");
        Assert.Equal(["You can't find a trail to 'orc'."], runa.Lines());

        runa.Context.Player.RemoveAffect(AffectSource.File(1));
        await game.Type(runa, "track orc");
        Assert.StartsWith("You sense a trail ", runa.Lines()[0]);
    }

    /// <summary>The ghost is there first, and by the same word, but the orc is the one they find.</summary>
    [Fact]
    public async Task ConsiderAndTrack_PassOverWhomSheDoesntSee_AndFindTheNext()
    {
        using var game = new TestGame(World, Dice100, configure: services =>
            services.AddSingleton(new Sight([.. Sight.Standard.InOrder, new NobodySees("a ghost of an orc")])));
        Enter(Definition("ghost orc", "a ghost of an orc", Bite) with { Level = 60 });
        var orc = Orc(Bite);
        var runa = Player(game, "Runa");
        runa.Context.Player.SetSkill(Track, 100);

        await game.Type(runa, "consider orc");
        Assert.Equal("The perfect match!", runa.Lines()[2]);

        World.Population.Move(orc, Alley);
        await game.Type(runa, "track orc");
        Assert.StartsWith("You sense a trail ", runa.Lines()[0]);
    }

    [Fact]
    public async Task WithoutAName_SheKicksWhomSheFights()
    {
        var game = Game();
        var orc = Orc(Bite);
        var runa = Player(game, "Runa");
        runa.Context.Player.SetSkill(Kick, 100);
        Fight(runa.Context.Player, orc);
        Blind(runa.Context.Player);

        await game.Type(runa, "kick");

        Assert.Equal(995, orc.HitPoints);
        Assert.DoesNotContain(runa.Lines(), line => line.Contains("orc"));
    }

    [Fact]
    public async Task SheCanNameHerself()
    {
        var game = Game();
        var runa = BlindPlayer(game, "Runa");
        var player = runa.Context.Player;
        player.HitPoints = 10;
        player.MaxMana = player.Mana = 100;
        player.SetSpell(new SpellId(16), 100);

        await game.Type(runa, "cast 'cure light' runa");

        Assert.True(player.HitPoints > 10);
    }

    // ===== 5 and 6. What the others do =====

    [Theory]
    [InlineData("stand", Position.Sitting)]
    [InlineData("rest", Position.Standing)]
    [InlineData("sleep", Position.Standing)]
    [InlineData("wake", Position.Sleeping)]
    [InlineData("drop thing", Position.Standing)]
    [InlineData("get thing", Position.Standing)]
    [InlineData("wear thing", Position.Standing)]
    [InlineData("remove thing", Position.Standing)]
    [InlineData("activate gate", Position.Standing)]
    [InlineData("enter arch", Position.Standing)]
    [InlineData("flee", Position.Standing)]
    public async Task WhatIsOnlySeen_SheDoesntRead(string line, Position position)
    {
        var game = Game();
        var thor = Player(game, "Thor");
        var player = thor.Context.Player;
        player.Position = position;
        player.Level = 120; // may open any portal
        var thing = Armor();
        switch (line)
        {
            case "drop thing" or "wear thing":
                player.AddToInventory(thing);
                break;
            case "get thing":
                PutOnTheGround(thing);
                break;
            case "remove thing":
                player.Equip(thing, EquipmentSlot.Head);
                break;
        }

        PutOnTheGround(Portal(5, "gate", closed: true));
        PutOnTheGround(Portal(6, "arch", closed: false));
        var runa = BlindPlayer(game, "Runa");
        var freya = Player(game, "Freya");

        await game.Type(thor, line);

        Assert.StartsWith("Thor ", freya.Lines()[0]);
        Assert.Empty(runa.Lines());
    }

    [Fact]
    public async Task WhoComesOutOfAPortal_IsOnlySeen()
    {
        var game = Game();
        var thor = Player(game, "Thor");
        PutOnTheGround(Portal(6, "arch", closed: false));
        var runa = BlindPlayer(game, "Runa");
        var freya = Player(game, "Freya");
        World.Population.Move(runa.Context.Player, Alley);
        World.Population.Move(freya.Context.Player, Alley);

        await game.Type(thor, "enter arch");

        Assert.Equal(["Thor appears from the arch."], freya.Lines());
        Assert.Empty(runa.Lines());
    }

    [Theory]
    [InlineData("sit", "Thor sits down.", "Someone sits down.")]
    [InlineData("say hello", "Thor says, 'hello'.", "Someone says, 'hello'.")]
    [InlineData("say $n $t {a^b} #rred", "Thor says, '$n $t {a^b} red'.", "Someone says, '$n $t {a^b} red'.")]
    [InlineData("emote waves", "Thor waves ", "Someone waves ")]
    [InlineData("emote $n $N $t {a^b} waves", "Thor $n $N $t {a^b} waves ", "Someone $n $N $t {a^b} waves ")]
    [InlineData("gossip hi {a^b} $n", "Thor gossips, 'hi {a^b} $n'", "Someone gossips, 'hi {a^b} $n'")]
    [InlineData("shout hi {a^b} $n", "Thor yells, 'hi {a^b} $n'", "Someone yells, 'hi {a^b} $n'")]
    [InlineData("recall", "The gods reach down and escort Thor to safety!",
        "The gods reach down and escort someone to safety!")]
    public async Task WhatIsHeard_SheReadsAsSomeone(string line, string seen, string heard)
    {
        var game = Game();
        var thor = Player(game, "Thor");
        thor.Context.Player.Movement = 100;
        var runa = BlindPlayer(game, "Runa");
        var freya = Player(game, "Freya");

        await game.Type(thor, line);

        Assert.Equal(seen, freya.Lines()[^1]);
        Assert.Equal(heard, runa.Lines()[^1]);
    }

    /// <summary>As in legacy, where a line always begins with a capital (comm.c:1726).</summary>
    [Fact]
    public async Task ANameWithASmallLetter_BeginsALineWithACapital()
    {
        var game = Game();
        var thor = Player(game, "thor");
        thor.Context.Player.Movement = 100;
        var freya = Player(game, "Freya");
        var runa = BlindPlayer(game, "Runa");

        foreach (var line in new[] { "sit", "say hello", "emote waves", "gossip hi", "shout hi" })
        {
            await game.Type(thor, line);

            Assert.StartsWith("Thor ", Assert.Single(freya.Lines()));
            Assert.StartsWith("Someone ", Assert.Single(runa.Lines()));
        }
    }

    // ===== 7. Someone dies =====

    [Fact]
    public async Task WhenSheKillsTheOrc_SheReadsHerOwnLines_AndTheCry()
    {
        var game = Game();
        var orc = Orc(Bite);
        orc.HitPoints = 1;
        var runa = BlindPlayer(game, "Runa");
        var freya = Player(game, "Freya");
        Fight(runa.Context.Player, orc);

        await Round(game);

        var read = runa.Lines();
        Assert.DoesNotContain(read, line => line.Contains("is dead") || line.Contains("orc"));
        Assert.Contains("Your blood freezes as you hear someone's death cry.", read);
        Assert.Contains(read, line => line.Contains("experience"));
        Assert.Contains("An orc is dead!  R.I.P.", freya.Lines());
    }

    /// <summary>A death takes her blindness, but not before the blow that killed her.</summary>
    [Fact]
    public async Task WhenShesKilledBlind_SheDoesntReadWhoDidIt()
    {
        var game = Game();
        var runa = BlindPlayer(game, "Runa");
        runa.Context.Player.HitPoints = 1;
        var orc = Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = MobFlags.Aggressive });

        await game.Tick();

        Assert.Null(orc.Fighting);
        var read = runa.Lines();
        Assert.StartsWith("Someone ", read[0]);
        Assert.Contains("You are dead!  Sorry...", read);
        Assert.DoesNotContain(read, line => line.Contains("orc"));
    }

    /// <summary>The claw that blinds her is the last she sees.</summary>
    [Fact]
    public async Task TheClawThatBlindsHer_IsReadWithTheName_AndTheNextBlowWithout()
    {
        var game = Game();
        var guard = Guard();
        guard.SetProficiency(ClawSkill, 100);
        var runa = Runa(game, guard);
        Dice100.Then(1, 1000, 99);

        await Round(game);
        Assert.Equal("An elite guard claws your eyes out. [10]", runa.Lines()[0]);

        await Round(game);
        Assert.StartsWith("Someone ", runa.Lines()[0]);
    }

    /// <summary>What becomes of someone is only seen, also by the one who did it.</summary>
    [Theory]
    [InlineData(-1, "is stunned")]
    [InlineData(-4, "is incapacitated")]
    [InlineData(-7, "is mortally wounded")]
    public async Task WhatBecomesOfHerVictim_SheDoesntRead(int left, string state)
    {
        var game = Game();
        var thor = Player(game, "Thor");
        thor.Context.Player.HitPoints = (short)(left + 5);
        var runa = BlindPlayer(game, "Runa");
        runa.Context.Player.SetSkill(Kick, 100);
        Fight(runa.Context.Player, thor.Context.Player);
        var freya = Player(game, "Freya");

        await game.Type(runa, "kick");

        Assert.Contains(freya.Lines(), line => line.StartsWith("Thor ") && line.Contains(state));
        Assert.DoesNotContain(runa.Lines(), line => line.Contains(state));
        Assert.NotEmpty(thor.Lines());
    }

    [Fact]
    public async Task WhoFleesFromHerBlow_IsOnlySeen()
    {
        var game = Game();
        var thor = Player(game, "Thor");
        thor.Context.Player.WimpyLevel = 99;
        var runa = BlindPlayer(game, "Runa");
        runa.Context.Player.SetSkill(Kick, 100);
        Fight(runa.Context.Player, thor.Context.Player);
        var freya = Player(game, "Freya");

        await game.Type(runa, "kick");

        Assert.Equal(Alley, thor.Context.Player.RoomId);
        Assert.Contains("Thor panics, and attempts to flee.", freya.Lines());
        Assert.DoesNotContain(runa.Lines(), line => line.Contains("panics"));
        Assert.Contains("You flee head over heels.", thor.Lines());
    }

    // ===== 8 and 9. Mobs =====

    [Theory]
    [InlineData(MobFlags.Aggressive)]
    [InlineData(MobFlags.Memory)]
    public async Task ABlindMob_AttacksNobody_UntilItSees(MobFlags flags)
    {
        var game = Game();
        var orc = Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = flags | MobFlags.Sentinel });
        var thor = Player(game, "Thor", hitPoints: 1000);
        orc.RememberPlayer(thor.Context.Player.Id);
        Blind(orc);

        await game.Tick();
        Assert.Null(orc.Fighting);
        Assert.Empty(thor.Lines());

        orc.RemoveAffect(AffectSource.File(1));
        await game.Tick();
        Assert.Same(thor.Context.Player, orc.Fighting);
    }

    [Fact]
    public async Task ABlindMob_DoesntFollowTheTrackOfWhomItRemembers()
    {
        var game = Game();
        var orc = Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = MobFlags.Memory });
        var thor = Player(game, "Thor");
        World.Population.Move(thor.Context.Player, Alley);
        orc.RememberPlayer(thor.Context.Player.Id);
        Blind(orc);

        await game.Tick();
        Assert.Null(orc.TrackingPath);

        orc.RemoveAffect(AffectSource.File(1));
        await game.Tick();
        Assert.NotNull(orc.TrackingPath);
    }

    /// <summary>Legacy asks nothing on the way (mobact.c:166).</summary>
    [Fact]
    public async Task AMobBlindedOnATrail_WalksItToTheEnd()
    {
        var game = Game();
        var orc = Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = MobFlags.Memory });
        var thor = Player(game, "Thor");
        World.Population.Move(thor.Context.Player, Alley);
        orc.RememberPlayer(thor.Context.Player.Id);
        await game.Tick();
        Assert.NotNull(orc.TrackingPath);
        Blind(orc);

        await game.Tick();
        Assert.Equal(Alley, orc.RoomId);

        await game.Tick();
        Assert.Null(orc.Fighting);
    }

    /// <summary>What it says is heard.</summary>
    [Fact]
    public async Task AMobThatRemembersHer_IsHeardAsSomeone()
    {
        var game = Game();
        var orc = Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = MobFlags.Memory });
        var runa = BlindPlayer(game, "Runa");
        var freya = Player(game, "Freya");
        orc.RememberPlayer(runa.Context.Player.Id);

        await game.Service<GameTickService>().ProcessMobAiAsync(CancellationToken.None);

        Assert.Equal(Hey + "someone.", runa.Lines()[0]);
        Assert.Equal(Hey + "an orc.", freya.Lines()[0]);
    }

    [Fact]
    public async Task ABlindMobInAFight_FightsOn_AndIsHelped()
    {
        var game = Game();
        var orc = Orc(Bite);
        var wolf = Enter(Definition("wolf", "a wolf", Bite) with { ParsedFlags = MobFlags.Helper });
        var thor = Player(game, "Thor", hitPoints: 1000);
        Fight(orc, thor.Context.Player);
        Blind(orc);
        Blind(wolf);

        await Round(game);

        Assert.Same(thor.Context.Player, orc.Fighting);
        Assert.Same(thor.Context.Player, wolf.Fighting);
        Assert.Contains(thor.Lines(), line => line.StartsWith("An orc "));
    }

    // ===== 10. Sight comes back =====

    [Fact]
    public async Task WhenSightComesBack_TheNextLineIsAsBefore()
    {
        var game = Game();
        var thor = Player(game, "Thor");
        var runa = BlindPlayer(game, "Runa");
        await game.Type(thor, "say hello");
        Assert.Equal(["Someone says, 'hello'."], runa.Lines());

        runa.Context.Player.RemoveAffect(AffectSource.File(1));

        await game.Type(thor, "say hello");
        await game.Type(thor, "rest");
        Assert.Equal(["Thor says, 'hello'.", "Thor sits down and rests."], runa.Lines());
        await game.Type(runa, "tell thor hi");
        Assert.Equal("You tell Thor 'hi'", runa.Lines()[0]);
    }

    // ===== 11. Wherever they are =====

    [Fact]
    public async Task FromAnotherRoom_AGossipIsSomeones_ATellHasItsName_AndSheCanReply()
    {
        var game = Game();
        var thor = Player(game, "Thor");
        thor.Context.Player.Movement = 100;
        var runa = BlindPlayer(game, "Runa");
        World.Population.Move(runa.Context.Player, Alley);

        await game.Type(thor, "gossip hi");
        await game.Type(thor, "shout hi");
        Assert.Equal(["Someone gossips, 'hi'", "Someone yells, 'hi'"], runa.Lines());

        await game.Type(thor, "tell runa hi");
        Assert.Equal(["Thor tells you 'hi'"], runa.Lines());
        thor.Lines();

        await game.Type(runa, "reply hello");
        Assert.Contains("Thor", runa.Lines()[0]);
        Assert.Contains("Runa", Assert.Single(thor.Lines()));

        await game.Type(runa, "who");
        var who = runa.Lines();
        Assert.Contains(who, line => line.Contains("Runa"));
        Assert.DoesNotContain(who, line => line.Contains("Thor"));
        Assert.Contains("1 visible characters displayed.", who);
    }

    // ===== 13. Skills =====

    /// <summary>Of each pair the first is only seen. Both of what Runa bashes with are read by those who see.</summary>
    [Theory]
    [InlineData(1, "Thor easily bashes Troll.", "Someone sends someone sprawling with a powerful bash!")]
    [InlineData(101, "Thor tries to bash Troll but ends up eating dirt.",
        "Someone avoids being bashed by someone who loses his balance and falls!")]
    public async Task OfABash_SheReadsOnlyWhatIsHeard(int roll, string onlySeen, string heard)
    {
        var game = Game();
        var thor = Basher(game);
        var troll = Player(game, "Troll");
        var runa = BlindPlayer(game, "Runa");
        var freya = Player(game, "Freya");
        Dice100.Then(1, 101, roll);

        await game.Type(thor, "bash troll");

        Assert.Equal(onlySeen, freya.Lines()[0]);
        Assert.Equal([heard], runa.Lines());
        Assert.Equal(2, thor.Lines().Count);
        Assert.NotEmpty(troll.Lines());
    }

    [Theory]
    [InlineData(1, "Thor easily circles around Troll.")]
    [InlineData(101, "Thor tries to circle around Troll but fails.")]
    public async Task ACircle_IsOnlySeen(int roll, string onlySeen)
    {
        var game = Game();
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.SetSkill(Circle, 100);
        thor.Context.Player.SetSkill(Backstab, 100);
        thor.Context.Player.Equip(Dagger(), EquipmentSlot.Wield);
        var troll = Player(game, "Troll", hitPoints: 1000);
        Fight(thor.Context.Player, troll.Context.Player);
        var runa = BlindPlayer(game, "Runa");
        var freya = Player(game, "Freya");
        Dice100.Then(1, 101, roll);

        await game.Type(thor, "circle");

        Assert.Equal(onlySeen, freya.Lines()[0]);
        Assert.DoesNotContain(runa.Lines(), line => line.Contains("circle"));
        Assert.Contains("circle around Troll", thor.Lines()[0]);
    }

    /// <summary>Whoever is disarmed reads it, blind or not.</summary>
    [Fact]
    public async Task ADisarm_IsOnlySeen_ButTheVictimReadsIt()
    {
        var game = Game();
        var thor = Player(game, "Thor");
        thor.Context.Player.SetSkill(Disarm, 100);
        var troll = BlindPlayer(game, "Troll");
        troll.Context.Player.Equip(Dagger(), EquipmentSlot.Wield);
        Fight(thor.Context.Player, troll.Context.Player);
        var runa = BlindPlayer(game, "Runa");
        var freya = Player(game, "Freya");

        await game.Type(thor, "disarm");

        Assert.Equal("Thor easily disarms Troll, sending a dagger flying.", freya.Lines()[0]);
        Assert.Empty(runa.Lines());
        Assert.Equal("Someone makes a quick manouver, disarming you.", troll.Lines()[0]);
    }

    [Fact]
    public async Task OfAClaw_SheReadsTheClaw_AndNotThatTheVictimFlails()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.SetSkill(ClawSkill, 100);
        Fight(thor.Context.Player, orc);
        var runa = BlindPlayer(game, "Runa");
        Dice100.Then(1, 1000, 99);

        await Round(game);

        var read = runa.Lines();
        Assert.Contains("Someone claws someone's eyes out.", read);
        Assert.DoesNotContain(read, line => line.Contains("blindly"));
    }

    /// <summary>Each line is sent by itself, so she misses only the one that is only seen.</summary>
    [Fact]
    public async Task AnAfflictsRoom_CanBeAList_OfLinesToldAndOnlySeen()
    {
        var skills = SkillTree.Shipped();
        Write(skills.Skill(ClawSkill.Value), "onHit/1/messages/room",
            """["$n grins.", {"onlySeen": "$N flails at $n."}, "$N howls."]""");
        var game = Game(skills);
        var orc = Orc(Bite);
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.SetSkill(ClawSkill, 100);
        Fight(thor.Context.Player, orc);
        var runa = BlindPlayer(game, "Runa");
        var freya = Player(game, "Freya");
        Dice100.Then(1, 1000, 99);

        await Round(game);

        Assert.Equal(
            ["Thor claws an orc's eyes out.", "Thor grins.", "An orc flails at Thor.", "An orc howls."],
            freya.Lines().Take(4));
        Assert.Equal(
            ["Someone claws someone's eyes out.", "Someone grins.", "Someone howls."], runa.Lines().Take(3));
    }

    // ===== 14. Mistakes in a file =====

    [Theory]
    [InlineData("messages/0/hit/attacker", """{"onlySeen": "You claw $N."}""", "messages[0].hit.attacker", "is an object; it takes text")]
    [InlineData("messages/0/hit/victim", """{"onlySeen": "$n claws you."}""", "messages[0].hit.victim", "is an object; it takes text")]
    [InlineData("messages/0/hit/room", "{}", "messages[0].hit.room.onlySeen", "is missing or blank")]
    [InlineData("messages/0/hit/room", """{"onlySeen": " "}""", "messages[0].hit.room.onlySeen", "is missing or blank")]
    [InlineData("messages/0/hit/room", """{"onlySeen": 5}""", "messages[0].hit.room.onlySeen", "it takes text")]
    [InlineData("messages/0/hit/room", """["One.", {"onlySeen": "Two.", "told": "Three."}]""",
        "messages[0].hit.room[1].told", "isn't a field")]
    [InlineData("messages/0/hit/room", """["One.", 5]""", "messages[0].hit.room[1]", "is 5; it takes text")]
    [InlineData("messages/0/hit/room", "[]", "messages[0].hit.room", "is an empty list")]
    [InlineData("messages/0/hit/room", """{"onlySeen": "$p flies."}""", "messages[0].hit.room.onlySeen", "names the wielded weapon")]
    [InlineData("onHit/1/messages/victim", """{"onlySeen": "You can't see."}""", "onHit[1].messages.victim", "is an object; it takes text")]
    [InlineData("onHit/1/messages/room", "{}", "onHit[1].messages.room", "has no onlySeen")]
    [InlineData("onHit/1/messages/room", """{"onlySeen": " "}""", "onHit[1].messages.room.onlySeen", "is blank")]
    [InlineData("onHit/1/messages/room", """{"onlySeen": "$N flails.", "told": "No."}""", "onHit[1].messages.room.told", "doesn't take")]
    [InlineData("onHit/1/messages/room", "5", "onHit[1].messages.room", "is 5; it takes text, or an object with onlySeen, or a list of these")]
    [InlineData("onHit/1/messages/room", "[]", "onHit[1].messages.room", "is an empty list")]
    [InlineData("onHit/1/messages/room", """["One.", 5]""", "onHit[1].messages.room[1]", "is 5; it takes text, or an object with onlySeen")]
    [InlineData("onHit/1/messages/room", """["One.", " "]""", "onHit[1].messages.room[1]", "is blank")]
    [InlineData("onHit/1/messages/room", """["One.", {}]""", "onHit[1].messages.room[1]", "has no onlySeen")]
    [InlineData("onHit/1/messages/room", """[{"onlySeen": " "}, "Two."]""", "onHit[1].messages.room[0].onlySeen", "is blank")]
    [InlineData("onHit/1/messages/room", """["One.", {"onlySeen": "Two.", "told": "Three."}]""",
        "onHit[1].messages.room[1].told", "doesn't take")]
    public void OnlySeenWhereItDoesntBelong_IsToldAtItsPlace_AndTheSkillIsLeftOut(
        string field, string written, string path, string why)
    {
        var skills = SkillTree.Shipped();
        Write(skills.Skill(ClawSkill.Value), field, written);
        using var content = new SkillContent();

        var rules = ServerBootstrap.BuildRules(content.Folder(skills, zones: false));

        ServerBootstrap.StopOnBrokenRules(rules);
        var finding = Assert.Single(rules.SkillFindings);
        Assert.Equal(("rules/skills/claw.json", path), (finding.File, finding.Path));
        Assert.Contains(why, finding.Message);
        Assert.False(rules.SkillRegistry.IsAvailable(ClawSkill));
        Assert.True(rules.SkillRegistry.IsAvailable(Kick));
    }

    // ===== 15. Another reason =====

    [Fact]
    public async Task AnotherReason_IsFollowedByNamesFindingWhoAndMobs()
    {
        using var game = new TestGame(World, Dice100, configure: services =>
            services.AddSingleton(new Sight([.. Sight.Standard.InOrder, new NobodySees("Thor")])));
        var orc = Enter(Definition("orc", "an orc", Bite) with { ParsedFlags = MobFlags.Aggressive });
        var thor = Player(game, "Thor");
        var runa = Player(game, "Runa");
        World.Population.Move(orc, Alley);

        await game.Type(thor, "say hello");
        await game.Type(thor, "rest");
        Assert.Equal(["Someone says, 'hello'."], runa.Lines());

        await game.Type(runa, "kill thor");
        Assert.Equal(["You don't see 'thor' here."], runa.Lines());

        await game.Type(runa, "who");
        Assert.Contains("1 visible characters displayed.", runa.Lines());
        await game.Type(thor, "who");
        Assert.Contains("2 visible characters displayed.", thor.Lines());

        World.Population.Move(runa.Context.Player, Alley);
        World.Population.Move(orc, Yard);
        await game.Service<GameTickService>().ProcessMobAiAsync(CancellationToken.None);
        Assert.Null(orc.Fighting);
    }

    private sealed class NobodySees(string name) : ISightRule
    {
        public bool CanSee(ICombatant viewer, ICombatant other) => other.Name != name;

        public bool CanSee(ICombatant viewer, ObjectDefinition thing) => true;
    }

    // ===== Helpers =====

    private TestConnection BlindPlayer(TestGame game, string name)
    {
        var connection = Player(game, name);
        Blind(connection.Context.Player);
        return connection;
    }

    /// <summary>Only blind, without what else the shipped affect does.</summary>
    private static void Blind(ICombatant who) => who.AddAffect(new Affect
    {
        Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

    private static void Fight(ICombatant one, ICombatant other)
    {
        (other.Position, other.Fighting) = (Position.Fighting, one);
        (one.Position, one.Fighting) = (Position.Fighting, other);
    }

    private static ObjectInstance Armor() => new(3, Item("Armor").Definition with { WearSlots = ["Take", "Head"] });

    /// <summary>In the yard.</summary>
    private void PutOnTheGround(ObjectInstance thing)
    {
        var someone = new PlayerState(99, "Someone", Yard);
        someone.AddToInventory(thing);
        Assert.True(World.DropObject(someone, thing.InstanceId));
    }

    private static ObjectInstance Dagger() => new(4, Item(
        "Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 4, DamageType.Stab, 0) }).Definition with
    {
        ShortDescription = "a dagger"
    });

    /// <summary>To the alley.</summary>
    private static ObjectInstance Portal(int id, string name, bool closed) => new(id, new ObjectDefinition(
        id, name, $"the {name}", "A portal is here.", "Desc", "Portal", new List<string>(), new List<string>(), null,
        new List<int> { Alley, closed ? PortalState.ClosedFlag : 0, -1, -1, -1, -1 }, 0, 0, new List<IStatModifier>()));

    /// <summary>Writes a field, by its path with slashes.</summary>
    private static void Write(JsonObject skill, string at, string json)
    {
        var steps = at.Split('/');
        JsonNode owner = skill;
        foreach (var step in steps[..^1])
        {
            owner = int.TryParse(step, out var index) ? owner[index]! : owner[step]!;
        }

        owner[steps[^1]] = JsonNode.Parse(json);
    }
}
