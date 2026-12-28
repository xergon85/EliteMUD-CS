using System.Diagnostics;
using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Skills;
using EliteMud.Tests.Spells;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Session;

/// <summary>
/// What skillset sets is in the database after the next tick, without the player leaving and without an autosave
/// (legacy save_char in do_skillset), and is there when they come back.
/// </summary>
public sealed class SkillsetPersistenceTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-skillset-");
    private readonly BuffFixture _fixture = new();
    private readonly SkillContent _content = new();
    private readonly List<IDisposable> _disposables = [];
    private readonly int _thor;

    public SkillsetPersistenceTests()
    {
        using var database = Database();
        database.Database.EnsureCreated();
        var account = new Account { Username = "owner", PasswordHash = "secret" };
        database.Accounts.Add(account);
        database.SaveChanges();
        var thor = new Character
        {
            AccountId = account.AccountId, Name = "Thor", Race = "human", CharacterClass = "cleric", Sex = "Male",
            Level = 30, RoomId = BuffFixture.Yard, HitPoints = 100, MaxHitPoints = 100, Mana = 100, MaxMana = 100,
            Movement = 100, MaxMovement = 100, CreatedAt = DateTime.UtcNow
        }.WithSkill(318, 75).WithSkill(334, 10).WithSkill(999, 50);
        database.Characters.Add(thor);
        database.SaveChanges();
        _thor = thor.CharacterId;
    }

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _fixture.Dispose();
        _content.Dispose();
        _folder.Delete(recursive: true);
    }

    [Fact]
    public async Task EachChange_IsSavedAtTheNextTick_AndIsThereAfterReconnecting()
    {
        var game = Game();
        var (freya, thor) = Connect(game);

        await game.Type(freya, "skillset thor \"magic missile\" 60");
        Tick(game);
        await EventuallyAsync(() => Stored().AbilityRows() == "skill 318 75%, skill 334 10%, skill 999 50%, spell 32 60%");

        await game.Type(freya, "skillset thor track 70");
        Tick(game);
        await EventuallyAsync(() => Stored().AbilityRows() ==
            "skill 318 75%, skill 333 70%, skill 334 10%, skill 999 50%, spell 32 60%");

        game.Leave(thor);
        var back = Load(game);
        Assert.Equal(60, back.GetProficiency(new SpellId(32)));
        Assert.Equal(70, back.GetProficiency(new SkillId(333)));
    }

    [Fact]
    public async Task PlannedAndDisabledAbilities_KeepWhatTheyWereSetTo_AndStayUnusable()
    {
        var spells = SpellTree.Shipped();
        spells.Spell(3)["status"] = "disabled";
        var game = Game(_content.Folder(SkillTree.Shipped(), zones: false, spells: spells));
        var (freya, thor) = Connect(game);

        await game.Type(freya, "skillset thor tumble 75");
        await game.Type(freya, "skillset thor 334 80");
        await game.Type(freya, "skillset thor bless 85");
        Assert.Equal(
            [
                "You set Thor's tumble to 75% (was 0%).", "Warning: tumble is planned, so nobody can use it for now.",
                "You set Thor's hunt to 80% (was 10%).", "Warning: hunt is planned, so nobody can use it for now.",
                "You set Thor's bless to 85% (was 0%).", "Warning: bless is disabled, so nobody can use it for now."
            ],
            freya.Lines());
        Tick(game);
        await EventuallyAsync(() => Stored().AbilityRows() ==
            "skill 318 75%, skill 334 80%, skill 338 75%, skill 999 50%, spell 3 85%");
        game.Leave(thor);

        var back = Load(game);
        Assert.Equal((75, 80, 85), (back.GetProficiency(new SkillId(338)), back.GetProficiency(new SkillId(334)),
            back.GetProficiency(new SpellId(3))));
        var again = Connect(game, back);
        await game.Type(again, "cast 'bless'");
        Assert.Equal(["Sim Sala Bim Bam Bom???"], again.Lines());
        Assert.False(game.Service<SkillRegistry>().IsAvailable(new SkillId(338)));
        Assert.False(game.Service<SkillRegistry>().IsAvailable(new SkillId(334)));
    }

    /// <summary>Thor's save knows a skill 999, which the content doesn't define.</summary>
    [Fact]
    public async Task WhatIsRefused_AsksForNoSave_AndLeavesTheSaveAsItWas()
    {
        var game = Game();
        var (freya, thor) = Connect(game);
        var before = Stored().AbilityRows();

        foreach (var refused in new[] { "999 60", "dodge", "dodge abc", "dodge 75.5", "dodge -10", "dodge 150", "mag 5" })
        {
            await game.Type(freya, $"skillset thor {refused}");
            Assert.Equal(refused == "dodge" ? 2 : 1, freya.Lines().Count); // without a percentage, the two lines of how
            Assert.False(thor.Context.Player.SaveRequested);
            Assert.Equal(75, thor.Context.Player.GetProficiency(new SkillId(318)));
        }

        Assert.True(await game.Service<CharacterSaveQueue>().QueueSaveAndWaitAsync(thor.Context.Player));
        Assert.Equal(before, Stored().AbilityRows());
        game.Leave(thor);
        Assert.Equal(75, Load(game).GetProficiency(new SkillId(318)));
    }

    private static void Tick(TestGame game) =>
        game.Service<GameTickService>().ProcessRequestedSaves(CancellationToken.None);

    private TestGame Game(string? content = null)
    {
        var game = new TestGame(_fixture.World, new Ai.FixedRandom(50), admin: true, content: content,
            configure: services => services
                .AddDbContext<EliteMudDbContext>(options => options.UseSqlite(Source))
                .AddScoped<ICharacterRepository>(provider =>
                    new CharacterRepository(provider.GetRequiredService<EliteMudDbContext>())));
        _disposables.Add(game);
        return game;
    }

    private (TestConnection Freya, TestConnection Thor) Connect(TestGame game) =>
        (Connect(game, new PlayerState(1000, "Freya", BuffFixture.Yard, level: 5, "cleric", "human", sex: Sex.Male)),
            Connect(game, Load(game)));

    private TestConnection Connect(TestGame game, PlayerState player)
    {
        var connection = game.Connect(player);
        _disposables.Insert(0, connection);
        return connection;
    }

    private PlayerState Load(TestGame game) => CharacterMapper.ToPlayerState(
        Stored(), _fixture.World, AffectDefinitions.Of(game.Service<SpellRegistry>()), NullLogger.Instance);

    private Character Stored()
    {
        using var database = Database();
        return database.Characters.AsNoTracking().Include(character => character.Abilities)
            .Single(character => character.CharacterId == _thor);
    }

    private string Source => $"Data Source={Path.Combine(_folder.FullName, "elitemud.db")}";

    private EliteMudDbContext Database() =>
        new(new DbContextOptionsBuilder<EliteMudDbContext>().UseSqlite(Source).Options);

    private static async Task EventuallyAsync(Func<bool> condition)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(waited.Elapsed < Timeout, "It wasn't saved in time");
            await Task.Delay(10);
        }
    }
}
