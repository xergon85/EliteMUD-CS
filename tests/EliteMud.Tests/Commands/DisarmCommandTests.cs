using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Combat;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What a player and the room see when someone types "disarm" (docs/intents/69-disarm-from-a-file.md; legacy do_disarm,
/// act.offensive.c:797), and where the weapon is after it. The roll of the skill is from 1 to 101, and 1 unless a test says
/// otherwise. Players may fight each other here.
/// </summary>
public sealed class DisarmCommandTests() : MobFight(RoomFlags.PkOk)
{
    private const string SentFlying = "You send his weapon flying.";
    private const string Failed = "You try to disarm your opponent but fail.";

    private static readonly SkillId DisarmFoe = new(345);

    // ===== The roll passes =====

    [Fact]
    public async Task TheOrcsSword_EndsUpOnTheFloor_Once()
    {
        var game = Game();
        var orc = TheOrc();
        var sword = Wield(orc);
        var thor = Thor(game, orc);
        var runa = Player(game, "Runa");

        await game.Type(thor, "disarm");

        Assert.Equal([SentFlying], thor.Lines());
        Assert.Equal(["Thor easily disarms the orc, sending a long sword flying."], runa.Lines());
        Assert.Same(sword, Assert.Single(World.GetObjectsInRoom(Yard)));
        Assert.Empty(orc.Equipment);
        Assert.Empty(orc.Inventory);
        Assert.Equal((1000, 2), (orc.HitPoints, thor.Context.Player.WaitState));
    }

    /// <summary>Also an orc that picks up what lies around when it isn't in a fight.</summary>
    [Fact]
    public async Task TheOrc_FightsOnWithoutIt_AndItsCorpseDoesntHaveIt()
    {
        var game = Game();
        var orc = TheOrc(flags: MobFlags.Scavenger);
        var sword = Wield(orc);
        var thor = Thor(game, orc);
        var player = thor.Context.Player;
        await game.Type(thor, "disarm");

        await game.Tick();

        Assert.Same(player, orc.Fighting);
        Assert.True(player.HitPoints < 1000);
        Assert.Null(orc.Wielded());
        Assert.Same(sword, Assert.Single(World.GetObjectsInRoom(Yard)));

        player.SetSkill(Kick, 100);
        player.WaitState = 0;
        orc.HitPoints = 1;
        await game.Type(thor, "kick");

        Assert.DoesNotContain(orc, World.Population.MobsIn(Yard));
        var onTheFloor = World.GetObjectsInRoom(Yard);
        Assert.Single(onTheFloor, thing => thing == sword);
        var corpse = Assert.Single(onTheFloor, thing => thing != sword);
        Assert.Empty(corpse.Contents);
    }

    // ===== The roll fails =====

    [Fact]
    public async Task AMiss_IsReadByNobodyElse_AndOnlyCostsTheWait()
    {
        var game = Game();
        var thor = Thor(game);
        var rival = Player(game, "Rival");
        var sword = Wield(rival.Context.Player);
        Fight(thor.Context.Player, rival.Context.Player);
        var runa = Player(game, "Runa");
        Dice100.Then(1, 101, 101);

        await game.Type(thor, "disarm");

        Assert.Equal([Failed], thor.Lines());
        Assert.Empty(rival.Lines());
        Assert.Empty(runa.Lines());
        Assert.Same(sword, rival.Context.Player.Wielded());
        Assert.Empty(World.GetObjectsInRoom(Yard));
        Assert.Equal((100, 2), (rival.Context.Player.HitPoints, thor.Context.Player.WaitState));
    }

    /// <summary>The roll is below the skill minus the level of the one he fights.</summary>
    [Theory]
    [InlineData(95, 20, 74, true)]
    [InlineData(95, 20, 75, false)]
    [InlineData(21, 20, 1, false)]
    [InlineData(20, 20, 1, false)]
    [InlineData(5, 20, 1, false)]
    public async Task AHigherLevel_IsHarderToDisarm(byte skill, int level, int roll, bool falls)
    {
        var game = Game();
        var orc = TheOrc(level);
        Wield(orc);
        var thor = Thor(game, orc);
        thor.Context.Player.SetSkill(DisarmFoe, skill);
        Dice100.Then(1, 101, roll);

        await game.Type(thor, "disarm");

        Assert.Equal(falls ? SentFlying : Failed, thor.Lines()[0]);
        Assert.Equal(falls, orc.Wielded() is null);
    }

    // ===== A player is disarmed =====

    /// <summary>What the sword gave him goes with it, and comes back with it.</summary>
    [Fact]
    public async Task ADisarmedPlayer_LosesWhatItGave_AndCanTakeItUpAgain()
    {
        var game = Game();
        var thor = Player(game, "Thor");
        var player = thor.Context.Player;
        var stats = game.Service<EffectiveStats>();
        var unarmed = stats.Read<Hitroll>(player).Value;
        var sword = Wield(player, modifiers: [new StatModifier<Hitroll>(3)]);
        Assert.Equal(unarmed + 3, stats.Read<Hitroll>(player).Value);

        await Disarm(game, player);

        Assert.Equal(["Runa makes a quick manouver, disarming you."], thor.Lines());
        Assert.Null(player.WieldedWeapon());
        Assert.Empty(player.Inventory);
        Assert.Equal(unarmed, stats.Read<Hitroll>(player).Value);

        await game.Type(thor, "get sword");
        await game.Type(thor, "wield sword");

        Assert.Same(sword, player.Wielded());
        Assert.Equal(unarmed + 3, stats.Read<Hitroll>(player).Value);
        Assert.Empty(World.GetObjectsInRoom(Yard));
    }

    [Fact]
    public async Task WhoeverIsFirst_TakesTheSword()
    {
        var game = Game();
        var thor = Player(game, "Thor");
        var sword = Wield(thor.Context.Player);
        var runa = await Disarm(game, thor.Context.Player);
        runa.Context.Player.WaitState = 0;

        await game.Type(runa, "get sword");
        await game.Type(thor, "get sword");

        Assert.Same(sword, Assert.Single(runa.Context.Player.Inventory));
        Assert.Empty(thor.Context.Player.Inventory);
    }

    // ===== Whom =====

    [Fact]
    public async Task WhateverIsTyped_ItIsTheOneHeFights()
    {
        var game = Game();
        var orc = TheOrc();
        Wield(orc);
        var thor = Thor(game, orc);
        var runa = Player(game, "Runa").Context.Player;
        var hers = Wield(runa);

        await game.Type(thor, "disarm runa");

        Assert.Equal([SentFlying], thor.Lines());
        Assert.Null(orc.Wielded());
        Assert.Same(hers, runa.Wielded());
        Assert.Null(runa.Fighting);
    }

    // ===== Refused =====

    /// <summary>In this order: each has everything wrong that comes after it.</summary>
    [Theory]
    [InlineData("disarm", Position.Sitting, 0, false, "Maybe you should get on your feet first?")]
    [InlineData("disarm", Position.Standing, 0, false, "You are too exhausted.")]
    [InlineData("disarm", Position.Standing, 100, false, "You are not fighting anyone.")]
    [InlineData("disarm orc", Position.Standing, 100, false, "You are not fighting anyone.")]
    [InlineData("disarm", Position.Fighting, 100, true, "The orc isn't wielding anything.")]
    public async Task WhatIsInTheWay_IsToldInOrder_AndCostsNothing(
        string line, Position position, int movement, bool fights, string answer)
    {
        var game = Game();
        var orc = TheOrc();
        var thor = Thor(game, fights ? orc : null);
        var player = thor.Context.Player;
        player.Position = position;
        player.Movement = (short)movement;
        var sword = fights ? null : Wield(orc);

        await game.Type(thor, line);

        Assert.Equal([answer], thor.Lines());
        Assert.Same(sword, orc.Wielded());
        Assert.Same(fights ? player : null, orc.Fighting);
        Assert.Equal((0, 0), (player.WaitState, Dice100.Rolls(1, 101)));
    }

    // ===== Blind (docs/intents/75-something-in-your-hands.md) =====

    [Fact]
    public async Task WhatHeCantSee_HeCantKnockAway_UntilHeSees()
    {
        var game = Game();
        var orc = TheOrc();
        var sword = Wield(orc);
        var thor = Thor(game, orc);
        Blind(thor.Context.Player);

        await game.Type(thor, "disarm");

        Assert.Equal(["Someone isn't wielding anything."], thor.Lines());
        Assert.Same(sword, orc.Wielded());
        Assert.Equal((0, 0), (thor.Context.Player.WaitState, Dice100.Rolls(1, 101)));

        thor.Context.Player.RemoveAffect(AffectSource.File(1));
        await game.Type(thor, "disarm");

        Assert.Equal([SentFlying], thor.Lines());
        Assert.Null(orc.Wielded());
    }

    /// <summary>It would disarm in every round. Blind it bites instead, and nothing is rolled for the skill.</summary>
    [Fact]
    public async Task ABlindMob_DisarmsNobody_UntilItSees()
    {
        var game = Game();
        var guard = Guard(new Trigger(DisarmFoe, 100));
        var runa = Runa(game, guard, hitPoints: 1000);
        var sword = Wield(runa.Context.Player);
        Blind(guard);

        await Round(game);

        Assert.Same(sword, runa.Context.Player.Wielded());
        Assert.True(runa.Context.Player.HitPoints < 1000);
        Assert.Equal(0, Dice100.Rolls(1, 101));

        guard.RemoveAffect(AffectSource.File(1));
        await Round(game);

        Assert.Null(runa.Context.Player.Wielded());
        Assert.Same(sword, Assert.Single(World.GetObjectsInRoom(Yard)));
    }

    // ===== Which weapon =====

    /// <summary>What it is doesn't matter, only where it is: a lamp can be knocked away too.</summary>
    [Theory]
    [InlineData(EquipmentSlot.Wield, "Weapon")]
    [InlineData(EquipmentSlot.BothHands, "Weapon")]
    [InlineData(EquipmentSlot.Wield, "Light")]
    public async Task WhatIsWielded_Falls_AndWhatIsInTheOtherHandStays(EquipmentSlot slot, string type)
    {
        var game = Game();
        var orc = TheOrc();
        var sword = Wield(orc, slot, type);
        var held = Item("Weapon");
        orc.Equip(held, EquipmentSlot.Hold);
        var thor = Thor(game, orc);

        await game.Type(thor, "disarm");

        Assert.Same(sword, Assert.Single(World.GetObjectsInRoom(Yard)));
        Assert.Same(held, Assert.Single(orc.Equipment).Value);
    }

    // ===== Getting better =====

    /// <summary>
    /// Whether it happens has dice of its own, which teach someone with a skill of 10 in 89 of 100 tries, so 20 tries are
    /// enough. He gets better at most once a minute.
    /// </summary>
    [Theory]
    [InlineData(1, 11)]
    [InlineData(101, 10)]
    public async Task HeGetsBetter_OnlyWhenItWorks(int roll, int skill)
    {
        var game = Game();
        var orc = TheOrc(level: 5);
        var thor = Thor(game, orc);
        var player = thor.Context.Player;
        player.SetSkill(DisarmFoe, 10);

        for (var tries = 0; tries < 20; tries++)
        {
            if (orc.Wielded() is null)
            {
                Wield(orc);
            }

            player.WaitState = 0;
            Dice100.Then(1, 101, roll);
            await game.Type(thor, "disarm");
        }

        Assert.Equal(skill, player.GetSkill(DisarmFoe));
        Assert.Equal(skill - 10, thor.Lines().Count(line => line == "Your skill - disarm foe - just improved!"));
    }

    // ===== Helpers =====

    /// <summary>With the skill, as good as it gets, and in a fight if there is an opponent.</summary>
    private TestConnection Thor(TestGame game, MobInstance? opponent = null)
    {
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.SetSkill(DisarmFoe, 100);
        if (opponent is not null)
        {
            Fight(thor.Context.Player, opponent);
        }

        return thor;
    }

    /// <summary>Runa, who knows how, disarms him in a fight.</summary>
    private async Task<TestConnection> Disarm(TestGame game, PlayerState victim)
    {
        var runa = Player(game, "Runa");
        runa.Context.Player.SetSkill(DisarmFoe, 100);
        Fight(runa.Context.Player, victim);
        await game.Type(runa, "disarm");
        return runa;
    }

    private static void Blind(ICombatant who) => who.AddAffect(new Affect
    {
        Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

    private static void Fight(ICombatant one, ICombatant other)
    {
        (one.Fighting, one.Position) = (other, Position.Fighting);
        (other.Fighting, other.Position) = (one, Position.Fighting);
    }

    private MobInstance TheOrc(int level = 5, MobFlags flags = MobFlags.None) =>
        Enter(Definition("orc", "the orc", Bite) with { Level = level, Sex = Sex.Male, ParsedFlags = flags });

    private static ObjectInstance Wield(
        ICombatant who, EquipmentSlot slot = EquipmentSlot.Wield, string type = "Weapon", params IStatModifier[] modifiers)
    {
        var sword = new ObjectInstance(7, new ObjectDefinition(
            7, "sword long", "a long sword", "A long sword is here.", "Desc", type,
            new List<string> { "Take", "Wield" }, new List<string>(),
            type == "Weapon" ? new ObjectDetails { Weapon = new ObjectWeapon(1, 8, DamageType.Slash, 0) } : null,
            new List<int>(), 1, 10, modifiers));
        switch (who)
        {
            case PlayerState player:
                player.Equip(sword, slot);
                break;
            case MobInstance mob:
                mob.Equip(sword, slot);
                break;
        }

        return sword;
    }
}
