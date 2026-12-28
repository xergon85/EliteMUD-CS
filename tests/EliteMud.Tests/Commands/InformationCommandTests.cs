using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
namespace EliteMud.Tests.Commands;

/// <summary>
/// The exact text the information commands show, colors and line endings included, under every name they answer to.
/// </summary>
public sealed class InformationCommandTests : IDisposable
{
    private const int Temple = 1;

    private readonly TestGame _game;
    private readonly TestConnection _hero;
    private readonly TestConnection _other;

    public InformationCommandTests()
    {
        var world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Temple] = new(Temple, "Temple", "Marble.", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Temple] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Temple] = new() },
            new List<ZoneDefinition>());
        _game = new TestGame(world);
        _hero = _game.Connect(new PlayerState(1, "Hero", Temple, level: 10, "warrior", "human", sex: Sex.Male)
        {
            Experience = 5000,
            Gold = 42,
            HitPoints = 80,
            MaxHitPoints = 100,
            Mana = 50,
            MaxMana = 60,
            Movement = 70,
            MaxMovement = 90,
            ArmorClass = 100,
            Title = "the Brave"
        });
        _other = _game.Connect(new PlayerState(2, "Adept", Temple, level: 7, "warrior", "human", sex: Sex.Female)
        {
            Title = "the Quiet"
        });
        world.Population.Enter(new MobInstance(1, new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 100, 40, 0, new List<MobAttack>(), null)), Temple);
    }

    public void Dispose()
    {
        _hero.Dispose();
        _other.Dispose();
        _game.Dispose();
    }

    private PlayerState Hero => _hero.Context.Player;

    [Fact]
    public Task Who() => Shows("who", """
            #rPlayers
            -------#N
            [#Y 7#N #BWa#N] #CAdept#N the Quiet
            [#Y10#N #BWa#N] #CHero#N the Brave

            #N2 visible characters displayed.
            """);

    [Theory]
    [InlineData("score")]
    [InlineData("sc")]
    public Task Score(string line) => Shows(line, """
            You are #BHero#N#C the Brave#N (#Rlevel 10#N).
            You are a 17 year old Human.
            You have #R80#N(#G100#N) hp, #C50#N(#B60#N) mana and #Y70#N(#G90#N) movement points.
            You are #Bneutral#N.
            You have scored #G5000#N exp, and have #B42#N gold coins.
            You need #R16333#N exp to reach your next level.
            You have been playing for 0 days and 0 hours.
            You are not carrying anything.
            You have nothing in your inventory and no items equipped.
            #BYou are standing.#N


            """);

    [Theory]
    [InlineData("stat")]
    [InlineData("st")]
    public Task Stat(string line)
    {
        Bless();
        return Shows(line, """
            Level #R10#N - #CHero the Brave#N -
            #G17 year old male human warrior player#N
            Str: [#C16#N]  Int: [#C16#N]  Wis: [#C16#N]  Dex: [#C16#N]  Con: [#C16#N]  Cha: [#C16#N]
            AC[#R80/10#N  Mod: #w-20/10#N (#wSpell#N)] Hitroll[#R2#N  Mod: #w2#N (#wSpell#N)] Damroll[#R0#N] THAC0[#R17#N]
            Saves[Physical: #R0#N / Mental: #R0#N / Magic: #R0#N / Poison: #R0#N] Magic Resistance[#R0#N]
            Clan[#BNone#N] ClanLevel[#B0#N] Hometown[#BMidgaard#N] Pracs[#B0#N]
            Worships[#bNone#N]
            Magic: (6 hours)    #Cbless#N
            Magic: (1 hour)    #Carmor#N


            """);
    }

    [Theory]
    [InlineData("inventory")]
    [InlineData("inv")]
    [InlineData("i")]
    public Task Inventory(string line)
    {
        Hero.AddToInventory(Item(1, 10, "a loaf of bread"));
        Hero.AddToInventory(Item(2, 10, "a loaf of bread"));
        Hero.AddToInventory(Item(3, 11, "a #Rred#N candle"));
        return Shows(line, """
            You are carrying:
                 a #Rred#N candle
            ( 2) a loaf of bread

            """);
    }

    [Fact]
    public Task Inventory_Empty() => Shows("inventory", "You are not carrying anything.\n");

    [Theory]
    [InlineData("equipment")]
    [InlineData("eq")]
    public Task Equipment(string line)
    {
        Hero.Equip(Item(1, 12, "a steel helmet"), EquipmentSlot.Head);
        Hero.Equip(Item(2, 13, "a long sword"), EquipmentSlot.Wield);
        return Shows(line, """
            You are using:
              <Head           > a steel helmet
              <Wielded        > a long sword

            """);
    }

    [Fact]
    public Task Equipment_Empty() => Shows("equipment", "You are not wearing or wielding anything.\n");

    [Theory]
    [InlineData("affects")]
    [InlineData("aff")]
    public Task Affects(string line)
    {
        Bless();
        return Shows(line, """
            #GAffects:#N

            #CSpell:#N Bless
              #YModifies:#N Hit Roll by +2
              #BDuration:#N 6 hours

            #CSpell:#N Armor
              #YModifies:#N Armor Class by -20
              #BDuration:#N 1 hour

            """);
    }

    [Fact]
    public Task Affects_None() => Shows("affects", "You are not affected by any spells.\n");

    [Theory]
    [InlineData("consider rat")]
    [InlineData("con RAT")]
    public Task Consider(string line) => Shows(line, """
            Your victim is about evenly armored with you.
            Your victim lacks your vigor.
            Easy.

            """);

    [Theory]
    [InlineData("consider")]
    [InlineData("consider dragon")]
    public Task Consider_NobodyLikeThat(string line) => Shows(line, "Consider killing who?\n");

    /// <summary>Information is free: these work while the player has to wait after an action.</summary>
    [Fact]
    public async Task TheyWorkDuringWaitState()
    {
        Hero.WaitState = 10;

        foreach (var line in new[] { "who", "score", "inventory", "equipment", "affects", "consider" })
        {
            await _game.Type(_hero, line);

            Assert.DoesNotContain("You must wait", _hero.Text());
        }
    }

    private void Bless()
    {
        Hero.AddAffect(new Affect
        {
            Source = TestAffects.BlessSource, Name = "Bless", Modifiers = [new StatModifier<Hitroll>(2)], DurationHours = 6,
            InvocationLevel = 10
        });
        Hero.AddAffect(TestAffects.Armor(hours: 1));
    }

    private static ObjectInstance Item(int instanceId, int id, string name) =>
        new(instanceId, new ObjectDefinition(
            id, name, name, $"{name} lies here.", "", "Other", new List<string>(), new List<string>(), null,
            new List<int>(), 1, 1, new List<IStatModifier>()));

    // Only the player who typed it sees anything; expected text is written with the game's #X color codes
    private async Task Shows(string line, string expected)
    {
        await _game.Type(_hero, line);

        Assert.Equal(ColorTranslator.TranslateColors(expected.ReplaceLineEndings("\r\n")), _hero.Text());
        Assert.Empty(_other.Text());
    }
}
