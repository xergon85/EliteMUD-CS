using EliteMud.Application.Progression;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Skills;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.DependencyInjection;

namespace EliteMud.Tests.Combat;

/// <summary>
/// A room where a mob fights a player, for tests of what the player reads. The dice show their most unless a test says
/// otherwise, so every blow hits and every skill succeeds; a trigger then only succeeds at 100.
/// </summary>
public abstract class MobFight : IDisposable
{
    private protected static readonly SkillId Kick = new(323);
    private protected static readonly SkillId Bash = new(324);

    private protected static readonly MobAttack.Blow Claw = new(50, DamageType.Claw, new Dice(1, 4, 0));
    private protected static readonly MobAttack.Blow Bite = new(50, DamageType.Bite, new Dice(2, 6, 0));

    private protected const int Yard = 1;
    private protected const int Alley = 2;

    /// <summary>Where players who die come back.</summary>
    private const int Temple = CharacterStart.StartRoom;

    private readonly List<IDisposable> _disposables = [];
    private int _ids;

    /// <param name="waysOut">Every way out of the yard leads to the alley, so a flee doesn't depend on its direction</param>
    private protected MobFight(RoomFlags flags = RoomFlags.None, bool waysOut = false)
    {
        var exits = waysOut
            ? Enum.GetValues<Direction>().Select(direction => new ExitDefinition(direction, Alley)).ToList()
            : new List<ExitDefinition>();
        var yard = new RoomDefinition(Yard, "Yard", "Gravel.", exits, flags);
        var alley = new RoomDefinition(Alley, "Alley", "Narrow.", new List<ExitDefinition>());
        var temple = new RoomDefinition(Temple, "Temple", "Quiet.", new List<ExitDefinition>());
        World = new WorldState(
            new WorldDefinition(
                new Dictionary<int, RoomDefinition> { [Yard] = yard, [Alley] = alley, [Temple] = temple }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Yard] = [], [Alley] = [], [Temple] = [] },
            new Dictionary<int, List<ObjectInstance>> { [Yard] = [], [Alley] = [], [Temple] = [] },
            new List<ZoneDefinition>());
    }

    private protected ScriptedDice Dice100 { get; } = new();

    private protected WorldState World { get; }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    /// <summary>What the next rolls of 1 to 100 show, a trigger's or a draw's.</summary>
    private protected void Draw(params int[] rolls) => Dice100.Then(1, 100, rolls);

    private protected static Task Round(TestGame game) =>
        game.Service<GameTickService>().ProcessCombatRoundAsync(CancellationToken.None);

    /// <summary>With these skills besides the game's own, each one only a class.</summary>
    private protected TestGame Game(params IAttackSkill[] skills)
    {
        var game = new TestGame(World, Dice100, configure: services =>
        {
            foreach (var skill in skills)
            {
                services.AddSingleton(skill);
            }
        });
        _disposables.Add(game);
        return game;
    }

    /// <summary>With these skill files instead of the content's.</summary>
    private protected TestGame Game(SkillTree skills)
    {
        var content = new SkillContent();
        _disposables.Add(content);
        var game = new TestGame(World, Dice100, content: content.Folder(skills, zones: false));
        _disposables.Add(game);
        return game;
    }

    /// <summary>
    /// In a fight with the mob, which started it last and goes first. She is too winded to hit back, and the dice don't
    /// make her pant, so every line is about the mob's attacks.
    /// </summary>
    private protected TestConnection Runa(TestGame game, MobInstance mob, short hitPoints = 100)
    {
        var runa = Player(game, "Runa", hitPoints);
        runa.Context.Player.Position = Position.Fighting;
        runa.Context.Player.Movement = 0;
        runa.Context.Player.Fighting = mob;
        mob.Fighting = runa.Context.Player;
        mob.Position = Position.Fighting;
        return runa;
    }

    /// <summary>Thor, with a shield and the skill, as good as it gets.</summary>
    private protected TestConnection Basher(TestGame game)
    {
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.SetSkill(Bash, 100);
        thor.Context.Player.Equip(Item("Armor"), EquipmentSlot.Shield);
        return thor;
    }

    private protected TestConnection Player(TestGame game, string name, short hitPoints = 100, string race = "human")
    {
        var connection = game.Connect(new PlayerState(++_ids, name, Yard, level: 10, "warrior", race, sex: Sex.Male)
        {
            MaxHitPoints = hitPoints, HitPoints = hitPoints
        });
        _disposables.Insert(0, connection);
        return connection;
    }

    /// <summary>With a shield, and every skill its triggers name. Its blow is a bite.</summary>
    private protected MobInstance Guard(params Trigger[] triggers) => Guard(MobFlags.None, triggers);

    private protected MobInstance Guard(MobFlags flags, params Trigger[] triggers)
    {
        var guard = Enter(Definition("guard", "an elite guard", Bite) with { Triggers = triggers, ParsedFlags = flags });
        guard.Equip(Item("Armor"), EquipmentSlot.Shield);
        foreach (var trigger in triggers)
        {
            guard.SetProficiency(trigger.Skill, 100);
        }

        return guard;
    }

    private protected MobInstance Orc(params MobAttack[] attacks) => Enter(Definition("orc", "an orc", attacks));

    private protected static MobDefinition Definition(string name, string shortDescription, params MobAttack[] attacks) =>
        new(100, name, shortDescription, "Someone is here.", "Desc", 10, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, attacks, null);

    private protected MobInstance Enter(MobDefinition definition)
    {
        var mob = new MobInstance(++_ids, definition);
        World.Population.Enter(mob, Yard);
        return mob;
    }

    private protected static ObjectInstance Item(string type, ObjectDetails? details = null) => new(1, new ObjectDefinition(
        1, "thing", "a thing", "A thing is here.", "Desc", type,
        new List<string>(), new List<string>(), details, new List<int>(), 1, 10, new List<IStatModifier>()));
}
