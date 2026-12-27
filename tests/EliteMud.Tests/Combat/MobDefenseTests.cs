using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Combat;

/// <summary>
/// Dodging and parrying, by mobs and players alike (docs/intents/54-mob-skills.md), as everyone in the room reads it. The
/// dice show their most unless a test says otherwise, so every blow hits, and nobody dodges or parries.
/// </summary>
public sealed class MobDefenseTests : IDisposable
{
    private const int Yard = 1;
    private static readonly SkillId Dodge = new(318);
    private static readonly SkillId Parry = new(328);

    private readonly List<IDisposable> _disposables = [];
    private readonly ScriptedDice _dice = new();
    private readonly WorldState _world;
    private int _ids;

    public MobDefenseTests()
    {
        var yard = new RoomDefinition(Yard, "Yard", "Gravel.", []);
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition> { [Yard] = yard }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Yard] = [] },
            new Dictionary<int, List<ObjectInstance>> { [Yard] = [] },
            []);
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    // ===== Dodging =====

    /// <summary>A level 50 mage takes 100 less, which is all of it.</summary>
    [Fact]
    public async Task AMageOfLevel50_DodgesThorsBlow_AndEveryoneSeesIt()
    {
        var game = Game();
        var mage = Enter(Load("the mage", "MagicUser", 50));
        var thor = Fighter(game, mage);
        var onlooker = Player(game, "Onlooker");
        var before = mage.HitPoints;
        _dice.Then(1, 250, 1);

        await Round(game);

        Assert.Equal(before, mage.HitPoints);
        Assert.Equal(
            ["The mage dodges your attack.", "You miss the mage with your slash."], thor.Lines().Take(2));
        var seen = onlooker.Lines();
        Assert.Equal("The mage gracefully dodges Thor's attack.", seen[0]);
        Assert.StartsWith("Thor misses the mage with", seen[1]);
    }

    /// <summary>Twice its level less than the same blow without the dodge.</summary>
    [Fact]
    public async Task ADodge_TakesTwiceTheLevelOffTheDamage()
    {
        var game = Game();
        var guard = Enter(Load("the guard", "Warrior", 10, """{ "dodge": 100 }"""));
        Fighter(game, guard);

        var full = await Taken(game, guard);
        _dice.Then(1, 250, 1);
        var dodged = await Taken(game, guard);

        Assert.True(full > 20, $"{full}");
        Assert.Equal(full - 20, dodged);
    }

    [Fact]
    public async Task AMobWithDodgeZero_DoesntDodge()
    {
        var game = Game();
        var mage = Enter(Load("the mage", "MagicUser", 50, """{ "dodge": 0 }"""));
        Fighter(game, mage);
        _dice.Then(1, 250, 1);

        Assert.NotEqual(0, await Taken(game, mage));
        Assert.Equal(0, _dice.Rolls(1, 250));
    }

    [Fact]
    public async Task WhenThorDodges_ThoseAroundHimSeeItToo()
    {
        var game = Game();
        var orc = Enter(Load("an orc", "Warrior", 10));
        var thor = Winded(game, orc);
        thor.Context.Player.SetProficiency(Dodge, 100);
        var onlooker = Player(game, "Onlooker");
        _dice.Then(1, 250, 1);

        await Round(game);

        Assert.Equal("You dodge the attack!", thor.Lines()[0]);
        var seen = onlooker.Lines();
        Assert.Equal("Thor gracefully dodges an orc's attack.", seen[0]);
        Assert.Equal(2, seen.Count); // and then the hit line
    }

    // ===== Parrying =====

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMob_ParriesWithAShield_AndNeverWithout(bool shield)
    {
        var game = Game();
        var guard = Enter(Load("the guard", "Warrior", 10, """{ "parry": 100 }"""));
        if (shield)
        {
            guard.Equip(Item("Armor"), EquipmentSlot.Shield);
        }

        var thor = Fighter(game, guard);
        var onlooker = Player(game, "Onlooker");
        var full = await Taken(game, guard);
        thor.Lines();
        onlooker.Lines();
        _dice.Forget();
        _dice.Then(1, 300, 1);

        var taken = await Taken(game, guard);

        Assert.Equal(shield ? full - 10 : full, taken);
        Assert.Equal(shield ? 1 : 0, _dice.Rolls(1, 300));
        Assert.Equal(shield, thor.Lines().Contains("The guard parries your attack."));
        Assert.Equal(shield, onlooker.Lines().Contains("The guard parries Thor's attack."));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Thor_ParriesWithAShield_AndNeverWithout(bool shield)
    {
        var game = Game();
        var orc = Enter(Load("an orc", "Warrior", 10));
        var thor = Winded(game, orc);
        thor.Context.Player.SetProficiency(Parry, 100);
        if (shield)
        {
            thor.Context.Player.Equip(Item("Armor"), EquipmentSlot.Shield);
        }

        var onlooker = Player(game, "Onlooker");
        _dice.Then(1, 300, 1);

        await Round(game);

        Assert.Equal(shield ? 1 : 0, _dice.Rolls(1, 300));
        Assert.Equal(shield, thor.Lines().Contains("You parry the attack with your shield!"));
        Assert.Equal(shield, onlooker.Lines().Contains("Thor parries an orc's attack."));
    }

    // ===== Attacking =====

    /// <summary>The highest rolls give a mob only its first attack, and the lowest all that its class knows.</summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 4)]
    public async Task AWarriorOfLevel100_KnowsFourAttacks_AndGivesThoseItRolls(bool rolled, int attacks)
    {
        var game = Game();
        var warrior = Enter(Load("the warrior", "Warrior", 100));
        var thor = Winded(game, warrior);
        Assert.All(new[] { 304, 326, 327 }, skill => Assert.Equal(100, warrior.GetProficiency(new SkillId(skill))));
        if (rolled)
        {
            _dice.Then(1, 120, 1).Then(1, 140, 1).Then(1, 160, 1);
        }

        await Round(game);

        Assert.Equal(attacks, thor.Lines().Count);
    }

    /// <summary>How many hit points the mob loses in one round.</summary>
    private static async Task<int> Taken(TestGame game, MobInstance mob)
    {
        var before = mob.HitPoints;
        await Round(game);
        return before - mob.HitPoints;
    }

    private static Task Round(TestGame game) =>
        game.Service<GameTickService>().ProcessCombatRoundAsync(CancellationToken.None);

    private TestGame Game()
    {
        var game = new TestGame(_world, _dice);
        _disposables.Add(game);
        return game;
    }

    /// <summary>
    /// Thor with a sword of at most 40, fighting the mob, which spends its first turn getting into position.
    /// </summary>
    private TestConnection Fighter(TestGame game, MobInstance mob)
    {
        var thor = Player(game, "Thor");
        thor.Context.Player.Equip(
            Item("Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 40, DamageType.Slash, 0) }),
            EquipmentSlot.Wield);
        thor.Context.Player.Position = Position.Fighting;
        Fight(thor, mob);
        mob.Position = Position.Standing;
        return thor;
    }

    /// <summary>Thor in a fight with the mob, but too winded to hit back, so every line is about the mob's attacks.</summary>
    private TestConnection Winded(TestGame game, MobInstance mob)
    {
        var thor = Player(game, "Thor");
        thor.Context.Player.Position = Position.Fighting;
        thor.Context.Player.Movement = 0;
        Fight(thor, mob);
        mob.Position = Position.Fighting;
        return thor;
    }

    private static void Fight(TestConnection player, MobInstance mob)
    {
        player.Context.Player.Fighting = mob;
        mob.Fighting = player.Context.Player;
    }

    private TestConnection Player(TestGame game, string name)
    {
        var connection = game.Connect(new PlayerState(++_ids, name, Yard, level: 10, "warrior", "human", sex: 1)
        {
            MaxHitPoints = 4000, HitPoints = 4000
        });
        _disposables.Insert(0, connection);
        return connection;
    }

    /// <summary>A mob from a zone file, with the skills of its class in the real content.</summary>
    private static MobDefinition Load(string name, string mobClass, int level, string? skills = null)
    {
        using var zones = new ZoneFolder();
        var own = skills is null ? "" : $", \"Skills\": {skills}";
        zones.With([], [$$"""
            { "Id": 3098, "Name": "{{name}}", "ShortDescription": "{{name}}", "Level": {{level}},
              "Class": "{{mobClass}}", "Resources": { "HitDice": "5000" },
              "Attacks": [{ "Type": "bite", "Chance": 100, "DamageDice": "1d30" }] {{own}} }
            """], []);
        var content = ContentLoader.MobSkills(Path.Combine(RealWorld.RepositoryRoot, "content"));
        return Assert.Single(ContentLoader.LoadFromZoneFiles(zones.Zones, mobSkills: content).Mobs);
    }

    private MobInstance Enter(MobDefinition definition)
    {
        var mob = new MobInstance(++_ids, definition);
        _world.Population.Enter(mob, Yard);
        return mob;
    }

    private static ObjectInstance Item(string type, ObjectDetails? details = null) => new(1, new ObjectDefinition(
        1, "thing", "a thing", "A thing is here.", "Desc", type, [], [], details, [], 1, 10, []));
}
