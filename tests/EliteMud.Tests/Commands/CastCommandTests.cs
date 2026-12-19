using EliteMud.Application.Affects;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.SetSpell;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Effects;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
namespace EliteMud.Tests.Commands;

/// <summary>
/// What a player and the room see when someone types "cast" (legacy do_cast, spell_parser.c:656). Every die shows 1
/// unless a test says otherwise, so magic missile does 24 at level 10. What a hit leads to, such as a death, is in
/// <see cref="EliteMud.Tests.Combat.CastDamageTests"/>.
/// </summary>
public sealed class CastCommandTests : IDisposable
{
    private const int Yard = 1;
    private const int Temple = 2;
    private const int Pit = 3;
    private const int DeadZone = 4;

    private const string Unquoted = "Magic must always be enclosed by the holy magic symbols: '";
    private const string Lawful = "No.  You can't bring yourself to hurt someone here, in this place.";

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private int _ids;

    public CastCommandTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()),
            new RoomDefinition(Temple, "Temple", "Incense.", new List<ExitDefinition>(), RoomFlags.Lawful),
            new RoomDefinition(Pit, "Pit", "Blood.", new List<ExitDefinition>(), RoomFlags.PkOk),
            new RoomDefinition(DeadZone, "Dead zone", "Silence.", new List<ExitDefinition>(), RoomFlags.NoMagic)
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    [Theory]
    [InlineData("cast 'magic missile' guard")]
    [InlineData("c 'Magic Missile' guard")]
    [InlineData("ca 'mag' guard")]
    [InlineData("cast 32 guard")]
    public async Task Cast_ADamageSpell_HurtsTheGuard_AndStartsTheFight(string line)
    {
        var game = Game();
        var caster = Caster(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(caster, line);

        Assert.Equal(new[] { "Your magic missile hits a guard! [24]" }, caster.Lines());
        Assert.Equal(
            new[] { Heard("magic missile"), "Caster casts magic missile at a guard! [24]" }, onlooker.Lines());
        Assert.Equal(guard.MaxHitPoints - 24, guard.HitPoints);
        Assert.Same(guard, caster.Context.Player.Fighting);
        Assert.Same(caster.Context.Player, guard.Fighting);
        AssertPaidFor(caster, new SpellId(32));
    }

    [Fact]
    public async Task Cast_ADamageSpell_AtNobody_HitsTheOpponent()
    {
        var game = Game();
        var caster = Caster(game);
        var guard = Mob("guard");
        var orc = Mob("orc");
        Fight(caster, guard);

        await game.Type(caster, "cast 'magic missile'");

        Assert.Equal(new[] { "Your magic missile hits a guard! [24]" }, caster.Lines());
        Assert.Null(orc.Fighting);
    }

    [Fact]
    public async Task Cast_ADamageSpell_AtNobody_OutsideAFight_AsksWhom()
    {
        var game = Game();
        var caster = Caster(game);
        Mob("guard");

        await game.Type(caster, "cast 'magic missile'");

        Assert.Equal(new[] { "Who should the spell be cast upon?" }, caster.Lines());
        AssertNothingSpent(caster);
    }

    /// <summary>A typo doesn't hit the opponent instead, as it does for kick.</summary>
    [Fact]
    public async Task Cast_AtSomeoneWhoIsNotHere_LeavesTheOpponentAlone()
    {
        var game = Game();
        var caster = Caster(game);
        var guard = Mob("guard");
        Fight(caster, guard);

        await game.Type(caster, "cast 'magic missile' nobody");

        Assert.Equal(new[] { "Nobody here by that name." }, caster.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        AssertNothingSpent(caster);
    }

    [Theory]
    [InlineData(Temple, "guard", Lawful)]
    [InlineData(Yard, "rival", "Player killing is not allowed.")]
    [InlineData(Yard, "caster", "Aren't we funny today...")]
    [InlineData(Pit, "caster", "Aren't we funny today...")]
    public async Task Cast_ADamageSpell_AgainstTheRules_IsRefused_AndCostsNothing(int room, string victim, string why)
    {
        var game = Game();
        var caster = Caster(game, room);
        caster.Context.Player.SetSpell(new SpellId(32), 1); // would almost surely improve
        var rival = Player(game, "Rival", room);
        var guard = Mob("guard", room);

        await game.Type(caster, $"cast 'magic missile' {victim}");

        Assert.Equal(new[] { why }, caster.Lines());
        Assert.Empty(rival.Lines());
        foreach (var character in new ICombatant[] { caster.Context.Player, rival.Context.Player, guard })
        {
            Assert.Equal(character.MaxHitPoints, character.HitPoints);
            Assert.Null(character.Fighting);
        }

        AssertNothingSpent(caster);
        Assert.Equal(1, caster.Context.Player.GetSpell(new SpellId(32)));
    }

    [Fact]
    public async Task Cast_AtAnOpponentWhoHasLeft_IsRefused()
    {
        var game = Game();
        var caster = Caster(game, Pit);
        var rival = Player(game, "Rival", Pit);
        caster.Context.Player.Fighting = rival.Context.Player;
        _world.Population.Move(rival.Context.Player, Yard);

        await game.Type(caster, "cast 'magic missile'");

        Assert.Equal(new[] { "They aren't here." }, caster.Lines());
        Assert.Equal(100, rival.Context.Player.HitPoints);
        AssertNothingSpent(caster);
    }

    /// <summary>
    /// A harmful spell that does no damage takes an attack, and lands without a fight. No spell of the game is one, so
    /// the content here has a curse made of an effect only the tests have (<see cref="CurseEffect"/>).
    /// </summary>
    [Fact]
    public async Task AHarmfulSpellThatDoesNoDamage_LandsWithoutAFight()
    {
        var game = Game(WithCurse(), effects: catalog => catalog.Add(new CurseEffect(), new CurseHandler()));
        var caster = Caster(game);
        caster.Context.Player.SetSpell(new SpellId(998), 100);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(caster, "cast 'curse' guard");

        Assert.Equal(new[] { "You cast curse on a guard." }, caster.Lines());
        Assert.Equal("A guard looks cursed.", onlooker.Lines()[^1]);
        var curse = Assert.Single(guard.Affects);
        Assert.Equal([("hitroll", -10)], TestAffects.Bonuses(curse));
        Assert.Equal(AffectOrigin.Cast(new SpellId(998)), curse.Origin);
        Assert.Null(caster.Context.Player.Fighting);
        Assert.Null(guard.Fighting);
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        AssertPaidFor(caster, new SpellId(32)); // it is a copy of magic missile
    }

    [Fact]
    public async Task AHarmfulSpellThatDoesNoDamage_InALawfulRoom_IsRefused()
    {
        var game = Game(WithCurse(), effects: catalog => catalog.Add(new CurseEffect(), new CurseHandler()));
        var caster = Caster(game, Temple);
        caster.Context.Player.SetSpell(new SpellId(998), 100);
        var guard = Mob("guard", Temple);

        await game.Type(caster, "cast 'curse' guard");

        Assert.Equal(new[] { Lawful }, caster.Lines());
        Assert.Empty(guard.Affects);
        AssertNothingSpent(caster);
    }

    /// <summary>The content's spells and 998, curse: magic missile with the tests' curse for its effect.</summary>
    private static Dictionary<int, SpellMetadata> WithCurse()
    {
        var spells = Spells();
        spells[998] = spells[32] with
        {
            Id = 998, Name = "curse",
            Effects = [new SpellEffect("test-curse",
                [KeyValuePair.Create("penalty", JsonSerializer.SerializeToElement("return level"))], "effects[0]")]
        };
        return spells;
    }

    /// <summary>Cure light heals 1d8 + 1 + level/16: 2 with these dice.</summary>
    [Theory]
    [InlineData("cast 'cure light'", Yard)]
    [InlineData("cast 16 caster", Temple)]
    public async Task Cast_AHealingSpell_OnYourself_Heals(string line, int room)
    {
        var game = Game();
        var caster = Caster(game, room);
        var onlooker = Player(game, "Onlooker", room);
        caster.Context.Player.HitPoints = 50;

        await game.Type(caster, line);

        Assert.Equal(new[] { "You cast cure light and heal yourself for 2 hit points." }, caster.Lines());
        Assert.Equal(new[] { Heard("cure light"), "Caster casts cure light on himself." }, onlooker.Lines());
        Assert.Equal(52, caster.Context.Player.HitPoints);
        AssertPaidFor(caster, new SpellId(16));
    }

    [Theory]
    [InlineData(Yard, 50, 2)]
    [InlineData(Temple, 99, 1)]
    public async Task Cast_AHealingSpell_OnAPlayer_HealsThem_UpToTheirMaximum(int room, int hitPoints, int healed)
    {
        var game = Game();
        var caster = Caster(game, room);
        var rival = Player(game, "Rival", room);
        var onlooker = Player(game, "Onlooker", room);
        rival.Context.Player.HitPoints = (short)hitPoints;

        await game.Type(caster, "cast 'cure light' rival");

        Assert.Equal(
            new[] { $"You cast cure light on Rival, healing them for {healed} hit points." }, caster.Lines());
        Assert.Equal(
            new[] { Heard("cure light"), $"Caster casts cure light on you, healing you for {healed} hit points." },
            rival.Lines());
        Assert.Equal(new[] { Heard("cure light"), "Caster casts cure light on Rival." }, onlooker.Lines());
        Assert.Equal(hitPoints + healed, rival.Context.Player.HitPoints);
        Assert.Null(caster.Context.Player.Fighting);
    }

    [Theory]
    [InlineData(100, 50, 2)]
    [InlineData(100, 99, 1)]
    [InlineData(50_000, short.MaxValue, 0)] // more than hit points can count to
    public async Task Cast_AHealingSpell_OnAMob_HealsIt_UpToItsMaximum(int maximum, int hitPoints, int healed)
    {
        var game = Game();
        var caster = Caster(game, Temple);
        var onlooker = Player(game, "Onlooker", Temple);
        var guard = Mob("guard", Temple, maximum);
        guard.HitPoints = (short)hitPoints;

        await game.Type(caster, "cast 'cure light' guard");

        Assert.Equal(
            new[] { $"You cast cure light on a guard, healing them for {healed} hit points." }, caster.Lines());
        Assert.Equal(new[] { Heard("cure light"), "Caster casts cure light on a guard." }, onlooker.Lines());
        Assert.Equal(hitPoints + healed, guard.HitPoints);
        AssertPaidFor(caster, new SpellId(16));
    }

    [Theory]
    [InlineData(Yard)]
    [InlineData(Temple)]
    public async Task Cast_AProtectiveSpell_OnYourself_AndOnAnother(int room)
    {
        var game = Game();
        var caster = Caster(game, room);
        var rival = Player(game, "Rival", room);
        var onlooker = Player(game, "Onlooker", room);

        await game.Type(caster, "cast 'armor'");
        Assert.Equal(new[] { "You feel someone protecting you." }, caster.Lines());
        AssertPaidFor(caster, new SpellId(1));

        caster.Context.Player.WaitState = 0;
        await game.Type(caster, "cast 'armor' rival");
        Assert.Equal(new[] { "You cast armor on Rival." }, caster.Lines());
        Assert.Equal(new[] { Heard("armor"), Heard("armor"), "You feel someone protecting you." }, rival.Lines());

        Assert.Equal(new[] { Heard("armor"), Heard("armor") }, onlooker.Lines());
        Assert.Equal(TestAffects.ArmorSource, Assert.Single(caster.Context.Player.Affects).Source);
        Assert.Equal(TestAffects.ArmorSource, Assert.Single(rival.Context.Player.Affects).Source);
    }

    [Theory]
    [InlineData("guard", "a young guard")] // the last to arrive comes first
    [InlineData("2.guard", "a guard")]
    [InlineData("riv", "Rival")]
    public async Task Cast_FindsAWholeWordOfAMobsName_OrTheStartOfAPlayers(string typed, string found)
    {
        var game = Game();
        var caster = Caster(game, Pit);
        Player(game, "Rival", Pit);
        Mob("guard", Pit);
        Mob("young guard", Pit);

        await game.Type(caster, $"cast 'magic missile' {typed}");

        Assert.Equal(new[] { $"Your magic missile hits {found}! [24]" }, caster.Lines());
    }

    [Fact]
    public async Task Cast_AtPartOfAMobsName_FindsNobody()
    {
        var game = Game();
        var caster = Caster(game);
        Mob("guard");

        await game.Type(caster, "cast 'magic missile' gua");

        Assert.Equal(new[] { "Nobody here by that name." }, caster.Lines());
    }

    /// <summary>Nothing makes a mob cast yet, but the magic works for any character.</summary>
    [Fact]
    public void Cast_ByAMob_HurtsThePlayer()
    {
        var game = Game();
        var rival = Player(game, "Rival");
        var guard = Mob("guard", level: 5);

        game.Run<CastCommand>(guard, "'magic missile' rival");

        Assert.Equal(
            new[] { "A guard mumbles the formula, 'waouq wuggurz'", "A guard casts magic missile at you! [14]" },
            rival.Lines());
        Assert.Same(guard, rival.Context.Player.Fighting);
    }

    /// <summary>Cure light heals 1d8 + 1 + level/16, at the mob's own level: 3 at level 16.</summary>
    [Fact]
    public void Cast_AHealingSpell_ByAMob_HealsAtItsLevel()
    {
        var game = Game();
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard", level: 16);
        guard.HitPoints = 50;

        game.Run<CastCommand>(guard, "'cure light'");

        Assert.Equal(["A guard mumbles the formula, 'judicandus dies'", "A guard casts cure light on itself."], onlooker.Lines());
        Assert.Equal(53, guard.HitPoints);
    }

    /// <summary>Knowing it at 100 isn't enough when the roll is 101.</summary>
    [Theory]
    [InlineData(50, 51)]
    [InlineData(1, 2)] // would almost surely improve
    [InlineData(100, 101)]
    public async Task Cast_RollingAboveWhatYouKnow_LosesConcentration_ForHalfTheMana(int known, int roll)
    {
        var game = Game(roll: roll);
        var caster = Caster(game, Pit);
        var rival = Player(game, "Rival", Pit);
        Know(caster, "magic missile", known);

        await game.Type(caster, "cast 'magic missile' rival");

        Assert.Equal(new[] { "You lost your concentration!" }, caster.Lines());
        Assert.Equal(new[] { "Caster recites the formula, 'magic missile'" }, rival.Lines());
        Assert.Equal(100, rival.Context.Player.HitPoints);
        Assert.Null(caster.Context.Player.Fighting);
        Assert.Null(rival.Context.Player.Fighting);
        Assert.Equal(97, caster.Context.Player.Mana);
        Assert.Equal(1, caster.Context.Player.WaitState);
        Assert.Equal(known, caster.Context.Player.GetSpell(new SpellId(32)));
    }

    [Fact]
    public async Task Cast_RollingExactlyWhatYouKnow_Works()
    {
        var game = Game(roll: 50);
        var caster = Caster(game);
        var guard = Mob("guard");
        Know(caster, "magic missile", 50);

        await game.Type(caster, "cast 'magic missile' guard");

        Assert.Same(caster.Context.Player, guard.Fighting);
    }

    /// <summary>Half of 25 is 12.</summary>
    [Fact]
    public async Task Cast_AHealingSpell_LosingConcentration_HealsNobody_AndRoundsTheManaDown()
    {
        var game = Game(roll: 51);
        var caster = Caster(game);
        caster.Context.Player.HitPoints = 50;
        Know(caster, "cure critic", 50);

        await game.Type(caster, "cast 'cure critic'");

        Assert.Equal(new[] { "You lost your concentration!" }, caster.Lines());
        Assert.Equal(50, caster.Context.Player.HitPoints);
        Assert.Equal(100 - 12, caster.Context.Player.Mana);
        Assert.Equal(1, caster.Context.Player.WaitState);
    }

    /// <summary>Every die shows 2, so a single roll from the lowest to the highest sum would give another number.</summary>
    [Theory]
    [InlineData("magic missile", 1, 10, 6)]
    [InlineData("magic missile", 15, 38, 6)]
    [InlineData("magic missile", 100, 38, 6)]
    [InlineData("burning hands", 1, 9, 12)]
    [InlineData("burning hands", 100, 9, 12)]
    [InlineData("lightning bolt", 3, 0, 22)]
    [InlineData("lightning bolt", 4, 8, 22)]
    [InlineData("lightning bolt", 59, 112, 22)]
    [InlineData("lightning bolt", 60, 120, 22)]
    [InlineData("lightning bolt", 100, 120, 22)]
    public async Task Cast_ADamageSpell_DoesLegacysDamage_AndStartsTheFight(string spell, int level, int damage, int mana)
    {
        var game = Game(roll: 2);
        var caster = Caster(game);
        caster.Context.Player.Level = (byte)level;
        Know(caster, spell, 100);
        var guard = Mob("guard", hitPoints: 1000);

        await game.Type(caster, $"cast '{spell}' guard");

        Assert.Equal(new[] { $"Your {spell} hits a guard! [{damage}]" }, caster.Lines());
        Assert.Equal(1000 - damage, guard.HitPoints);
        Assert.Same(guard, caster.Context.Player.Fighting);
        Assert.Same(caster.Context.Player, guard.Fighting);
        Assert.Equal(100 - mana, caster.Context.Player.Mana);
        Assert.Equal(1, caster.Context.Player.WaitState);
    }

    [Theory]
    [InlineData("cure light", 1, 3, 8)]
    [InlineData("cure light", 15, 3, 8)]
    [InlineData("cure light", 16, 4, 8)]
    [InlineData("cure light", 100, 9, 8)]
    [InlineData("cure critic", 1, 9, 25)]
    [InlineData("cure critic", 100, 9, 25)]
    public async Task Cast_AHealingSpell_HealsAsMuchAsLegacy(string spell, int level, int healed, int mana)
    {
        var game = Game(roll: 2);
        var caster = Caster(game);
        caster.Context.Player.Level = (byte)level;
        caster.Context.Player.HitPoints = 50;
        Know(caster, spell, 100);

        await game.Type(caster, $"cast '{spell}'");

        Assert.Equal(50 + healed, caster.Context.Player.HitPoints);
        Assert.Equal(100 - mana, caster.Context.Player.Mana);
        Assert.Equal(1, caster.Context.Player.WaitState);
    }

    [Theory]
    [InlineData("armor", 1, "armor_class", -20, 24, 12)]
    [InlineData("armor", 100, "armor_class", -20, 24, 12)]
    [InlineData("bless", 1, "hitroll", 2, 6, 8)]
    [InlineData("bless", 100, "hitroll", 2, 6, 8)]
    public async Task Cast_AProtectiveSpell_LastsAsLongAsLegacy(
        string spell, int level, string stat, int modifier, int hours, int mana)
    {
        var game = Game();
        var caster = Caster(game);
        caster.Context.Player.Level = (byte)level;
        Know(caster, spell, 100);

        await game.Type(caster, $"cast '{spell}'");

        var affect = Assert.Single(caster.Context.Player.Affects); // bless's save comes second: ResistanceTests
        Assert.Equal((stat, modifier, hours), (TestAffects.Bonuses(affect)[0].Stat, TestAffects.Bonuses(affect)[0].Amount, affect.DurationHours));
        Assert.Equal(100 - mana, caster.Context.Player.Mana);
        Assert.Equal(1, caster.Context.Player.WaitState);
    }

    /// <summary>The position comes first, whether or not you know the spell.</summary>
    [Theory]
    [InlineData(Position.Stunned, "It seems like you're in a pretty bad shape!")]
    [InlineData(Position.Sleeping, "You dream about great magical powers.")]
    [InlineData(Position.Resting, "You can't concentrate enough while resting.")]
    [InlineData(Position.Sitting, "You can't do this sitting!")]
    public async Task Cast_WhenNotOnYourFeet_SaysWhyNot(Position position, string why)
    {
        var game = Game();
        var caster = Caster(game);
        var guard = Mob("guard");
        caster.Context.Player.Position = position;

        await game.Type(caster, "cast 'magic missile' guard");
        await game.Type(caster, "cast 'bless'");

        Assert.Equal(new[] { why, why }, caster.Lines());
        Assert.Null(guard.Fighting);
        AssertNothingSpent(caster);
    }

    [Theory]
    [InlineData("armor")]
    [InlineData("bless")]
    public async Task Cast_AProtectiveSpell_InAFight_IsImpossible(string spell)
    {
        var game = Game();
        var caster = Caster(game);
        Know(caster, spell, 100);
        Fight(caster, Mob("guard"));

        await game.Type(caster, $"cast '{spell}'");

        Assert.Equal(new[] { "Impossible!  You can't concentrate enough!" }, caster.Lines());
        Assert.Empty(caster.Context.Player.Affects);
        AssertNothingSpent(caster);
    }

    [Theory]
    [InlineData("magic missile")]
    [InlineData("burning hands")]
    [InlineData("lightning bolt")]
    [InlineData("cure light")]
    [InlineData("cure critic")]
    public async Task Cast_TheOtherSpells_WorkInAFight(string spell)
    {
        var game = Game();
        var caster = Caster(game);
        Know(caster, spell, 100);
        Fight(caster, Mob("guard"));

        await game.Type(caster, $"cast '{spell}'");

        Assert.NotEqual(100, caster.Context.Player.Mana);
    }

    [Theory]
    [InlineData(5, "You can't summon enough energy to cast the spell.", 5)]
    [InlineData(6, "Your magic missile hits a guard! [24]", 0)]
    public async Task Cast_TakesEnoughMana(int mana, string told, int left)
    {
        var game = Game();
        var caster = Caster(game);
        Mob("guard");
        caster.Context.Player.Mana = (short)mana;

        await game.Type(caster, "cast 'magic missile' guard");

        Assert.Equal(new[] { told }, caster.Lines());
        Assert.Equal(left, caster.Context.Player.Mana);
    }

    [Fact]
    public async Task Cast_BelowTheLevelToLearnIt_WorksIfYouKnowIt()
    {
        var game = Game();
        var caster = Caster(game);
        caster.Context.Player.Level = 1;
        Know(caster, "lightning bolt", 100);
        var guard = Mob("guard");

        await game.Type(caster, "cast 'lightning bolt' guard");

        Assert.Same(guard, caster.Context.Player.Fighting);
    }

    [Theory]
    [InlineData("cast 'magic missile' guard")]
    [InlineData("cast 'cure light'")]
    [InlineData("cast 'armor' guard")]
    public async Task Cast_InARoomWithoutMagic_Fizzles_AndCostsNoMana(string line)
    {
        var game = Game();
        var caster = Caster(game, DeadZone);
        var onlooker = Player(game, "Onlooker", DeadZone);
        var guard = Mob("guard", DeadZone);
        caster.Context.Player.HitPoints = 50;

        await game.Type(caster, line);

        Assert.Equal(new[] { "Your magic fizzles out and dies." }, caster.Lines());
        Assert.Equal(new[] { Heard(line.Split('\'')[1]), "Caster's magic fizzles out and dies." }, onlooker.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Null(guard.Fighting);
        Assert.Empty(guard.Affects);
        Assert.Equal(50, caster.Context.Player.HitPoints);
        Assert.Equal(100, caster.Context.Player.Mana);
        Assert.Equal(1, caster.Context.Player.WaitState);
    }

    /// <summary>The concentration comes before the room.</summary>
    [Fact]
    public async Task Cast_InARoomWithoutMagic_CanStillLoseConcentration()
    {
        var game = Game(roll: 101);
        var caster = Caster(game, DeadZone);

        await game.Type(caster, "cast 'cure light'");

        Assert.Equal(new[] { "You lost your concentration!" }, caster.Lines());
        Assert.Equal(96, caster.Context.Player.Mana);
    }

    /// <summary>Cure light comes after cure critic, so "cure" is critic.</summary>
    [Fact]
    public async Task Cast_BySeveralNamesThatFit_TakesTheLowestNumber()
    {
        var game = Game();
        var caster = Caster(game);
        Know(caster, "cure critic", 100);
        caster.Context.Player.HitPoints = 50;

        await game.Type(caster, "cast 'cure'");

        Assert.Equal(new[] { "You cast cure critic and heal yourself for 6 hit points." }, caster.Lines());
    }

    [Theory]
    [InlineData(1, "armor")]
    [InlineData(3, "bless")]
    [InlineData(5, "burning hands")]
    [InlineData(15, "cure critic")]
    [InlineData(16, "cure light")]
    [InlineData(30, "lightning bolt")]
    [InlineData(32, "magic missile")]
    public void ASpell_HasLegacysNumber(int number, string name) => Assert.Equal(name, Spells()[number].Name);

    [Fact]
    public async Task SetSpell_TakesTheSameNamesAndNumbers_AndListsWhatThereIs()
    {
        const string list = "Available spells: armor (1), bless (3), burning hands (5), cure critic (15), " +
                            "cure light (16), lightning bolt (30), magic missile (32), mind jab (79), gravity focus (90)";
        var player = Player(Game(), "Admin");
        var setSpell = SetSpell(Spells());

        async Task<List<string>> Set(string? argument)
        {
            await setSpell.HandleAsync(
                new CommandRequest("setspell", argument, null), player.Context, CancellationToken.None);
            return player.Lines().ToList();
        }

        Assert.Equal(new[] { "You set your 'magic missile' spell to 75%." }, await Set("'magic missile' 75"));
        Assert.Equal(new[] { "You set your 'magic missile' spell to 76%." }, await Set("mag 76"));
        Assert.Equal(new[] { "You set your 'magic missile' spell to 77%." }, await Set("32 77"));
        Assert.Equal(77, player.Context.Player.GetSpell(new SpellId(32)));
        Assert.Equal(new[] { "Unknown spell: mm", list }, await Set("mm 75"));
        Assert.Contains(list, await Set(null));
    }

    /// <summary>Spells are numbered from 1: a definition numbered 0 or below is left out, so nobody can know it.</summary>
    [Fact]
    public async Task ASpellNumberedBelow1InTheContent_IsLeftOut_AndNeverKnown()
    {
        var content = Directory.CreateTempSubdirectory("elitemud-spells-").FullName;
        try
        {
            // The content's spells, and two numbered below 1
            var tree = SpellTree.Shipped();
            tree.Add("nought.json", JsonNode.Parse("""{"version": 1, "id": 0, "slug": "nought", "status": "active", "name": "nought", "targetType": "Self"}""")!.AsObject());
            tree.Add("negative.json", JsonNode.Parse("""{"version": 1, "id": -3, "slug": "negative", "status": "active", "name": "negative", "targetType": "Self"}""")!.AsObject());
            tree.WriteTo(content);
            var log = new FakeLogger();

            var spells = ContentLoader.LoadSpells(content, log);

            Assert.Equal(Spells().Keys.Order(), spells.Keys.Order());
            Assert.Equal(
                [
                    "rules/spells/negative.json, id (spell -3 'negative'): is -3; spells are numbered from 1. Left out.",
                    "rules/spells/nought.json, id (spell 0 'nought'): is 0; spells are numbered from 1. Left out."
                ],
                log.Collector.GetSnapshot()
                    .Where(record => record.Level == LogLevel.Warning)
                    .Select(record => record.Message));

            var game = Game(spells.ToDictionary());
            var admin = Player(game, "Admin");
            var setSpell = SetSpell(spells.ToDictionary());
            foreach (var argument in new[] { "nought 50", "0 50", "negative 50", "-3 50" })
            {
                await setSpell.HandleAsync(
                    new CommandRequest("setspell", argument, null), admin.Context, CancellationToken.None);
            }

            foreach (var line in new[] { "cast 'nought'", "cast 0", "cast 'negative'" })
            {
                await game.Type(admin, line);
            }

            Assert.Empty(admin.Context.Player.GetAllSpells());
            AssertNothingSpent(admin);
        }
        finally
        {
            Directory.Delete(content, recursive: true);
        }
    }

    [Fact]
    public async Task Cast_Improves_WithPractice()
    {
        var game = Game();
        var caster = Caster(game);
        var player = caster.Context.Player;
        player.SetSpell(new SpellId(16), 1);

        // A 98% chance each time
        for (var attempt = 0; attempt < 20 && player.GetSpell(new SpellId(16)) == 1; attempt++)
        {
            player.Mana = player.MaxMana;
            player.WaitState = 0;
            await game.Type(caster, "cast 'cure light'");
        }

        Assert.Equal(2, player.GetSpell(new SpellId(16)));
        Assert.Equal("Your proficiency in cure light has improved!", caster.Lines()[^1]);
    }

    [Theory]
    [InlineData("cast", "Cast which what where?")]
    [InlineData("cast 'magic missile", Unquoted)]
    [InlineData("cast mm guard", Unquoted)]
    [InlineData("cast armor", Unquoted)]
    [InlineData("cast 'mm' guard", "Sim Sala Bim Bam Bom???")]
    [InlineData("cast '' guard", "Sim Sala Bim Bam Bom???")]
    [InlineData("cast 'missile' guard", "Sim Sala Bim Bam Bom???")]
    [InlineData("cast 2 guard", "Sim Sala Bim Bam Bom???")]
    [InlineData("cast 99999999999 guard", "Sim Sala Bim Bam Bom???")]
    [InlineData("cast 'bless'", "Sorry, you can't do that.")]
    public async Task Cast_WithoutASpellYouKnow_SaysSo(string line, string why)
    {
        var game = Game();
        var caster = Caster(game);
        Mob("guard");

        await game.Type(caster, line);

        Assert.Equal(new[] { why }, caster.Lines());
        AssertNothingSpent(caster);
    }

    /// <summary>Knowing a spell by its number doesn't make it a spell: the content has no spell 999.</summary>
    [Fact]
    public async Task Cast_ASpellTheContentDoesntDefine_IsUnknown_AndCostsNothing()
    {
        var game = Game();
        var caster = Caster(game);
        caster.Context.Player.SetSpell(new SpellId(999), 80);
        Mob("guard");

        await game.Type(caster, "cast 999 guard");

        Assert.Equal(new[] { "Sim Sala Bim Bam Bom???" }, caster.Lines());
        AssertNothingSpent(caster);
        Assert.Equal(80, caster.Context.Player.GetSpell(new SpellId(999)));
    }

    /// <summary>Cure light, called mend in the content: the same spell, by its new name and by its number.</summary>
    [Theory]
    [InlineData("cast 'mend'")]
    [InlineData("cast 16 caster")]
    public async Task Cast_ASpellRenamedInTheContent_IsTheSameSpell(string line)
    {
        var spells = Spells();
        spells[16] = spells[16] with { Name = "mend" };
        var game = Game(spells);
        var caster = Caster(game);
        caster.Context.Player.HitPoints = 50;

        await game.Type(caster, line);

        Assert.Equal(new[] { "You cast mend and heal yourself for 2 hit points." }, caster.Lines());
        Assert.Equal(52, caster.Context.Player.HitPoints);
        Assert.Equal(100, caster.Context.Player.GetSpell(new SpellId(16)));
        AssertPaidFor(caster, new SpellId(16));
    }

    private static Dictionary<int, SpellMetadata> Spells() =>
        ContentLoader.LoadSpells(Path.Combine(RealWorld.RepositoryRoot, "content")).ToDictionary();

    private static SetSpellCommandHandler SetSpell(Dictionary<int, SpellMetadata> spells)
    {
        var formulas = new FormulaEvaluator();
        return new SetSpellCommandHandler(new SpellRegistry(
            new SpellMetadataRegistry(spells),
            GameEffects.Catalog(formulas, new EffectiveStats(RulesContent.Empty), NoCombat.Here)));
    }

    private static void AssertPaidFor(TestConnection caster, SpellId spell)
    {
        var metadata = Spells()[spell.Value];
        Assert.Equal(caster.Context.Player.MaxMana - metadata.ManaCost, caster.Context.Player.Mana);
        Assert.Equal(metadata.WaitStateRounds, caster.Context.Player.WaitState);
    }

    private static void AssertNothingSpent(TestConnection caster)
    {
        Assert.Equal(caster.Context.Player.MaxMana, caster.Context.Player.Mana);
        Assert.Equal(0, caster.Context.Player.WaitState);
    }

    private static void Know(TestConnection caster, string spell, int proficiency) =>
        caster.Context.Player.SetSpell(
            new SpellId(Spells().Values.Single(known => known.Name == spell).Id), (byte)proficiency);

    /// <param name="roll">What every roll gives, or the nearest number it can</param>
    private TestGame Game(
        IReadOnlyDictionary<int, SpellMetadata>? spells = null, int roll = 1, Action<EffectCatalog>? effects = null)
    {
        var game = new TestGame(_world, new FixedRandom(roll), spells: spells, effects: effects);
        _disposables.Add(game);
        return game;
    }

    /// <summary>The magic words as another magic-user hears them, with every die showing 1.</summary>
    private static string Heard(string spell) => $"Caster mumbles the formula, '{spell}'";

    /// <summary>Knows three spells so well that they can't improve.</summary>
    private TestConnection Caster(TestGame game, int room = Yard)
    {
        var caster = Player(game, "Caster", room);
        foreach (var spell in new[] { new SpellId(32), new SpellId(16), new SpellId(1) })
        {
            caster.Context.Player.SetSpell(spell, 100);
        }

        return caster;
    }

    private TestConnection Player(TestGame game, string name, int room = Yard)
    {
        var connection = game.Connect(
            new PlayerState(++_ids, name, room, level: 10, "magic-user", "human", sex: 1)
            {
                MaxHitPoints = 100, HitPoints = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    /// <summary>Level 1 unless a test says otherwise, so it never saves against a spell (legacy level / 2).</summary>
    private MobInstance Mob(string name, int room = Yard, int hitPoints = 100, int level = 1)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, name == "orc" ? "an orc" : $"a {name}", "Someone is here.", "Desc", level, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, hitPoints, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, room);
        return mob;
    }

    private static void Fight(TestConnection player, MobInstance mob)
    {
        player.Context.Player.Fighting = mob;
        player.Context.Player.Position = Position.Fighting;
        mob.Fighting = player.Context.Player;
    }
}
