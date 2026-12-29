using System.Text.Json.Nodes;
using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Effects;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Spells;

/// <summary>
/// docs/intents/28-content-driven-damage.md: what a caller other than the cast command can and can't do with a hostile
/// effect, and what is left when something fails after the amount is worked out.
/// </summary>
public sealed class DamageUseTests : IDisposable
{
    private const int MindJab = 79;

    private readonly BuffFixture _fixture = new();
    private readonly List<TestGame> _games = [];

    public void Dispose()
    {
        _games.ForEach(game => game.Dispose());
        _fixture.Dispose();
    }

    // ===== Permission =====

    /// <summary>Casting with only a target what takes an attack, or with an attack what helps: refused, nothing spent.</summary>
    [Theory]
    [InlineData("mind jab", false, "mind jab can't be cast with a FriendlyUse. (Parameter 'spell')")]
    [InlineData("bless", true, "bless can't be cast with a HostileUse. (Parameter 'spell')")]
    public void ASpell_IsntCast_WithTheWrongUse(string name, bool hostile, string why)
    {
        var dice = new ScriptedDice();
        var game = _fixture.Game(random: dice);
        var hero = _fixture.Player(game, "Hero", 10, MindJab, 3);
        var guard = _fixture.Guard();
        var spell = game.Service<SpellRegistry>().Find(name)!;
        var casting = game.Service<SpellCasting>();
        dice.Forget();

        var error = Assert.Throws<ArgumentException>(() => hostile
            ? casting.Harm(spell, Allowed(hero.Context.Player, guard))
            : casting.Help(spell, hero.Context.Player, guard));

        Assert.Equal(why, error.Message);
        Assert.Equal((100, 0, 1000), (hero.Context.Player.Mana, hero.Context.Player.WaitState, guard.HitPoints));
        Assert.Empty(guard.Affects);
        Assert.Empty(hero.Lines());
        Assert.Equal(0, dice.Rolls(1, 101));
    }

    /// <summary>
    /// The victim is the attack's, whoever else is there; a bound effect says which use it takes, and only that one.
    /// </summary>
    [Fact]
    public void TheVictim_IsTheAttacks()
    {
        var game = _fixture.Game(random: new ScriptedDice());
        var hero = _fixture.Player(game, "Hero", 10, MindJab);
        var rival = _fixture.Player(game, "Rival");
        var guard = _fixture.Guard();
        var effect = game.Service<SpellRegistry>().Find("mind jab")!.Effect;

        Assert.False(effect is IBoundEffect<FriendlyUse>);
        Hostile(effect).Apply(Use(hero.Context.Player, guard));

        Assert.Equal(1000 - 28, guard.HitPoints);
        Assert.Equal(rival.Context.Player.MaxHitPoints, rival.Context.Player.HitPoints);
    }

    /// <summary>
    /// The second hostile kind, the tests' curse, has the same conditions without being told of any: an enemy for its
    /// target, and an attack.
    /// </summary>
    [Fact]
    public void AnotherHostileKind_TakesAnEnemy_AndAnAttack_WithoutAnyChange()
    {
        var spells = SpellTree.Shipped();
        foreach (var (id, target) in new[] { (991, "SingleEnemy"), (992, "SingleAlly"), (993, "Self") })
        {
            var curse = spells.Copy(32, $"curse-{id}.json", id, $"curse {id}");
            curse["targetType"] = target;
            curse["effects"] = JsonNode.Parse("""[{"kind": "test-curse", "penalty": 2}]""");
        }

        var game = Game(spells);
        var hero = _fixture.Player(game, "Hero", 10, 991);
        var guard = _fixture.Guard();
        var registry = game.Service<SpellRegistry>();

        Assert.Equal(
            [(992, "is 'SingleAlly'; test-curse is for targetType SingleEnemy"),
             (993, "is 'Self'; test-curse is for targetType SingleEnemy")],
            registry.Refusals());
        var spell = registry.Find("991")!;
        Assert.True(spell.IsHarmful);
        Assert.Throws<ArgumentException>(() => game.Service<SpellCasting>().Help(spell, hero.Context.Player, guard));
        Assert.Empty(guard.Affects);
        Hostile(spell.Effect).Apply(Use(hero.Context.Player, guard));
        Assert.Equal([("hitroll", -2)], TestAffects.Bonuses(Assert.Single(guard.Affects)));
        Assert.Null(guard.Fighting);
    }

    // ===== After it is prepared =====

    /// <summary>Preparing changes nothing, and applying twice hurts once.</summary>
    [Fact]
    public void PreparedDamage_HurtsOnce()
    {
        var dice = new ScriptedDice();
        var game = _fixture.Game(random: dice);
        var hero = _fixture.Player(game, "Hero", 10, MindJab);
        var guard = _fixture.Guard();
        dice.Forget();

        var prepared = Hostile(game.Service<SpellRegistry>().Find("mind jab")!.Effect)
            .Prepare(Use(hero.Context.Player, guard));

        Assert.Equal((1000, 3, 0), (guard.HitPoints, dice.Rolls(1, 6), dice.Rolls(1, 100)));
        Assert.Null(guard.Fighting);
        prepared.Apply();
        Assert.Equal("This effect was applied already; prepare it again for another use.",
            Assert.Throws<InvalidOperationException>(prepared.Apply).Message);
        Assert.Equal((1000 - 28, 3, 2), (guard.HitPoints, dice.Rolls(1, 6), dice.Rolls(1, 100)));
    }

