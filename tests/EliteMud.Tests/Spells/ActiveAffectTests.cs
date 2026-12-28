using EliteMud.Application.Affects;
using EliteMud.Application.Commands;
using EliteMud.Application.Effects;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Commands;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Spells;

/// <summary>
/// A timed affect is one source on its recipient with one timer, granting several typed bonuses
/// (docs/intents/23-active-affects.md): bless is one affect of +2 hitroll and +5 saving magic, armor one of −20 armor
/// class, for players and mobs alike.
/// </summary>
public sealed class ActiveAffectTests : IDisposable
{
    private const int Yard = 1;
    private const int Ring = 3050;

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly EffectiveStats _stats = new(RulesContent.Empty);
    private int _ids;

    public ActiveAffectTests()
    {
        var rooms = new[] { new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()) };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>
            {
                [Ring] = new(Ring, "ring", "a ring", "A ring lies here.", "", "Worn", ["Take", "Finger"], [], null,
                    [], 1, 1, [new StatModifier<Hitroll>(3)])
            },
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
        _game = new TestGame(_world, new FixedRandom(50)); // a caster who knows a spell at 50% or more never fails
        _disposables.Add(_game);
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    /// <summary>
    /// Scenario 1: bless on a player and on a mob is one affect each, with one timer and both bonuses. The player sees
    /// two bless lines in stat and both bonuses in affects, as before; the text of the cast is told once, to whom it
    /// was told before.
    /// </summary>
    [Fact]
    public async Task Bless_IsOneAffect_WithBothBonuses_OnAPlayerAndAMob()
    {
        var caster = Caster("Caster", "bless");
        var onlooker = Player("Onlooker");
        var guard = Guard();
        var (hitroll, saves) = (_stats.Read<Hitroll>(guard).Value, _stats.Read<SavingMagic>(guard).Value);

        await _game.Type(caster, "cast 'bless'");
        Assert.Equal(["You feel righteous."], caster.Lines());
        Assert.DoesNotContain(onlooker.Lines(), line => line.Contains("righteous"));
        caster.Context.Player.WaitState = 0;
        await _game.Type(caster, "cast 'bless' guard");
        Assert.Equal(["You cast bless on a guard."], caster.Lines());
        Assert.DoesNotContain(onlooker.Lines(), line => line.Contains("righteous"));

        foreach (var affect in new[] { Assert.Single(caster.Context.Player.Affects), Assert.Single(guard.Affects) })
        {
            Assert.Equal(TestAffects.BlessSource, affect.Source);
            Assert.Equal([("hitroll", 2), ("saving_magic", 5)], TestAffects.Bonuses(affect));
            Assert.Equal(6, affect.DurationHours);
        }

        Assert.Equal(hitroll + 2, _stats.Read<Hitroll>(guard).Value);
        Assert.Equal(saves + 5, _stats.Read<SavingMagic>(guard).Value);
        await _game.Type(caster, "stat");
        Assert.Equal(2, caster.Lines().Count(line => line == "Magic: (6 hours)    bless"));
        await _game.Type(caster, "affects");
        Assert.Equal(
            ["Affects:", "", "Spell: Bless", "  Modifies: Hit Roll by +2", "  Duration: 6 hours", "",
                "Spell: Bless", "  Modifies: Saving Throw vs Magic by +5", "  Duration: 6 hours"],
            caster.Lines());
    }

    /// <summary>
    /// Scenario 1: the order bless's bonuses are listed in changes nothing: the same bonuses, the same lifetime, the
    /// same text when it is cast, and one wear-off line when it ends.
    /// </summary>
    [Fact]
    public void Bless_WithItsBonusesTheOtherWayRound_IsTheSame()
    {
        var bless = _game.Service<SpellRegistry>().Find("bless")!;
        var reversed = new FixtureSpell(bless, new Definition(bless.Affect!) { Bonuses = [.. bless.Affect!.Bonuses.Reverse()] });
        var told = new List<string[]>();
        var players = new List<TestConnection>();
        foreach (var spell in new ISpellHandler[] { bless, reversed })
        {
            var player = Caster($"Caster{players.Count}", "bless");
            var result = _game.Service<SpellCasting>().Help(spell, player.Context.Player, player.Context.Player);
            told.Add(result.Messages.Select(message => $"{message.Target} {message.Template} {message.Text}").ToArray());
            players.Add(player);
        }

        players.ForEach(player => player.Lines());

        Assert.Equal(told[0], told[1]);
        var (first, second) = (players[0].Context.Player, players[1].Context.Player);
        Assert.Equal(TestAffects.Bonuses(Assert.Single(first.Affects)).Order(),
            TestAffects.Bonuses(Assert.Single(second.Affects)).Order());
        Assert.Equal(_stats.Read<Hitroll>(first).Value, _stats.Read<Hitroll>(second).Value);
        Assert.Equal(_stats.Read<SavingMagic>(first).Value, _stats.Read<SavingMagic>(second).Value);
        for (var tick = 0; tick < 7; tick++)
        {
            Assert.Equal(first.Affects.Count, second.Affects.Count);
            _game.Regenerate();
        }

        Assert.Empty(first.Affects);
        Assert.Empty(second.Affects);
        Assert.Equal(["You feel less righteous."], players[0].Lines());
        Assert.Equal(["You feel less righteous."], players[1].Lines());
    }

