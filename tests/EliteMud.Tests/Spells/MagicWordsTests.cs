using EliteMud.Application.Commands;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Combat;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Spells;

/// <summary>
/// The room hears the magic words of a spell, and those who know understand them (legacy say_spell,
/// spell_parser.c:241). Every die shows 1 unless a test says otherwise: no letter is scrambled, the line reads
/// "mumbles the formula", and magic missile does 24 at level 10.
/// </summary>
public sealed class MagicWordsTests : IDisposable
{
    private const int Yard = 1;
    private const int DeadZone = 2;

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private int _ids;

    public MagicWordsTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()),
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

    /// <summary>
    /// Worked out by hand from legacy's table: magic missile is m-a-g-i-c, then a space, then m-i-s-s-i-l-e letter by
    /// letter (w a o u q, w u g g u r z); armor is ar + mor; bless is a syllable of its own; cure light is cu + re, a
    /// space and light; burning hands is bur + ning, a space and h-a-n-d-s.
    /// </summary>
    [Theory]
    [InlineData("magic missile", "waouq wuggurz")]
    [InlineData("armor", "abrazak")]
    [InlineData("bless", "fido")]
    [InlineData("cure light", "judicandus dies")]
    [InlineData("burning hands", "mosailla paieg")]
    public void TheWords_AreLegacys(string spell, string words)
    {
        Assert.Equal(words, MagicWords.Words(spell, new FixedRandom(1)));
    }

    /// <summary>
    /// Each scrambled character rolls 0 (1 in 6), then the letter it becomes: here b, c, d and so on. As legacy, the
    /// space is a character like the others.
    /// </summary>
    [Fact]
    public void EveryCharacterScrambled_IsARandomLetter_TheSpaceToo()
    {
        var dice = new SequenceRandom(Enumerable.Range(1, 13).SelectMany(letter => new[] { 0, letter }).ToArray());

        Assert.Equal("bcdefghijklmn", MagicWords.Words("magic missile", dice));
    }

    [Fact]
    public async Task TheRoomHearsTheWords_YourOwnClassUnderstandsThem_AndTheCasterHearsNothing()
    {
        var game = Game();
        var caster = Caster(game, "magic missile");
        var warrior = Player(game, "Warrior", "warrior");
        var mage = Player(game, "Mage", "magic-user");
        Guard();

        await game.Type(caster, "cast 'magic missile' guard");

        Assert.Equal(
            new[] { "Caster mumbles the formula, 'waouq wuggurz'", "Caster casts magic missile at a guard! [24]" },
            warrior.Lines());
        Assert.Equal(
            new[] { "Caster mumbles the formula, 'magic missile'", "Caster casts magic missile at a guard! [24]" },
            mage.Lines());
        Assert.Equal(new[] { "Your magic missile hits a guard! [24]" }, caster.Lines());
    }

    /// <summary>Legacy numbers a mob's class as the player class: a magic-user understands a magic-user mob.</summary>
    [Fact]
    public void AMobsClass_IsComparedWithAPlayersAsInLegacy()
    {
        var game = Game();
        var mage = Player(game, "Mage", "magic-user");
        var warrior = Player(game, "Warrior", "warrior");
        var shaman = Mob("shaman", "MagicUser");

        game.Run<CastCommand>(shaman, "'magic missile' warrior");

        Assert.Equal("A shaman mumbles the formula, 'magic missile'", mage.Lines()[0]);
        Assert.Equal("A shaman mumbles the formula, 'waouq wuggurz'", warrior.Lines()[0]);
    }

    /// <summary>Every die shows 101: the caster loses concentration, and the room hears "recites".</summary>
    [Fact]
    public async Task ACastThatLosesConcentration_IsStillHeard()
    {
        var game = Game(roll: 101);
        var caster = Caster(game, "magic missile");
        var warrior = Player(game, "Warrior", "warrior");
        Guard();

        await game.Type(caster, "cast 'magic missile' guard");

        Assert.Equal(new[] { "You lost your concentration!" }, caster.Lines());
        Assert.Equal(new[] { "Caster recites the formula, 'waouq wuggurz'" }, warrior.Lines());
    }

    [Fact]
    public async Task ACastInANoMagicRoom_IsStillHeard()
    {
        var game = Game();
        var caster = Caster(game, "armor", DeadZone);
        var warrior = Player(game, "Warrior", "warrior", DeadZone);

        await game.Type(caster, "cast 'armor'");

        Assert.Equal(new[] { "Your magic fizzles out and dies." }, caster.Lines());
        Assert.Equal(
            new[] { "Caster mumbles the formula, 'abrazak'", "Caster's magic fizzles out and dies." },
            warrior.Lines());
    }

    [Theory]
    [InlineData("cast 'armor'", "You can't summon enough energy to cast the spell.")]
    [InlineData("cast 'bless'", "Sorry, you can't do that.")]
    [InlineData("cast 'flubber'", "Sim Sala Bim Bam Bom???")]
    public async Task ACastRefusedBeforeItStarts_IsNotHeard(string line, string why)
    {
        var game = Game();
        var caster = Caster(game, "armor");
        caster.Context.Player.Mana = 0;
        var warrior = Player(game, "Warrior", "warrior");

        await game.Type(caster, line);

        Assert.Equal(new[] { why }, caster.Lines());
        Assert.Empty(warrior.Lines());
    }

    [Fact]
    public async Task ACasterInTheWrongPosition_IsNotHeard()
    {
        var game = Game();
        var caster = Caster(game, "armor");
        caster.Context.Player.Position = Position.Resting;
        var warrior = Player(game, "Warrior", "warrior");

        await game.Type(caster, "cast 'armor'");

        Assert.Equal(new[] { "You can't concentrate enough while resting." }, caster.Lines());
        Assert.Empty(warrior.Lines());
    }

    /// <summary>
    /// Legacy number(1, 85) + the caster's level &lt; the listener's spellcraft. Every die shows 1 and the caster is
    /// level 10, so a spellcraft of 12 understands and 11 doesn't. Nobody has spellcraft yet: this is a stand-in.
    /// </summary>
    [Theory]
    [InlineData(12, "Caster mumbles the formula, 'magic missile'")]
    [InlineData(11, "Caster mumbles the formula, 'waouq wuggurz'")]
    [InlineData(0, "Caster mumbles the formula, 'waouq wuggurz'")]
    public void Spellcraft_UnderstandsTheWords_AboveTheRoll(int spellcraft, string heard)
    {
        var game = Game();
        var caster = Caster(game, "magic missile");
        var warrior = Player(game, "Warrior", "warrior");
        var words = new MagicWords(game.Act, _world, new FixedRandom(1), _ => spellcraft);

        words.Say(caster.Context.Player, "magic missile");

        Assert.Equal(new[] { heard }, warrior.Lines());
        Assert.Empty(caster.Lines());
    }

    /// <summary>Legacy act() reaches only those awake (SENDOK, comm.c:1615): a sleeper hears no magic words.</summary>
    [Fact]
    public async Task ASleepingListener_HearsNothing()
    {
        var game = Game();
        var caster = Caster(game, "armor");
        var sleeper = Player(game, "Sleeper", "magic-user");
        sleeper.Context.Player.Position = Position.Sleeping;

        await game.Type(caster, "cast 'armor'");

        Assert.Empty(sleeper.Lines());
    }

    [Theory]
    [InlineData("armor", "abrazak")]
    [InlineData("cure light", "judicandus dies")]
    public async Task ASpellOnYourself_IsHeardToo(string spell, string words)
    {
        var game = Game();
        var caster = Caster(game, spell);
        var warrior = Player(game, "Warrior", "warrior");
        var mage = Player(game, "Mage", "magic-user");

        await game.Type(caster, $"cast '{spell}'");

        Assert.Equal($"Caster mumbles the formula, '{words}'", warrior.Lines()[0]);
        Assert.Equal($"Caster mumbles the formula, '{spell}'", mage.Lines()[0]);
        Assert.DoesNotContain(caster.Lines(), line => line.Contains("formula"));
    }

    private TestGame Game(int roll = 1)
    {
        var game = new TestGame(_world, new FixedRandom(roll));
        _disposables.Add(game);
        return game;
    }

    private TestConnection Caster(TestGame game, string spell, int room = Yard)
    {
        var caster = Player(game, "Caster", "magic-user", room);
        caster.Context.Player.SetSpell(
            spell switch
            {
                "magic missile" => SpellType.MagicMissile,
                "armor" => SpellType.Armor,
                "cure light" => SpellType.CureLightWounds,
                _ => throw new ArgumentException(spell)
            },
            100);
        return caster;
    }

    private TestConnection Player(TestGame game, string name, string characterClass, int room = Yard)
    {
        var connection = game.Connect(
            new PlayerState(++_ids, name, room, level: 10, characterClass, "human", sex: 1)
            {
                MaxHitPoints = 100, HitPoints = 50, Mana = 100, MaxMana = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private void Guard() => Mob("guard", "Warrior");

    private MobInstance Mob(string name, string mobClass)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, $"a {name}", "Someone is here.", "Desc", 0, "Human", mobClass,
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, Yard);
        return mob;
    }
}
