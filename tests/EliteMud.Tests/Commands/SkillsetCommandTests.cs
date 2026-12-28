using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using Microsoft.Extensions.DependencyInjection;
using CommandOutcome = EliteMud.Server.Adapters.Commands.Shared.CommandOutcome;

namespace EliteMud.Tests.Commands;

/// <summary>
/// skillset (docs/intents/40-skillset.md): an administrator sets how well anyone in the game knows a skill or a spell.
/// Freya is the administrator, in the yard; Thor is in the hall.
/// </summary>
public sealed class SkillsetCommandTests : IDisposable
{
    private const int Yard = 1;
    private const int Hall = 2;
    private const string WholeNumber = "Proficiency must be a whole number from 0 to 100.";

    private static readonly SkillId SecondAttack = new(304);
    private static readonly SkillId Dodge = new(318);
    private static readonly SkillId Track = new(333);
    private static readonly SpellId MagicMissile = new(32);

    private readonly List<IDisposable> _disposables = [];
    private readonly WorldState _world;
    private int _ids;

    public SkillsetCommandTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()),
            new RoomDefinition(Hall, "Hall", "Stone.", new List<ExitDefinition>())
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

    [Fact]
    public async Task ALowLevelAdministrator_SetsAHigherPlayers_InAnotherRoom()
    {
        var game = Game();
        var freya = Player(game, "Freya", level: 5);
        var thor = Player(game, "Thor", Hall, level: 30);

        await game.Type(freya, "skillset Thor track 75");

        Assert.Equal(["You set Thor's track to 75% (was 0%)."], freya.Lines());
        Assert.Equal(75, State(thor).GetProficiency(Track));
        Assert.Empty(State(freya).Abilities.Proficiencies);
        Assert.Empty(thor.Lines());
    }

    [Fact]
    public async Task WithoutAnAdminAccount_TheCommandIsUnknown_WhateverTheLevel()
    {
        var game = Game(admin: false);
        var freya = Player(game, "Freya", level: 100);
        var thor = Player(game, "Thor", level: 5);

        Assert.Equal(CommandOutcome.Unknown, await game.Type(freya, "skillset Thor track 75"));

        Assert.Empty(State(freya).Abilities.Proficiencies);
        Assert.Empty(State(thor).Abilities.Proficiencies);
        Assert.False(State(thor).SaveRequested);
    }

    [Theory]
    [InlineData("setskill kick 75")]
    [InlineData("setspell 32 75")]
    public async Task TheCommandsItReplaces_AreGone(string line)
    {
        var game = Game();

        Assert.Equal(CommandOutcome.Unknown, await game.Type(Player(game, "Freya"), line));
    }

    [Fact]
    public async Task ItsNameSlugAndNumber_AreOneAbility_AndEachChangeIsConfirmedAndLogged()
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");
        State(thor).SetProficiency(MagicMissile, 40);

        await game.Type(freya, "skillset Thor \"second attack\" 75");
        await game.Type(freya, "skillset thor SECOND-attack 80");
        await game.Type(freya, "skillset THOR 304 90");

        Assert.Equal(
            [
                "You set Thor's second attack to 75% (was 0%).",
                "You set Thor's second attack to 80% (was 75%).",
                "You set Thor's second attack to 90% (was 80%)."
            ],
            freya.Lines());
        Assert.Equal(2, State(thor).Abilities.Proficiencies.Count);
        Assert.Equal((90, 40), (State(thor).GetProficiency(SecondAttack), State(thor).GetProficiency(MagicMissile)));
        Assert.Empty(State(freya).Abilities.Proficiencies);
        Assert.Empty(thor.Lines());
        Assert.Equal(
            [
                "Freya set Thor's second-attack from 0% to 75%",
                "Freya set Thor's second-attack from 75% to 80%",
                "Freya set Thor's second-attack from 80% to 90%"
            ],
            Changes(game));
    }

    [Fact]
    public async Task ASpell_IsSetTheSameWay()
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");

        foreach (var (typed, percent) in new[] { ("\"magic missile\"", 10), ("'Magic Missile'", 20), ("magic-missile", 30), ("32", 40) })
        {
            await game.Type(freya, $"skillset thor {typed} {percent}");

            Assert.Equal(percent, State(thor).GetProficiency(MagicMissile));
            Assert.Single(State(thor).Abilities.Proficiencies);
        }

        Assert.Equal(4, freya.Lines().Count);
    }

    [Fact]
    public async Task Me_IsWhoeverTypesIt_AndSoIsTheirOwnName()
    {
        var game = Game();
        var freya = Player(game, "Freya");

        await game.Type(freya, "skillset me dodge 75");
        await game.Type(freya, "skillset ME dodge 76");
        await game.Type(freya, "skillset freya dodge 77");

        Assert.Equal(
            [
                "You set Freya's dodge to 75% (was 0%).", "You set Freya's dodge to 76% (was 75%).",
                "You set Freya's dodge to 77% (was 76%)."
            ],
            freya.Lines());
        Assert.Equal(77, State(freya).GetProficiency(Dodge));
    }

    [Fact]
    public async Task Self_IsACharactersName()
    {
        var game = Game();
        var freya = Player(game, "Freya");

        await game.Type(freya, "skillset self dodge 60");
        Assert.Equal(["No player called 'self' is in the game."], freya.Lines());

        var self = Player(game, "Self", Hall);
        await game.Type(freya, "skillset self dodge 60");

        Assert.Equal(60, State(self).GetProficiency(Dodge));
        Assert.Empty(State(freya).Abilities.Proficiencies);
    }

    /// <summary>A magic-user can't learn backstab, and nobody learns magic missile to 100%.</summary>
    [Fact]
    public async Task AGrant_TakesNoNoticeOfClassOrCap()
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor", level: 1);

        await game.Type(freya, "skillset thor backstab 100");
        await game.Type(freya, "skillset thor 32 100");

        Assert.Equal(
            (100, 100), (State(thor).GetProficiency(new SkillId(315)), State(thor).GetProficiency(MagicMissile)));
    }

    [Fact]
    public async Task APlannedAbility_IsSet_WithAWarningToTheAdministratorOnly()
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");

        await game.Type(freya, "skillset thor tumble 75");

        Assert.Equal(
            ["You set Thor's tumble to 75% (was 0%).", "Warning: tumble is planned, so nobody can use it for now."],
            freya.Lines());
        Assert.Equal(75, State(thor).GetProficiency(new SkillId(338)));
        Assert.Empty(thor.Lines());
    }

    [Theory]
    [InlineData(" abc", WholeNumber)]
    [InlineData(" 75.5", WholeNumber)]
    [InlineData(" -10", WholeNumber)]
    [InlineData(" +10", WholeNumber)]
    [InlineData(" 101", WholeNumber)]
    [InlineData(" 150", WholeNumber)]
    [InlineData(" 99999999999", WholeNumber)]
    [InlineData(" 50 60", WholeNumber)]
    public async Task ABadProficiency_ChangesNothing_AndAsksForNoSave(string proficiency, string why)
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");
        State(thor).SetProficiency(Dodge, 75);

        await game.Type(freya, $"skillset Thor dodge{proficiency}");

        Assert.Equal([why], freya.Lines());
        AssertUnchanged(game, freya, thor);
    }

    [Theory]
    [InlineData("mag", "There is no skill or spell 'mag'.")]
    [InlineData("bs", "There is no skill or spell 'bs'.")]
    [InlineData("9999", "There is no skill or spell '9999'.")]
    [InlineData("0304", "There is no skill or spell '0304'.")]
    [InlineData("\"\"", "There is no skill or spell ''.")]
    public async Task AnythingButAFullNameSlugOrNumber_IsRefused(string ability, string why)
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");
        State(thor).SetProficiency(Dodge, 75);

        await game.Type(freya, $"skillset Thor {ability} 50");

        Assert.StartsWith(why, Assert.Single(freya.Lines()));
        AssertUnchanged(game, freya, thor);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task FromNoneToAll_IsAccepted(int percent)
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");
        State(thor).SetProficiency(Dodge, 75);

        await game.Type(freya, $"skillset Thor dodge {percent}");

        Assert.Equal([$"You set Thor's dodge to {percent}% (was 75%)."], freya.Lines());
        Assert.Equal(percent, State(thor).GetProficiency(Dodge));
        Assert.True(State(thor).SaveRequested);
    }

    /// <summary>Not a mob, nor the start of a name, nor one who left, whose last save may already have been taken.</summary>
    [Fact]
    public async Task OnlyAPlayerInTheGame_IsFound()
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");
        State(thor).SetProficiency(Dodge, 75);
        Guard();

        foreach (var name in new[] { "guard", "Tho", "Loki" })
        {
            await game.Type(freya, $"skillset {name} dodge 50");
            Assert.Equal([$"No player called '{name}' is in the game."], freya.Lines());
        }

        game.Leave(thor);
        await game.Type(freya, "skillset Thor dodge 50");

        Assert.Equal(["No player called 'Thor' is in the game."], freya.Lines());
        AssertUnchanged(game, freya, thor);
    }

    [Theory]
    [InlineData("skillset")]
    [InlineData("skillset thor")]
    [InlineData("skillset thor \"second attack 75")]
    [InlineData("skillset thor dodge")]
    [InlineData("skillset thor \"second attack\"")]
    [InlineData("skillset unfair-fight 100")]
    [InlineData("skillset \"unfair fight\" 100")]
    [InlineData("skillset 'unfair fight' 100")]
    public async Task WithoutWhomWhatAndHowWell_ItSaysHow(string line)
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");
        State(thor).SetProficiency(Dodge, 75);

        await game.Type(freya, line);

        Assert.Equal(
            [
                "Usage: skillset <online-player|me> <ability> <proficiency>",
                "The ability is a skill's or spell's full name, slug or number. Put a name of several words in quotes: " +
                "skillset me \"second attack\" 75. Write a quote inside them twice."
            ],
            freya.Lines());
        AssertUnchanged(game, freya, thor);
    }

    [Theory]
    [InlineData("unfair-fight")]
    [InlineData("\"unfair fight\"")]
    public async Task WithThePlayerFirst_UnfairFightIsSet(string ability)
    {
        var game = Game();
        var freya = Player(game, "Freya");

        await game.Type(freya, $"skillset me {ability} 100");

        Assert.Equal(["You set Freya's unfair fight to 100% (was 0%)."], freya.Lines());
        Assert.Equal(100, State(freya).GetProficiency(new SkillId(363)));
    }

    [Theory]
    [InlineData("\"second attack\"75")]
    [InlineData("'second attack'75")]
    [InlineData("\"second attack\"\"75")]
    public async Task AProficiencyRightAfterTheQuotes_ChangesNothing_AndAsksForNoSave(string arguments)
    {
        var game = Game();
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");
        State(thor).SetProficiency(Dodge, 75);

        await game.Type(freya, $"skillset Thor {arguments}");

        Assert.Equal("Usage: skillset <online-player|me> <ability> <proficiency>", freya.Lines()[0]);
        Assert.Equal(0, State(thor).GetProficiency(SecondAttack));
        AssertUnchanged(game, freya, thor);
    }

    [Theory]
    [InlineData("\"Dragon's \"\"Breath\"\"\"")]
    [InlineData("'dragon''s \"breath\"'")]
    public async Task AQuoteInAName_IsWrittenTwice(string typed)
    {
        var breath = new SpellId(900);
        var lookup = new AbilityLookup(
            new AbilityCatalog<SkillId>([]),
            new AbilityCatalog<SpellId>([new(breath, "dragons-breath", "Dragon's \"Breath\"", AbilityStatus.Active)]));
        var game = new TestGame(
            _world, new FixedRandom(1), admin: true, configure: services => services.AddSingleton(lookup));
        _disposables.Add(game);
        var freya = Player(game, "Freya");
        var thor = Player(game, "Thor");

        await game.Type(freya, $"skillset Thor {typed} 75");

        Assert.Equal(["You set Thor's Dragon's \"Breath\" to 75% (was 0%)."], freya.Lines());
        Assert.Equal(75, State(thor).GetProficiency(breath));
        Assert.True(State(thor).SaveRequested);
    }

    /// <summary>A short form of a skill's word is the player's own alias. The start of a spell's name works for all.</summary>
    [Fact]
    public async Task PlayersAliasesAndAbbreviations_StillWork()
    {
        var game = Game();
        var freya = Player(game, "Freya", level: 30);
        var guard = Guard();
        await game.Type(freya, "skillset me backstab 100");
        await game.Type(freya, "skillset me 32 100");
        freya.Lines();

        await game.Type(freya, "bs guard");
        Assert.DoesNotContain("You need to wield a weapon to make it a success.", freya.Lines());

        await game.Type(freya, "alias bs backstab");
        freya.Lines();
        await game.Type(freya, "bs guard");
        Assert.Equal(["You need to wield a weapon to make it a success."], freya.Lines());

        await game.Type(freya, "cast 'mag' guard");
        Assert.True(guard.HitPoints < guard.MaxHitPoints);
    }

    /// <summary>Every ability the content defines, playable or not, by each of the three ways to say it.</summary>
    [Fact]
    public void TheLookup_FindsEveryAbilityOfTheContent()
    {
        var game = Game();
        var lookup = game.Service<AbilityLookup>();
        var skills = game.Service<SkillMetadataRegistry>().Catalog.Entries;
        var spells = game.Service<SpellMetadataRegistry>().Catalog.Entries;
        Assert.Equal((88, 111), (skills.Count, spells.Count));

        Assert.All(skills, skill => AssertFound(skill.Id, skill.Id.Value, skill.Slug, skill.Name, skill.Status));
        Assert.All(spells, spell => AssertFound(spell.Id, spell.Id.Value, spell.Slug, spell.Name, spell.Status));

        void AssertFound(AbilityId id, int number, string slug, string name, AbilityStatus status)
        {
            var expected = new AbilityIdentity<AbilityId>(id, slug, name, status);
            foreach (var typed in new[] { number.ToString(), slug, name, name.ToUpperInvariant() })
            {
                Assert.True(expected == lookup.Find(typed), typed);
            }
        }
    }

    /// <summary>Startup refuses such content; the lookup alone still prefers no kind.</summary>
    [Fact]
    public void ANameOfBothASkillAndASpell_FindsNeither()
    {
        var lookup = new AbilityLookup(
            new AbilityCatalog<SkillId>([new(new SkillId(1), "a", "Shield", AbilityStatus.Active)]),
            new AbilityCatalog<SpellId>([new(new SpellId(2), "b", "shield", AbilityStatus.Planned)]));

        Assert.Null(lookup.Find("shield"));
        Assert.Equal("Shield", lookup.Find("1")?.Name);
        Assert.Equal("shield", lookup.Find("B")?.Name);
    }

    private static PlayerState State(TestConnection player) => player.Context.Player;

    private static IEnumerable<string> Changes(TestGame game) =>
        game.Log.GetSnapshot().Select(record => record.Message).Where(message => message.StartsWith("Freya set "));

    /// <summary>Thor still has only his 75% in dodge, Freya nothing, and nobody is saved for it.</summary>
    private static void AssertUnchanged(TestGame game, TestConnection freya, TestConnection thor)
    {
        Assert.Equal(75, State(thor).GetProficiency(Dodge));
        Assert.Single(State(thor).Abilities.Proficiencies);
        Assert.Empty(State(freya).Abilities.Proficiencies);
        Assert.False(State(thor).SaveRequested);
        Assert.False(State(freya).SaveRequested);
        Assert.Empty(Changes(game));
    }

    private TestGame Game(bool admin = true)
    {
        var game = new TestGame(_world, new FixedRandom(1), admin: admin);
        _disposables.Add(game);
        return game;
    }

    private TestConnection Player(TestGame game, string name, int room = Yard, byte level = 10)
    {
        var connection = game.Connect(new PlayerState(++_ids, name, room, level, "magic-user", "human", sex: Sex.Male)
        {
            MaxHitPoints = 100, HitPoints = 100, MaxMana = 100, Mana = 100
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
}