    /// <summary>
    /// Scenario 2: hitroll 1, a +3 ring, armor and bless make 6. Bless cast again by someone else is one bless again,
    /// its time renewed once for both bonuses, 4 to 5 (docs/intents/25-armor-and-bless.md), and armor is as it was.
    /// Without bless, 4; without the ring instead, 3.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BlessCastAgain_IsOneRenewedBless_AndArmorStays(bool removeBless)
    {
        var hero = Caster("Hero", "bless");
        Know(hero, "armor");
        var hero1 = hero.Context.Player;
        hero1.Hitroll = 1;
        hero1.Equip(_world.CreateObjectInstance(Ring)!, EquipmentSlot.FingerRight);
        await _game.Type(hero, "cast 'armor'");
        hero1.WaitState = 0;
        await _game.Type(hero, "cast 'bless'");
        _game.Regenerate();
        _game.Regenerate();
        Assert.Equal([22, 4], hero1.Affects.Select(affect => affect.DurationHours));
        Assert.Equal(6, _stats.Read<Hitroll>(hero1).Value);

        var friend = Caster("Friend", "bless");
        await _game.Type(friend, "cast 'bless' hero");

        Assert.Equal([TestAffects.ArmorSource, TestAffects.BlessSource], hero1.Affects.Select(affect => affect.Source));
        Assert.Equal([22, 5], hero1.Affects.Select(affect => affect.DurationHours));
        AssertHitroll(hero1, gear: 3, affects: 2, value: 6);

        if (removeBless)
        {
            Assert.True(hero1.RemoveAffect(TestAffects.BlessSource));
            AssertHitroll(hero1, gear: 3, affects: 0, value: 4);
        }
        else
        {
            hero1.Unequip(EquipmentSlot.FingerRight);
            AssertHitroll(hero1, gear: 0, affects: 2, value: 3);
        }

        Assert.Equal(1, hero1.Hitroll);
        Assert.Equal(-20, _stats.Breakdown<ArmorClass>(hero1).Affects);
    }

    /// <summary>
    /// Scenario 3: at 1 hour left a tick leaves 0, with both bonuses; the next takes both off, before regeneration, and
    /// tells the player once; a mob's goes without a word. Nothing more at the tick after.
    /// </summary>
    [Fact]
    public void ABlessAt1Hour_LastsOneMoreTick_ThenEndsOnce()
    {
        var player = Player("Hero");
        var onlooker = Player("Onlooker");
        var guard = Guard();
        player.Context.Player.AddAffect(TestAffects.Bless(hours: 1));
        guard.AddAffect(TestAffects.Bless(hours: 1));

        _game.Regenerate();

        Assert.Equal(0, Assert.Single(player.Context.Player.Affects).DurationHours);
        Assert.Equal(2, _stats.Read<Hitroll>(player.Context.Player).Value);
        Assert.Equal(5, _stats.Read<SavingMagic>(player.Context.Player).Value);
        Assert.Empty(player.Lines());

        _game.Regenerate();

        Assert.Empty(player.Context.Player.Affects);
        Assert.Empty(guard.Affects);
        Assert.Equal(0, _stats.Read<Hitroll>(player.Context.Player).Value);
        Assert.Equal(["You feel less righteous."], player.Lines());
        Assert.Empty(onlooker.Lines());

        _game.Regenerate();

        Assert.Empty(player.Lines());
    }

