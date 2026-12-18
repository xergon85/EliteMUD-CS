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
        hero.SetSkill(SkillType.Kick, 80);
        hero.SetSkill(SkillType.Bash, 80);
        hero.SetSkill(SkillType.Dodge, 100);
        hero.SetSkill(SkillType.Parry, 100);
        hero.SetSkill(SkillType.SecondAttack, 100);
        hero.SetSkill(SkillType.ThirdAttack, 100);

        await game.Type(connection, "setskill");
        var help = connection.Lines();
        Assert.DoesNotContain(help, line => line.Contains("kick", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(help, line => line.Contains("bash", StringComparison.OrdinalIgnoreCase));

        await game.Type(connection, "setskill kick 30");
        Assert.Equal(["The kick skill isn't available right now."], connection.Lines());
        Assert.Equal(80, hero.GetSkill(SkillType.Kick));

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
        Assert.Equal(80, hero.GetSkill(SkillType.Kick));
        Assert.Equal(100, hero.GetSkill(SkillType.Dodge));
        Assert.Equal(100, hero.GetSkill(SkillType.SecondAttack));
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
        hero.SetSkill(SkillType.Kick, 80);
        hero.SetSkill(SkillType.Dodge, 100);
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
