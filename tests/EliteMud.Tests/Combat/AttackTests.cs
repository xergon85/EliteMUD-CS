using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>You can't attack without an <see cref="Attack"/>, and you only get one if every rule allows it.</summary>
public sealed class AttackTests
{
    private const int Yard = 1;
    private const int Temple = 2;

    private readonly WorldState _world = new(
        new WorldDefinition(new Dictionary<int, RoomDefinition>
        {
            [Yard] = new(Yard, "Yard", "Gravel.", new List<ExitDefinition>()),
            [Temple] = new(Temple, "Temple", "Incense.", new List<ExitDefinition>(), RoomFlags.Lawful)
        }),
        new Dictionary<int, MobDefinition>(),
        new Dictionary<int, ObjectDefinition>(),
        new Dictionary<int, List<MobInstance>> { [Yard] = new(), [Temple] = new() },
        new Dictionary<int, List<ObjectInstance>> { [Yard] = new(), [Temple] = new() },
        new List<ZoneDefinition>());

    /// <summary>A rule is added in one place, and no skill has to know about it.</summary>
    [Theory]
    [InlineData("bash guard")]
    [InlineData("kick guard")]
    [InlineData("kill guard")]
    [InlineData("backstab guard")]
    [InlineData("cast 'magic missile' guard")]
    public async Task ANewRule_StopsEverySkill(string line)
    {
        var rules = new AttackRules([.. AttackRules.Standard(_world).InOrder, new NotOnASunday()]);
        using var game = new TestGame(_world, new FixedRandom(1), rules);
        using var connection = game.Connect(Player(1, "Attacker", Yard));
        var attacker = connection.Context.Player;
        attacker.SetSkill(new SkillId(324), 100);
        attacker.SetSkill(new SkillId(323), 100);
        attacker.SetSkill(new SkillId(315), 100);
        attacker.SetSpell(new SpellId(32), 100);
        attacker.Equip(Shield(), EquipmentSlot.Shield);
        attacker.Equip(Dagger(), EquipmentSlot.Wield);
        var guard = Guard(Yard);

        await game.Type(connection, line);

        Assert.Equal(new[] { "Not on a Sunday." }, connection.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Equal(Position.Standing, guard.Position);
        Assert.Null(guard.Fighting);
        Assert.Null(attacker.Fighting);
        Assert.Equal(0, attacker.WaitState);
        Assert.Equal(attacker.MaxMana, attacker.Mana);
    }

    [Fact]
    public void TheFirstRuleThatRefuses_GivesTheAnswer()
    {
        var attacker = Player(1, "Attacker", Temple);
        var rival = Player(2, "Rival", Temple);
        var gone = Player(3, "Gone", Yard);
        foreach (var player in new[] { attacker, rival, gone })
        {
            _world.Population.Enter(player, player.RoomId);
        }

        Assert.Equal("Aren't we funny today...", WhyNot(attacker, attacker));
        Assert.Equal("They aren't here.", WhyNot(attacker, gone));
        Assert.Equal("No.  You can't bring yourself to hurt someone here, in this place.", WhyNot(attacker, rival));
    }

    [Fact]
    public void AnAllowedAttack_AddressesEachLine()
    {
        var attacker = Player(1, "Attacker", Yard);
        _world.Population.Enter(attacker, Yard);
        var guard = Guard(Yard);

        var attempt = Attack.Start(attacker, guard, AttackRules.Standard(_world), Sight.Standard);

        var messages = Assert.IsType<AttackAttempt.Allowed>(attempt).Attack.Messages("to me", "to you", "to them");
        Assert.Equal(new[] { "Actor: to me", "Victim: to you", "Others: to them" },
            messages.Select(message => $"{message.Target}: {message.Template}"));
        Assert.All(messages, message => Assert.Same(guard, message.Victim));
    }

    private string WhyNot(ICombatant attacker, ICombatant victim) =>
        Assert.IsType<AttackAttempt.Refused>(
            Attack.Start(attacker, victim, AttackRules.Standard(_world), Sight.Standard)).Why;

    private static PlayerState Player(int id, string name, int room) =>
        new(id, name, room, level: 10, "warrior", "human", sex: Sex.Male) { MaxHitPoints = 100, HitPoints = 100 };

    private MobInstance Guard(int room)
    {
        var guard = new MobInstance(10, new MobDefinition(
            100, "guard", "a guard", "A guard is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 100, 0, new List<MobAttack>(), null));
        _world.Population.Enter(guard, room);
        return guard;
    }

    private static ObjectInstance Shield() => new(1, new ObjectDefinition(
        1, "shield", "a shield", "A shield is here.", "Desc", "Armor",
        new List<string> { "Take", "Shield" }, new List<string>(), null, new List<int>(), 1, 10,
        new List<IStatModifier>()));

    private static ObjectInstance Dagger() => new(2, new ObjectDefinition(
        2, "dagger", "a dagger", "A dagger is here.", "Desc", "Weapon",
        new List<string> { "Take", "Wield" }, new List<string>(),
        new ObjectDetails { Weapon = new ObjectWeapon(1, 4, DamageType.Stab, 10) }, new List<int>(), 1, 10,
        new List<IStatModifier>()));

    private sealed class NotOnASunday : IAttackRule
    {
        public string WhyNot(ICombatant attacker, ICombatant victim) => "Not on a Sunday.";
    }
}