    /// <summary>
    /// Scenario 7: an affect from a source of a kind the game doesn't have, made only in this test, gives damroll
    /// through the same casting, stat reading, breakdown, affects display, tick and save as bless, beside a worn item.
    /// </summary>
    [Fact]
    public void AnAffectOfAnyKind_GoesTheWholeWay_WithoutASpellOfItsOwn()
    {
        var bless = _game.Service<SpellRegistry>().Find("bless")!;
        var ward = new Definition(bless.Affect!)
        {
            Source = new AffectSource("ward", 1), Name = "Ward", Bonuses = [AffectBonus.Of<Damroll>(_ => 3)],
            ToCharMessage = "You feel warded.", WearOffMessage = "Your ward fades."
        };
        var player = Caster("Hero", "bless");
        var hero = player.Context.Player;
        hero.Equip(new ObjectInstance(1, _world.CreateObjectInstance(Ring)!.Definition with
        {
            Modifiers = [new StatModifier<Damroll>(2)]
        }), EquipmentSlot.FingerLeft);

        var result = _game.Service<SpellCasting>().Help(new FixtureSpell(bless, ward), hero, hero);

        Assert.Equal("You feel warded.", Assert.Single(result.Messages).Template);
        var affect = Assert.Single(hero.Affects);
        var damroll = _stats.Breakdown<Damroll>(hero);
        Assert.Equal(5, damroll.Value);
        Assert.Equal(5, _stats.Read<Damroll>(hero).Value);
        Assert.Equal((2, 3), (damroll.Gear, damroll.Affects));
        Assert.Equal(ward.Source, Assert.IsType<ActiveAffect>(
            Assert.Single(damroll.Modifiers, modifier => modifier.Source is ActiveAffect).Source).Affect.Source);
        Assert.Contains("Spell: Ward\n  Modifies: Damage Roll by +3\n  Duration: 6 hours",
            TestCommand.Run(new AffectsCommand(), hero).Replace("#C", "").Replace("#N", "").Replace("#Y", "")
                .Replace("#B", ""));

        var character = new EliteMud.Data.Entities.Character { Name = "Hero", Race = "human", CharacterClass = "cleric", RoomId = Yard };
        EliteMud.Application.Session.CharacterMapper.UpdateCharacterFromPlayerState(character, hero);
        Assert.Equal("""{"Version":2,"Affects":[{"Source":{"Kind":"ward","Id":1},"Hours":6,"Level":10,"Origin":{"Kind":"cast","Id":3}}]}""",
            character.Affects);
        var loaded = EliteMud.Application.Session.CharacterMapper.ToPlayerState(character, _world,
            new AffectDefinitions([ward]), Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        Assert.Equal(3, _stats.Breakdown<Damroll>(loaded).Affects);

        for (var tick = 0; tick < 7; tick++)
        {
            _game.Regenerate();
        }

        Assert.Empty(hero.Affects);
        Assert.Equal(2, _stats.Read<Damroll>(hero).Value);
        Assert.Equal(["Your ward fades."], player.Lines());
    }

    private void AssertHitroll(PlayerState player, int gear, int affects, int value)
    {
        var hitroll = _stats.Breakdown<Hitroll>(player);
        Assert.Equal((1, gear, affects, value), (hitroll.Base, hitroll.Gear, hitroll.Affects, hitroll.Value));
        Assert.Equal(value, _stats.Read<Hitroll>(player).Value);
    }

    private TestConnection Caster(string name, string spell)
    {
        var caster = Player(name);
        Know(caster, spell);
        return caster;
    }

    private static void Know(TestConnection caster, string spell) =>
        caster.Context.Player.SetSpell(spell == "armor" ? new SpellId(1) : new SpellId(3), 100);

    private TestConnection Player(string name)
    {
        var connection = _game.Connect(
            new PlayerState(++_ids, name, Yard, level: 10, "cleric", "human", sex: Sex.Male)
            {
                MaxHitPoints = 100, HitPoints = 100, Mana = 100, MaxMana = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Guard()
    {
        var guard = new MobInstance(++_ids, new MobDefinition(
            100, "guard", "a guard", "Someone is here.", "Desc", 1, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, new List<MobAttack>(), null));
        _world.Population.Enter(guard, Yard);
        return guard;
    }

    /// <summary>An affect definition made for a test, from another one.</summary>
    internal sealed record Definition(IAffectDefinition Of) : IAffectDefinition
    {
        public AffectSource Source { get; init; } = Of.Source;
        public string Name { get; init; } = Of.Name;
        public string? ToCharMessage { get; init; } = Of.ToCharMessage;
        public string? ToRoomMessage { get; init; } = Of.ToRoomMessage;
        public string? WearOffMessage { get; init; } = Of.WearOffMessage;
        public IReadOnlyList<AffectBonus> Bonuses { get; init; } = Of.Bonuses;
        public Func<int, int> Lasts { get; init; } = Of.Duration;
        public int Duration(int level) => Lasts(level);
    }

    /// <summary>A spell cast like another, that gives the affect of a test.</summary>
    internal sealed class FixtureSpell(ISpellHandler like, IAffectDefinition affect) : ISpellHandler
    {
        public SpellId Id => like.Id;
        public SpellMetadata Metadata => like.Metadata;
        public IBoundEffect Effect { get; } = new Gives(affect);
    }

    /// <summary>An effect that gives the affect of a test, and nothing else.</summary>
    private sealed class Gives(IAffectDefinition affect) : IBoundEffect<FriendlyUse>
    {
        public IAffectDefinition Affect => affect;
        public IEnumerable<FormulaSlot> FormulaSlots => [];

        public PreparedEffect Prepare(FriendlyUse use) => new(() =>
        {
            use.Target.AddAffect(affect.Give(use.Level, use.Origin));
            return new EffectOutcome<IAffectDefinition>(
                affect, [new SkillMessage(SkillMessageTarget.Actor, affect.ToCharMessage!, use.Target, affect.Name.ToLowerInvariant())]);
        });
    }
}
