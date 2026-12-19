using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Server;
using Microsoft.Extensions.Logging.Abstractions;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Skills;

/// <summary>Saved practice stays intact when definitions are unavailable, while runtime paths use loaded content.</summary>
public sealed class SkillAvailabilityTests : IDisposable
{
    private const int Yard = 1;

    private readonly SkillContent _content = new();

    public void Dispose() => _content.Dispose();

    [Fact]
    public async Task MissingSkills_AreNotGrantedOrUsed_AndDoNotDisableAvailableCombat()
    {
        var tree = SkillTree.Shipped();
        foreach (var id in new[] { 304, 318, 323, 324, 333 })
        {
            tree.Remove(id);
        }

        var content = _content.Folder(tree, zones: false);
        var world = WorldWithDoorAndGuard();
        var guard = world.Population.MobsIn(Yard).Single();
        using var game = new TestGame(world, new FixedRandom(20), admin: true, content: content);
        using var connection = game.Connect(new PlayerState(1, "Hero", Yard, level: 20, "warrior", "human", sex: 1)
        {
            HitPoints = 100,
            MaxHitPoints = 100
        });
        var hero = connection.Context.Player;
        hero.SetSkill(new SkillId(323), 80);
        hero.SetSkill(new SkillId(324), 80);
        hero.SetSkill(new SkillId(318), 100);
        hero.SetSkill(new SkillId(328), 100);
        hero.SetSkill(new SkillId(304), 100);
        hero.SetSkill(new SkillId(326), 100);

        await game.Type(connection, "setskill");
        var help = connection.Lines();
        Assert.DoesNotContain(help, line => line.Contains("kick", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(help, line => line.Contains("bash", StringComparison.OrdinalIgnoreCase));

        await game.Type(connection, "setskill kick 30");
        Assert.Equal(["The kick skill isn't available right now."], connection.Lines());
        Assert.Equal(80, hero.GetSkill(new SkillId(323)));

        await game.Type(connection, "skills");
        var known = connection.Lines();
        Assert.Contains("These are the skills you know:", known);
        Assert.DoesNotContain(known, line => line.Contains("kick", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(known, line => line.Contains("bash", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(known, line => line.Contains("dodge", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(known, line => line.Contains("second attack", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(known, line => line.Contains("parry", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(known, line => line.Contains("third attack", StringComparison.OrdinalIgnoreCase));
        await game.Type(connection, "kick guard");
        Assert.Equal(["The kick skill isn't available right now."], connection.Lines());
        Assert.Equal((null, 0), (hero.Fighting, hero.WaitState));

        await game.Type(connection, "bash door");
        Assert.Equal(["The bash skill isn't available right now."], connection.Lines());
        Assert.False(world.GetDoorState(Yard, Direction.North)!.IsBroken);

        await game.Type(connection, "track guard");
        Assert.Equal(["The track skill isn't available right now."], connection.Lines());

        var defense = game.Service<CombatCalculator>().DefendAgainstMelee(hero, 5);
        Assert.False(defense.Dodged);
        Assert.Equal("You parry the attack with your shield!", defense.Message);
        Assert.Equal(0, defense.Damage);

        await game.Type(connection, "kill guard");
        var started = connection.Lines();
        Assert.Contains(started, line => line.Contains("attack a guard", StringComparison.OrdinalIgnoreCase));
        Assert.Same(guard, hero.Fighting);
        Assert.Same(hero, guard.Fighting);
        hero.WaitState = 0;
        hero.Position = Position.Fighting;
        guard.Position = Position.Fighting;
        await game.Tick();

        var attacks = connection.Lines();
        var hits = attacks.Count(line => line.Contains("hit a guard", StringComparison.Ordinal));
        Assert.True(hits == 2,
            $"Expected the first and third attacks after the missing second attack. Output: {string.Join(" | ", attacks)}. " +
            $"Log: {string.Join(" | ", game.Log.GetSnapshot().Select(record => record.Message))}. " +
            $"Wait: {hero.WaitState}, position: {hero.Position}, fight: {hero.Fighting?.Name}");
        Assert.True(guard.HitPoints < 1000);
        Assert.Equal(80, hero.GetSkill(new SkillId(323)));
        Assert.Equal(100, hero.GetSkill(new SkillId(318)));
        Assert.Equal(100, hero.GetSkill(new SkillId(304)));
    }

    [Fact]
    public async Task EmptySkillTree_StillAllowsLook_NormalCombat_AndAWorkingSpell()
    {
        var content = _content.Folder(new SkillTree(), zones: false);
        var world = WorldWithDoorAndGuard();
        var guard = world.Population.MobsIn(Yard).Single();
        using var game = new TestGame(world, new FixedRandom(20), content: content);
        using var connection = game.Connect(new PlayerState(1, "Hero", Yard, level: 20, "warrior", "human", sex: 1)
        {
            HitPoints = 100,
            MaxHitPoints = 100,
            Mana = 100,
            MaxMana = 100
        });
        var hero = connection.Context.Player;
        hero.SetSkill(new SkillId(323), 80);
        hero.SetSkill(new SkillId(318), 100);
        hero.SetSpell(new SpellId(1), 100);

        await game.Type(connection, "look");
        Assert.Contains(connection.Lines(), line => line.Contains("Yard", StringComparison.Ordinal));

        await game.Type(connection, "cast 'armor'");
        Assert.Single(hero.Affects);
        hero.WaitState = 0;

        await game.Type(connection, "kill guard");
        Assert.Same(guard, hero.Fighting);
        hero.WaitState = 0;
        hero.Position = Position.Fighting;
        guard.Position = Position.Fighting;
        await game.Tick();

        Assert.Contains(connection.Lines(), line => line.Contains("hit a guard", StringComparison.Ordinal));
        Assert.True(guard.HitPoints < 1000);
    }

    [Fact]
    public async Task DisabledAbilitiesStayInTheSaveAndResumePlayAfterRestart()
    {
        var skills = SkillTree.Shipped();
        foreach (var id in new[] { 304, 318, 323 })
        {
            skills.Skill(id)["status"] = "disabled";
        }
        var spells = SpellTree.Shipped();
        spells.Spell(1)["status"] = "disabled";
        var disabled = _content.Folder(skills, zones: false, spells: spells);
        var active = _content.Folder(SkillTree.Shipped(), zones: false);
        var date = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var character = BuffFixture.Character(null, 20);
        character.Skills = """{"304":100,"318":100,"323":90,"338":75}""";
        character.Spells = """{"1":100,"3":100}""";
        character.LastSkillgainTimes = """{"304":"2026-12-10T12:00:00Z"}""";
        character.LastSpellgainTimes = """{"1":"2026-12-10T12:00:00Z"}""";

        foreach (var (root, enabled) in new[] { (disabled, false), (active, true) })
        {
            var world = WorldWithDoorAndGuard();
            var guard = world.Population.MobsIn(Yard).Single();
            using var game = new TestGame(world, new FixedRandom(20), admin: true, content: root);
            var hero = CharacterMapper.ToPlayerState(
                character, 1, world, AffectDefinitions.Of(game.Service<SpellRegistry>()), NullLogger.Instance);
            using var connection = game.Connect(hero);
            Assert.Equal(100, hero.GetSkill(new SkillId(304)));
            Assert.Equal(100, hero.GetSpell(new SpellId(1)));
            Assert.Equal(date, hero.GetAllSkillgainTimes()[new SkillId(304)]);
            Assert.Equal(date, hero.GetAllSpellgainTimes()[new SpellId(1)]);

            var star = enabled ? "" : "*";
            await game.Type(connection, "skills");
            var skillRows = connection.Lines();
            Assert.StartsWith($"{"second attack" + star,-20}", skillRows[1]);
            Assert.DoesNotContain(skillRows, line => line.Contains("backstab"));
            await game.Type(connection, "spells");
            Assert.Equal($"  1 {"armor" + star,-20}     (Superb) 100% |   3 {"bless",-20}     (Superb) 100%",
                connection.Lines()[1]);
            if (!enabled)
            {
                await game.Type(connection, "skills");
                Assert.Contains(ColorTranslator.TranslateColors("#rsecond attack#R*#r"), connection.Text());
                await game.Type(connection, "spells");
                Assert.Contains(ColorTranslator.TranslateColors("#y  1 #rarmor#R*#r"), connection.Text());

                await game.Type(connection, "kick guard");
                Assert.Equal(["The kick skill isn't available right now."], connection.Lines());
                foreach (var argument in new[] { "1", "'armor'", "'arm'" })
                {
                    await game.Type(connection, $"cast {argument}");
                    Assert.Equal(["Sim Sala Bim Bam Bom???"], connection.Lines());
                    await game.Type(connection, $"setspell {argument} 50");
                    Assert.StartsWith("Unknown spell:", connection.Lines()[0]);
                }
            }

            Assert.Equal(enabled, game.Service<CombatCalculator>().DefendAgainstMelee(hero, 1).Dodged);

            await game.Type(connection, "cast 'bless'");
            Assert.Contains(hero.Affects, affect => affect.Source == AffectSource.Spell(new SpellId(3)));
            hero.WaitState = 0;
            connection.Lines();
            if (enabled)
            {
                await game.Type(connection, "cast 'armor'");
                Assert.Contains(hero.Affects, affect => affect.Source == AffectSource.Spell(new SpellId(1)));
                hero.WaitState = 0;
                connection.Lines();
            }

            await game.Type(connection, "kill guard");
            Assert.Same(guard, hero.Fighting);
            connection.Lines();
            hero.Position = guard.Position = Position.Fighting;
            await game.Tick();
            Assert.Equal(enabled ? 2 : 1, connection.Lines().Count(line => line.Contains("hit a guard")));
            Assert.Equal(75, hero.GetSkill(new SkillId(338)));
            game.Leave(connection);
            CharacterMapper.UpdateCharacterFromPlayerState(character, hero);
        }
    }

    private static WorldState WorldWithDoorAndGuard()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.",
                [new ExitDefinition(Direction.North, 2, Keywords: ["door"], ExitFlags: ["IsDoor", "Closed"])]),
            new RoomDefinition(2, "Hall", "Stone.", [new ExitDefinition(Direction.South, Yard)])
        };
        var guard = new MobDefinition(
            200, "guard", "a guard", "Someone is here.", "Desc", 1, "Human", "None",
            [], new StatBlock(10, 10, 10, 10, 10, 10), [], 10, 1000, 0, [], null);
        var world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition> { [guard.Id] = guard },
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            []);
        world.Population.Enter(new MobInstance(2, guard), Yard);
        return world;
    }
}
