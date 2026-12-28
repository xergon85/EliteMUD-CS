using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What you see with `skills` and `spells` (docs/intents/08-spells-and-skills.md; legacy do_practice, act.other.c:476,
/// practices, spec_procs.c:281, and how_good, spec_procs.c:67). The skills and spells are the content's.
/// </summary>
public sealed class SpellsAndSkillsCommandTests : IDisposable
{
    private const int Yard = 1;
    private const string NoClassLists = "What your class learns can't be shown yet.";

    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _player;

    public SpellsAndSkillsCommandTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Yard] = new(Yard, "Yard", "Gravel.", [])
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Yard] = [] },
            new Dictionary<int, List<ObjectInstance>> { [Yard] = [] },
            new List<ZoneDefinition>());
        _game = new TestGame(_world, new FixedRandom(1));
        _player = _game.Connect(new PlayerState(1, "Caster", Yard, level: 10, "magic-user", "human", sex: Sex.Male)
        {
            MaxHitPoints = 100, HitPoints = 100
        });
    }

    private PlayerState Player => _player.Context.Player;

    public void Dispose()
    {
        _player.Dispose();
        _game.Dispose();
    }

    // ===== 1. You see your spells =====

    [Fact]
    public async Task Spells_AreListedInTwoColumns_ByNumber_WithTheWordAndTheNumber()
    {
        Player.SetSpell(new SpellId(32), 100);
        Player.SetSpell(new SpellId(1), 95);

        Assert.Equal(
            [
                "These are the spells you know:",
                "  1 armor                 (excellent)  95% |  32 magic missile            (Superb) 100%"
            ],
            await Type("spells"));
    }

    [Fact]
    public async Task Spells_AreInTheOrderOfTheirNumbers_WhateverTheOrderOfTheData()
    {
        // The content's spells, the highest number first
        var outOfOrder = ContentLoader.LoadSpells(Path.Combine(RealWorld.RepositoryRoot, "content"))
            .OrderByDescending(spell => spell.Key)
            .ToDictionary();

        using var game = new TestGame(_world, new FixedRandom(1), spells: outOfOrder);
        using var caster = game.Connect(new PlayerState(2, "Other", Yard, level: 10, "magic-user", "human", sex: Sex.Male));
        foreach (var spell in new[] { new SpellId(32), new SpellId(16), new SpellId(1) })
        {
            caster.Context.Player.SetSpell(spell, 50);
        }

        await game.Type(caster, "spells");

        Assert.Equal(
            [
                "These are the spells you know:",
                "  1 armor                   (average)  50% |  16 cure light              (average)  50%",
                " 32 magic missile           (average)  50%"
            ],
            caster.Lines());
    }

    /// <summary>A spell the content doesn't define is remembered, but there is nothing to show for it.</summary>
    [Fact]
    public async Task Spells_ASpellTheContentDoesntDefine_IsNotListed()
    {
        Player.SetSpell(new SpellId(999), 80);
        Player.SetSpell(new SpellId(32), 100);

        Assert.Equal(
            [
                "These are the spells you know:",
                " 32 magic missile            (Superb) 100%"
            ],
            await Type("spells"));
    }

    [Fact]
    public async Task Spells_InLegacysColours()
    {
        Player.SetSpell(new SpellId(1), 95);

        await _game.Type(_player, "spells");

        Assert.Equal(
            Colours("#wThese are the spells you know:#N\r\n#y  1 #rarmor                #b (excellent)  95%#N\r\n"),
            _player.Text());
    }

    [Fact]
    public async Task Spells_AnOddOneOut_EndsTheLastLine()
    {
        Player.SetSpell(new SpellId(1), 50);
        Player.SetSpell(new SpellId(3), 60);
        Player.SetSpell(new SpellId(16), 30);

        Assert.Equal(
            [
                "These are the spells you know:",
                "  1 armor                   (average)  50% |   3 bless                      (fair)  60%",
                " 16 cure light                  (bad)  30%"
            ],
            await Type("spells"));
    }

    // ===== 2. You see all your skills =====

    [Fact]
    public async Task Skills_AreAllListed_ByNumber_WithTheWordAndTheNumber()
    {
        foreach (var (skill, percent) in new (SkillId, byte)[]
        {
            (new SkillId(323), 90), (new SkillId(324), 50), (new SkillId(315), 100), (new SkillId(325), 5),
            (new SkillId(333), 15), (new SkillId(318), 30), (new SkillId(328), 60), (new SkillId(338), 75),
            (new SkillId(304), 83), (new SkillId(326), 70), (new SkillId(327), 40),
            (new SkillId(317), 96)
        })
        {
            Player.SetSkill(skill, percent);
        }

        Assert.Equal(
            [
                "These are the skills you know:",
                "second attack           (very good)  83% | backstab                   (Superb) 100%",
                "dual wield                 (Superb)  96% | dodge                         (bad)  30%",
                "kick                    (excellent)  90% | bash                      (average)  50%",
                "rescue                      (awful)   5% | third attack                 (fair)  70%",
                "fourth attack                 (bad)  40% | parry                        (fair)  60%",
                "track                        (poor)  15% | tumble*                      (good)  75%"
            ],
            await Type("skills"));
    }

    // ===== 3. The words are legacy's =====

    [Theory]
    [InlineData(1, "(awful)")]
    [InlineData(10, "(awful)")]
    [InlineData(11, "(poor)")]
    [InlineData(20, "(poor)")]
    [InlineData(21, "(bad)")]
    [InlineData(40, "(bad)")]
    [InlineData(41, "(average)")]
    [InlineData(55, "(average)")]
    [InlineData(56, "(fair)")]
    [InlineData(70, "(fair)")]
    [InlineData(71, "(good)")]
    [InlineData(80, "(good)")]
    [InlineData(81, "(very good)")]
    [InlineData(85, "(very good)")]
    [InlineData(86, "(excellent)")]
    [InlineData(95, "(excellent)")]
    [InlineData(96, "(Superb)")]
    [InlineData(100, "(Superb)")]
    public async Task TheWords_AreLegacys(byte percent, string word)
    {
        Player.SetSkill(new SkillId(323), percent);
        Player.SetSpell(new SpellId(1), percent);

        Assert.EndsWith($" {word} {percent,3}%", (await Type("skills"))[1]);
        Assert.EndsWith($" {word} {percent,3}%", (await Type("spells"))[1]);
    }

    // ===== 4. Nothing known =====

    [Fact]
    public async Task NoSkillsKnown_ShowsTheHeadingAlone()
    {
        Player.SetSpell(new SpellId(1), 50);

        Assert.Equal(["These are the skills you know:"], await Type("skills"));
    }

    [Fact]
    public async Task NoSpellsKnown_ShowsTheHeadingAlone()
    {
        Player.SetSkill(new SkillId(323), 50);

        Assert.Equal(["These are the spells you know:"], await Type("spells"));
    }

    // ===== 5. `i` waits for the class tables =====

    [Theory]
    [InlineData("skills i")]
    [InlineData("spells i")]
    [InlineData("skill info")]
    [InlineData("spells I")]
    public async Task TheClassLists_AreNotThereYet(string line)
    {
        Player.SetSkill(new SkillId(323), 50);
        Player.SetSpell(new SpellId(1), 50);

        Assert.Equal([NoClassLists], await Type(line));
    }

    // ===== 6. It works in a fight, asleep and during a wait =====

    [Theory]
    [InlineData("skills", "These are the skills you know:")]
    [InlineData("skill", "These are the skills you know:")]
    [InlineData("spells", "These are the spells you know:")]
    public async Task ItWorks_InAFight_Asleep_AndDuringAWait(string line, string heading)
    {
        Player.Position = Position.Sleeping;
        Assert.Equal([heading], await Type(line));

        Player.Position = Position.Fighting;
        Player.Fighting = Rat();
        Player.Wait(1);
        Assert.Equal([heading], await Type(line));
    }

    private async Task<IReadOnlyList<string>> Type(string line)
    {
        await _game.Type(_player, line);
        return _player.Lines();
    }

    private static string Colours(string text) => EliteMud.Server.ColorTranslator.TranslateColors(text);

    private MobInstance Rat()
    {
        var mob = new MobInstance(2, new MobDefinition(
            100, "rat", "a rat", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, Yard);
        return mob;
    }
}