    /// <summary>
    /// A fault of the game's own after the spell is paid for, at each place there is one: the mana and the wait are
    /// gone, what was done until then stays, no result is told to anyone, and the caster's session ends, as with any
    /// command that fails.
    /// </summary>
    [Theory]
    [InlineData("resistance", false, 1000)]
    [InlineData("save", false, 1000)]
    [InlineData("hurt", true, 1000)] // the fight had started, and no hit points were lost yet
    [InlineData("killed", false, -18)] // the fight had ended; the mob's death isn't done
    public async Task AFaultAfterThePrice_EndsTheSession_AndIsntTriedAgain(string where, bool fighting, int hitPoints)
    {
        var dice = new FaultyDice(where switch { "resistance" => 1, "save" => 2, _ => int.MaxValue });
        var game = Game(SpellTree.Shipped(), dice, new FaultyListener(where));
        var hero = _fixture.Player(game, "Hero", 10, MindJab);
        var onlooker = _fixture.Player(game, "Onlooker");
        var player = hero.Context.Player;
        var guard = _fixture.Guard();
        guard.HitPoints = (short)(where == "killed" ? 10 : 1000);

        await game.Type(hero, "cast 'mind jab' guard");

        Assert.True(hero.Context.Ended.IsCancellationRequested);
        Assert.False(onlooker.Context.Ended.IsCancellationRequested);
        Assert.Equal((100 - 6, 1, hitPoints), (player.Mana, player.WaitState, guard.HitPoints));
        Assert.Equal(fighting ? guard : null, player.Fighting);
        Assert.Equal(fighting ? player : null, guard.Fighting);
        Assert.DoesNotContain(hero.Lines().Concat(onlooker.Lines()), line => line.Contains("hits") || line.Contains(" at "));
        var error = Assert.Single(game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.Equal("a fault", error.Exception?.Message);
    }

    /// <summary>One that failed halfway isn't applied again: the fault could have come after the hit.</summary>
    [Fact]
    public void DamageThatFailedHalfway_IsntAppliedAgain()
    {
        var game = Game(SpellTree.Shipped(), new ScriptedDice(), new FaultyListener("killed"));
        var hero = _fixture.Player(game, "Hero", 10, MindJab);
        var guard = _fixture.Guard();
        guard.HitPoints = 10;
        var prepared = Hostile(game.Service<SpellRegistry>().Find("mind jab")!.Effect)
            .Prepare(Use(hero.Context.Player, guard));

        Assert.Equal("a fault", Assert.Throws<InvalidOperationException>(prepared.Apply).Message);
        Assert.Equal("This effect was applied already; prepare it again for another use.",
            Assert.Throws<InvalidOperationException>(prepared.Apply).Message);
        Assert.Equal(-18, guard.HitPoints);
    }

    private TestGame Game(SpellTree spells, Random? dice = null, ICombatListener? listener = null)
    {
        var game = new TestGame(_fixture.World, dice ?? new ScriptedDice(), spells: _fixture.Spells(spells),
            effects: catalog => catalog.Add(new CurseEffect(), new CurseHandler()), listener: listener);
        _games.Add(game);
        return game;
    }

    private static IBoundEffect<HostileUse> Hostile(IBoundEffect effect) =>
        Assert.IsAssignableFrom<IBoundEffect<HostileUse>>(effect);

    private HostileUse Use(ICombatant attacker, ICombatant victim) =>
        new(Allowed(attacker, victim), 10, AffectOrigin.Cast(new SpellId(MindJab)));

    private Attack Allowed(ICombatant attacker, ICombatant victim) =>
        Assert.IsType<AttackAttempt.Allowed>(
            Attack.Start(attacker, victim, AttackRules.Standard(_fixture.World), Sight.Standard)).Attack;

    /// <summary>Dice that fail at this roll of a hundred: the first is magic resistance, the second the save.</summary>
    private sealed class FaultyDice(int at) : Random
    {
        private int _rolls;

        public override int Next(int minValue, int maxValue) =>
            (minValue, maxValue) == (1, 101) && ++_rolls == at ? throw new InvalidOperationException("a fault")
            : (minValue, maxValue) == (1, 102) ? 1
            : maxValue - 1;

        public override int Next(int maxValue) => maxValue - 1;
    }

    private sealed class FaultyListener(string at) : ICombatListener
    {
        public void Hurt(ICombatant attacker, ICombatant victim) => FailAt("hurt");

        public void Killed(ICombatant killer, ICombatant victim) => FailAt("killed");

        private void FailAt(string here)
        {
            if (here == at)
            {
                throw new InvalidOperationException("a fault");
            }
        }
    }
}
