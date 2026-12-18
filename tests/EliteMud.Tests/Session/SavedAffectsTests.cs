using System.Text.Json;
using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Isolation;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Session;

/// <summary>
/// A character's affects survive a logout as one entry per source with one timer, rebuilt from today's definitions;
/// old saves of one row per bonus still load, and what can't be used is kept as it was (docs/intents/23-active-affects.md).
/// </summary>
public sealed class SavedAffectsTests : IDisposable
{
    private const int Room = 1;

    /// <summary>
    /// A save from before this change, as CharacterMapper wrote it then: bless's two rows in the other order, the first
    /// without a Source and the second with a null one, then armor.
    /// </summary>
    private const string OldArmorAndBless =
        """[{"Type":16,"Location":22,"Modifier":5,"DurationHours":5,"ToCharMessage":null,"ToRoomMessage":null,"WearOffMessage":null},""" +
        """{"Type":16,"Location":18,"Modifier":2,"DurationHours":5,"Source":null,"ToCharMessage":"You feel righteous.","ToRoomMessage":null,"WearOffMessage":"You feel less righteous."},""" +
        """{"Type":15,"Location":17,"Modifier":-20,"DurationHours":12,"Source":"armor","ToCharMessage":"You feel someone protecting you.","ToRoomMessage":null,"WearOffMessage":"You feel less protected."}]""";

    private const string ArmorWithAnInvalidDuration =
        """{"Type":15,"Location":17,"Modifier":-20,"DurationHours":"invalid"}""";

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private readonly EffectiveStats _stats = new(RulesContent.Empty);
    private FakeLogger _log = new();

    public SavedAffectsTests()
    {
        var rooms = new[] { new RoomDefinition(Room, "Yard", "Gravel.", new List<ExitDefinition>()) };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(), new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    private static IAffectDefinition Armor => TestAffects.Definitions.Find(TestAffects.ArmorSource)!;

    private static IAffectDefinition Bless => TestAffects.Definitions.Find(TestAffects.BlessSource)!;

    // ===== Scenario 3: expiry =====

    /// <summary>Saved in its last hour, an affect loads with its bonuses and ends at the next tick.</summary>
    [Fact]
    public void ABlessSavedAt0Hours_LoadsWhole_AndEndsAtTheNextTick()
    {
        var character = Character(null);
        var player = Load(character);
        player.AddAffect(Bless.Give(10, AffectOrigin.Cast(new SpellId(3))));
        player.Affects[0].DurationHours = 0;
        Save(character, player);

        var loaded = Load(character);

        Assert.Equal((2, 5), (_stats.Read<Hitroll>(loaded).Value, _stats.Read<SavingMagic>(loaded).Value));
        Assert.Equal(TestAffects.BlessSource, Assert.Single(loaded.TickAffects()).Source);
        Assert.Empty(loaded.Affects);
        Assert.Empty(loaded.TickAffects());
        Assert.Empty(Warnings());
    }

    /// <summary>An old row below 0 hours had worn off, in either format: it loads as nothing, without a word.</summary>
    [Theory]
    [InlineData("""[{"Type":15,"Location":17,"Modifier":-20,"DurationHours":-1}]""")]
    [InlineData("""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":1},"Hours":-1}]}""")]
    public void AnAffectBelow0Hours_StaysWornOff(string saved)
    {
        var character = Character(saved);

        Assert.Empty(Load(character).Affects);
        Assert.Empty(Warnings());
        Save(character, Load(character));
        Assert.Null(character.Affects);
    }

    // ===== Scenario 4: real old shapes =====

    /// <summary>
    /// Old bless rows in any order are one bless, type 16 being bless and not cure light (spell 16), and type 15 armor,
    /// not cure critic (spell 15). The next save has one entry per source, its time, and nothing copied.
    /// </summary>
    [Fact]
    public void AnOldSave_LoadsOneAffectPerSpell_AndSavesOneTimerEach()
    {
        var character = Character(OldArmorAndBless);

        var player = Load(character);

        AssertArmorAndBless(player, armorHours: 12, blessHours: 5);
        Assert.Empty(Warnings());
        Save(character, player);
        Assert.Equal(
            """{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5},{"Source":{"Kind":"spell","Id":1},"Hours":12}]}""",
            character.Affects);

        var reloaded = Load(character);
        AssertArmorAndBless(reloaded, armorHours: 12, blessHours: 5);
        reloaded.TickAffects();
        AssertArmorAndBless(reloaded, armorHours: 11, blessHours: 4);
        Save(character, reloaded);
        AssertArmorAndBless(Load(character), armorHours: 11, blessHours: 4);
        Assert.Empty(Warnings());
    }

    /// <summary>
    /// If either old bless row is still on, bless comes back whole with the longest time either had; rows that don't
    /// make a pair, or have different times, are warned about. Rows below 0 had worn off.
    /// </summary>
    [Theory]
    [InlineData(2, 5, 5, "has rows with different times left; restored with the longest, 5 hours")]
    [InlineData(5, 2, 5, "has rows with different times left; restored with the longest, 5 hours")]
    [InlineData(5, null, 5, "has 1 of the 2 bonuses it had; restored whole")]
    [InlineData(null, 5, 5, "has 1 of the 2 bonuses it had; restored whole")]
    [InlineData(0, null, 0, "has 1 of the 2 bonuses it had; restored whole")]
    [InlineData(-1, 3, 3, "has 1 of the 2 bonuses it had; restored whole")]
    [InlineData(-1, -1, null, null)]
    public void OldBlessRows_ComeBackAsOneWholeBless(int? hitroll, int? saves, int? hours, string? warning)
    {
        var rows = new List<string>();
        if (hitroll is { } hitrollHours)
        {
            rows.Add($$"""{"Type":16,"Location":18,"Modifier":2,"DurationHours":{{hitrollHours}}}""");
        }

        if (saves is { } savesHours)
        {
            rows.Add($$"""{"Type":16,"Location":22,"Modifier":5,"DurationHours":{{savesHours}}}""");
        }

        var character = Character($"[{string.Join(",", rows)}]");
        var player = Load(character);

        if (hours is null)
        {
            Assert.Empty(player.Affects);
        }
        else
        {
            var bless = Assert.Single(player.Affects);
            Assert.Equal([("hitroll", 2), ("saving_magic", 5)], TestAffects.Bonuses(bless));
            Assert.Equal(hours, bless.DurationHours);
        }

        Assert.Equal(warning is null ? [] : [$"Affects: old type 16 (spell 3) {warning}"], Warnings());
        Save(character, player);
        _log = new FakeLogger();
        Load(character);
        Assert.Empty(Warnings());
    }

    /// <summary>Two hitroll rows are still only one of bless's two bonuses, and are warned about as that.</summary>
    [Fact]
    public void TwoOldRowsOfOneBonus_AreWarnedAboutAsOneBonusOfTwo()
    {
        var player = Load(Character(
            """[{"Type":16,"Location":18,"Modifier":2,"DurationHours":5},{"Type":16,"Location":18,"Modifier":2,"DurationHours":5}]"""));

        Assert.Equal([("hitroll", 2), ("saving_magic", 5)], TestAffects.Bonuses(Assert.Single(player.Affects)));
        Assert.Equal(["Affects: old type 16 (spell 3) has 1 of the 2 bonuses it had; restored whole"], Warnings());
    }

    /// <summary>A lone row at 0 hours is bless with both bonuses for one last tick.</summary>
    [Fact]
    public void ALoneOldBlessRowAt0_IsAWholeBlessForOneLastTick()
    {
        var player = Load(Character("""[{"Type":16,"Location":22,"Modifier":5,"DurationHours":0}]"""));

        Assert.Equal((2, 5), (_stats.Read<Hitroll>(player).Value, _stats.Read<SavingMagic>(player).Value));
        Assert.Single(player.TickAffects());
        Assert.Equal((0, 0), (_stats.Read<Hitroll>(player).Value, _stats.Read<SavingMagic>(player).Value));
    }

    /// <summary>The old flat armor code, 15, is armor class too.</summary>
    [Fact]
    public void OldFlatArmor_IsArmorClass()
    {
        var player = Load(Character("""[{"Type":15,"Location":15,"Modifier":-20,"DurationHours":3}]"""));

        Assert.Equal([("armor_class", -20)], TestAffects.Bonuses(Assert.Single(player.Affects)));
        Assert.Empty(Warnings());
    }

    // ===== Scenario 5: current balance =====

    /// <summary>
    /// Armor saved at −20 with 12 ticks left comes back at today's −30 for those 12 ticks, not today's duration, and
    /// costs nothing: no mana, no practice, no message, no caster.
    /// </summary>
    [Fact]
    public void ArmorComesBack_AtTodaysBalance_ForTheTicksItHadLeft()
    {
        var character = Character(null);
        var player = Load(character);
        player.AddAffect(Armor.Give(10, AffectOrigin.Cast(new SpellId(1))));
        player.Affects[0].DurationHours = 11; // 12 ticks: 11 down to 0, gone at the 12th
        Save(character, player);
        var balance = TestAffects.DefinitionsOf(Spells(armor: ("return -30", "return 99")));

        var loaded = Load(character, balance);

        Assert.Equal([("armor_class", -30)], TestAffects.Bonuses(Assert.Single(loaded.Affects)));
        Assert.Equal(11, loaded.Affects[0].DurationHours);
        Assert.Equal(100, loaded.Mana);
        Assert.Empty(loaded.GetAllSpells());
        for (var tick = 0; tick < 11; tick++)
        {
            Assert.Empty(loaded.TickAffects());
        }

        Assert.Equal(-30, _stats.Breakdown<ArmorClass>(loaded).Affects);
        Assert.Single(loaded.TickAffects());
        Assert.Empty(loaded.TickAffects());
        Assert.Empty(Warnings());
    }

    /// <summary>
    /// When armor's bonus depends on the level it was cast at, an old save, which holds no level, keeps its own amount
    /// (+7 here, though the player is level 20) until it ends or is cast again; a failed cast changes nothing.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALevelDependentBonus_WithoutItsLevel_KeepsItsSavedAmount_UntilItEndsOrIsCastAgain(bool castAgain)
    {
        var spells = Spells(armor: ("return level", "return 24"));
        var definitions = TestAffects.DefinitionsOf(spells);
        var character = Character("""[{"Type":15,"Location":17,"Modifier":7,"DurationHours":5}]""");
        character.Level = 20;

        var player = Load(character, definitions);

        Assert.Equal(7, _stats.Breakdown<ArmorClass>(player).Affects);
        Assert.Equal(
            ["Affects: old type 15 (spell 1) has no level for a bonus that depends on it; keeps its saved 7 until it ends or is given again"],
            Warnings());
        player.TickAffects();
        Save(character, player);
        Assert.Equal(
            """{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":1},"Hours":4,"Amounts":[{"Stat":"armor_class","Amount":7}]}]}""",
            character.Affects);
        player = Load(character, definitions);
        Assert.Equal((7, 4), (_stats.Breakdown<ArmorClass>(player).Affects, player.Affects[0].DurationHours));

        var game = new TestGame(_world, new FixedRandom(50), spells: spells);
        _disposables.Insert(0, game);
        var connection = game.Connect(player);
        _disposables.Insert(0, connection);
        player.SetSpell(new SpellId(1), 10); // 50 is more: lost concentration
        await game.Type(connection, "cast 'armor'");
        Assert.Equal(["You lost your concentration!"], connection.Lines());
        Assert.Equal((7, 4), (_stats.Breakdown<ArmorClass>(player).Affects, player.Affects[0].DurationHours));

        if (castAgain)
        {
            player.Level = 40;
            player.SetSpell(new SpellId(1), 100);
            player.WaitState = 0;
            await game.Type(connection, "cast 'armor'");
            Assert.Equal(40, _stats.Breakdown<ArmorClass>(player).Affects);
            Save(character, player);
            Assert.Equal( // its 4 hours renewed with a fresh 24: 14 (docs/intents/25-armor-and-bless.md)
                """{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":1},"Hours":14,"Level":40,"Origin":{"Kind":"cast","Id":1}}]}""",
                character.Affects);
            Assert.Equal(40, _stats.Breakdown<ArmorClass>(Load(character, definitions)).Affects);
        }
        else
        {
            for (var tick = 0; tick < 5; tick++)
            {
                player.TickAffects();
            }

            Assert.Equal(0, _stats.Breakdown<ArmorClass>(player).Affects);
            Save(character, player);
            Assert.Null(character.Affects);
        }
    }

    // ===== Scenario 6: origin and recovery =====

    /// <summary>
    /// What last gave an affect is kept with it: a potion, until a cast succeeds; a failed cast leaves it, and its time.
    /// It is saved as a kind and an id, and an affect with none still works.
    /// </summary>
    [Fact]
    public async Task TheOrigin_IsWhatLastGaveIt()
    {
        var game = new TestGame(_world, new FixedRandom(50));
        _disposables.Insert(0, game);
        var character = Character(null);
        var player = Load(character);
        var connection = game.Connect(player);
        _disposables.Insert(0, connection);
        player.AddAffect(Bless.Give(10, new AffectOrigin("potion", 3050)));
        player.TickAffects();

        player.SetSpell(new SpellId(3), 10);
        await game.Type(connection, "cast 'bless'");
        Assert.Equal((new AffectOrigin("potion", 3050), 5), (player.Affects[0].Origin, player.Affects[0].DurationHours));
        Save(character, player);
        Assert.Contains("""{"Kind":"potion","Id":3050}""", character.Affects);
        Assert.Equal(new AffectOrigin("potion", 3050), Load(character).Affects[0].Origin);

        player.SetSpell(new SpellId(3), 100);
        player.WaitState = 0;
        await game.Type(connection, "cast 'bless'");
        // Renewed: (5 + 6) / 2 (docs/intents/25-armor-and-bless.md)
        Assert.Equal((AffectOrigin.Cast(new SpellId(3)), 5), (player.Affects[0].Origin, player.Affects[0].DurationHours));
        Save(character, player);
        var loaded = Load(character);
        Assert.Equal(AffectOrigin.Cast(new SpellId(3)), loaded.Affects[0].Origin);
        Assert.Equal(2, _stats.Read<Hitroll>(loaded).Value);

        var old = Load(Character(OldArmorAndBless));
        Assert.All(old.Affects, affect => Assert.Null(affect.Origin));
        Assert.Equal(2, _stats.Read<Hitroll>(old).Value);
    }

    /// <summary>
    /// Armor whose definition the game doesn't have now grants nothing and keeps its time, while bless counts down;
    /// once the game has it again, armor is back for those 12 ticks, as it was.
    /// </summary>
    [Fact]
    public void AnAffectTheGameDoesntHave_IsKept_WithItsTimeFrozen_UntilItDoes()
    {
        const string armor = """{"Source":{"Kind":"spell","Id":1},"Hours":11,"Level":10}""";
        var character = Character(
            $$"""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5,"Level":10},{{armor}}]}""");
        var withoutArmor = new AffectDefinitions([Bless]);

        var player = Load(character, withoutArmor);

        Assert.Equal(
            ["Affects[1] (spell 1) is an affect the game doesn't have now; kept as it was, granting nothing, with its 11 hours"],
            Warnings());
        Assert.Equal(0, _stats.Breakdown<ArmorClass>(player).Affects);
        for (var tick = 0; tick < 3; tick++)
        {
            player.TickAffects();
        }

        Save(character, player);
        Assert.Equal(
            $$"""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":2,"Level":10},{{armor}}]}""",
            character.Affects);

        _log = new FakeLogger();
        var restored = Load(character);
        Assert.Empty(Warnings());
        Assert.Equal(-20, _stats.Breakdown<ArmorClass>(restored).Affects);
        var expired = new List<Affect>();
        for (var tick = 0; tick < 13; tick++)
        {
            expired.AddRange(restored.TickAffects().Where(affect => affect.Source == TestAffects.ArmorSource));
            Assert.Equal(tick < 11 ? -20 : 0, _stats.Breakdown<ArmorClass>(restored).Affects);
        }

        Assert.Single(expired);
    }

    /// <summary>
    /// Armor with a duration that isn't a number, beside a good bless, in an old and a new save, either way round: it is
    /// warned about at its index and field, grants nothing and is kept once as it was, through every save, also from the
    /// old format to the new. Bless counts down. Mended in the save, it is one armor, with nothing told.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AnEntryThatCantBeRead_IsKeptAsItWas_AndTheOthersWork(bool newFormat, bool armorFirst)
    {
        var broken = newFormat ? """{"Source":{"Kind":"spell","Id":1},"Hours":"invalid"}""" : ArmorWithAnInvalidDuration;
        var bless = newFormat
            ? """{"Source":{"Kind":"spell","Id":3},"Hours":5}"""
            : """{"Type":16,"Location":18,"Modifier":2,"DurationHours":5},{"Type":16,"Location":22,"Modifier":5,"DurationHours":5}""";
        var entries = armorFirst ? $"{broken},{bless}" : $"{bless},{broken}";
        var character = Character(newFormat ? $$"""{"Version":2,"Affects":[{{entries}}]}""" : $"[{entries}]");

        var player = Load(character);

        var index = armorFirst ? 0 : newFormat ? 1 : 2;
        Assert.Equal(
            [$"Affects[{index}] has \"{(newFormat ? "Hours" : "DurationHours")}\" \"invalid\", not a whole number; kept as it was, granting nothing"],
            Warnings());
        Assert.Equal(0, _stats.Breakdown<ArmorClass>(player).Affects);
        Assert.Equal(5, Assert.Single(player.Affects).DurationHours);
        player.TickAffects();
        Assert.Equal(4, player.Affects[0].DurationHours);
        Save(character, player);
        Assert.Equal(1, Occurrences(character.Affects!, broken));
        Save(character, Load(character));
        Assert.Equal(1, Occurrences(character.Affects!, broken));
        Assert.Equal(4, Load(character).Affects[0].DurationHours);

        character.Affects = character.Affects!.Replace("\"invalid\"", "11");
        _log = new FakeLogger();
        var mended = Load(character);

        Assert.Empty(Warnings());
        Assert.Equal(2, mended.Affects.Count);
        Assert.Equal((-20, 11), (_stats.Breakdown<ArmorClass>(mended).Affects,
            mended.Affects.Single(affect => affect.Source == TestAffects.ArmorSource).DurationHours));
        Save(character, mended);
        Assert.DoesNotContain("OldAffects", character.Affects);
        Assert.Equal(1, Occurrences(character.Affects!, "\"Id\":1}"));
    }

    /// <summary>Each entry of the wrong shape or of a wrong type is warned about at its field, and kept as it was.</summary>
    [Theory]
    [InlineData("42", "is 42, not an affect")]
    [InlineData("null", "is null, not an affect")]
    [InlineData("""{"Hours":5}""", "has no \"Source\"")]
    [InlineData("""{"Source":"spell 1","Hours":5}""", "has \"Source\" \"spell 1\", not a kind and an id")]
    [InlineData("""{"Source":{"Kind":"spell","Id":"1"},"Hours":5}""", "has \"Source\" {\"Kind\":\"spell\",\"Id\":\"1\"}, not a kind and an id")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1}}""", "has no \"Hours\"")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":1.5}""", "has \"Hours\" 1.5, not a whole number")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":5,"Level":"10"}""", "has \"Level\" \"10\", not a whole number")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":5,"Origin":5}""", "has \"Origin\" 5, not a kind and an id")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":5,"Amounts":{}}""", "has \"Amounts\" {}, not a list")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":5,"Amounts":[{"Stat":"armour","Amount":7}]}""", "has \"Amounts\" entry {\"Stat\":\"armour\",\"Amount\":7}, not a stat and an amount")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":5,"Amounts":[{"Stat":"to_hit","Amount":7}]}""", "has \"Amounts\" entry {\"Stat\":\"to_hit\",\"Amount\":7}, not a stat and an amount")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":5,"Amounts":[{"Stat":"armor_class","Amount":"7"}]}""", "has \"Amounts\" entry {\"Stat\":\"armor_class\",\"Amount\":\"7\"}, not a stat and an amount")]
    public void ANewEntryThatCantBeRead_IsWarnedAboutAtItsField_AndKept(string entry, string problem)
    {
        var character = Character($$"""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5},{{entry}}]}""");

        var player = Load(character);

        Assert.Equal([$"Affects[1] {problem}; kept as it was, granting nothing"], Warnings());
        Assert.Equal(TestAffects.BlessSource, Assert.Single(player.Affects).Source);
        Save(character, player);
        Assert.EndsWith($",{entry}]}}", character.Affects);
    }

    /// <summary>
    /// The same for an old row, read where it was saved and, once saved again, from the new save's list of old rows.
    /// A row of a type no affect had is kept the same way.
    /// </summary>
    [Theory]
    [InlineData("42", "is 42, not an affect")]
    [InlineData("""{"Location":18,"Modifier":2,"DurationHours":5}""", "has no \"Type\"")]
    [InlineData("""{"Type":"16","Location":18,"Modifier":2,"DurationHours":5}""", "has \"Type\" \"16\", not a whole number")]
    [InlineData("""{"Type":99,"Location":18,"Modifier":2,"DurationHours":5}""", "has \"Type\" 99, which no affect had")]
    [InlineData("""{"Type":16,"Location":17,"Modifier":2,"DurationHours":5}""", "has \"Location\" 17, which type 16 didn't have")]
    [InlineData("""{"Type":16,"Location":18,"DurationHours":5}""", "has no \"Modifier\"")]
    [InlineData("""{"Type":16,"Location":18,"Modifier":null,"DurationHours":5}""", "has \"Modifier\" null, not a whole number")]
    public void AnOldRowThatCantBeRead_IsWarnedAboutAtItsField_AndKept_InEitherPlace(string row, string problem)
    {
        var character = Character($"""[{row},{ArmorWithAnInvalidDuration.Replace("\"invalid\"", "3")}]""");

        var player = Load(character);

        Assert.Equal([$"Affects[0] {problem}; kept as it was, granting nothing"], Warnings());
        Assert.Equal(TestAffects.ArmorSource, Assert.Single(player.Affects).Source);
        Save(character, player);
        Assert.EndsWith($"\"OldAffects\":[{row}]}}", character.Affects);

        _log = new FakeLogger();
        Assert.Equal(TestAffects.ArmorSource, Assert.Single(Load(character).Affects).Source);
        Assert.Equal([$"OldAffects[0] {problem}; kept as it was, granting nothing"], Warnings());
    }

    /// <summary>
    /// A whole field that can't be read, or isn't a list or a save of this version: the player logs in with no affects,
    /// it is warned about, and the text is kept as it was, apart, through every save, never wrapped again; new affects
    /// work beside it.
    /// </summary>
    [Theory]
    [InlineData("""[{"Type":16,"Location":18""", "can't be read (")]
    [InlineData("42", "is neither a list of affects nor saved affects of this version")]
    [InlineData("\"bless\"", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Affects":[]}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":3,"Affects":[]}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":{}}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affect":[{"Source":{"Kind":"spell","Id":1},"Hours":5}]}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":null}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"OldAffects":5}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"Unreadable":5}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"Retired":5}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"Retired":{"Affects":{}}}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"Retired":{"Affect":[{"Type":16}]}}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"Retired":{}}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"Retired":{"Affects":[{"Hours":3}]},"Retired":{"OldAffects":[]}}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5}],"Affects":[]}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"Retired":{"\uD800":[]}}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"Retired":{"Affects":[{"Hours":3}],"Affects":[]}}""", "is neither a list of affects nor saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]}""", "is neither a list of affects nor saved affects of this version")]
    public void AFieldThatCantBeRead_IsKeptApart_AndNewAffectsWork(string saved, string problem)
    {
        var character = Character(saved);

        var player = Load(character);

        Assert.Empty(player.Affects);
        Assert.Equal((0, 0), (_stats.Read<Hitroll>(player).Value, _stats.Breakdown<ArmorClass>(player).Affects));
        var warning = Assert.Single(Warnings());
        Assert.StartsWith($"Affects {problem}", warning);
        Assert.EndsWith($"; loaded as none; it held: {saved}", warning);
        Save(character, player);
        AssertKeptOnce(character, saved, blessHours: null);

        player = Load(character);
        player.AddAffect(Bless.Give(10, AffectOrigin.Cast(new SpellId(3))));
        player.TickAffects();
        Save(character, player);
        player = Load(character);
        Assert.Equal(5, Assert.Single(player.Affects).DurationHours);
        AssertKeptOnce(character, saved, blessHours: 5);

        for (var tick = 0; tick < 6; tick++)
        {
            player.TickAffects();
        }

        Save(character, player);
        Assert.Empty(Load(character).Affects);
        AssertKeptOnce(character, saved, blessHours: null);
    }

    // ===== Retired: a kept entry of an affect whose lifetime ended never brings it back =====

    private const string BlessHitrollAt0 = """{"Type":16,"Location":18,"Modifier":2,"DurationHours":0}""";
    private const string BlessSavesInvalid = """{"Type":16,"Location":22,"Modifier":5,"DurationHours":"invalid"}""";
    private const string NewBlessAt0 = """{"Source":{"Kind":"spell","Id":3},"Hours":0}""";
    private const string NewBlessInvalid = """{"Source":{"Kind":"spell","Id":3},"Hours":"invalid"}""";

    /// <summary>
    /// Bless at 0 beside a sibling that couldn't be read: bless is on for its last tick and ends; the sibling, mended,
    /// brings no bless back. It is kept apart, retired, once, in the format it was saved in. Either format, either order.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AKeptSiblingOfAnAffectThatEnded_DoesntBringItBack(bool newFormat, bool brokenFirst)
    {
        var (good, broken) = newFormat ? (NewBlessAt0, NewBlessInvalid) : (BlessHitrollAt0, BlessSavesInvalid);
        var entries = brokenFirst ? $"{broken},{good}" : $"{good},{broken}";
        var character = Character(newFormat ? $$"""{"Version":2,"Affects":[{{entries}}]}""" : $"[{entries}]");

        var player = Load(character);
        Assert.Equal((2, 0), (_stats.Read<Hitroll>(player).Value, Assert.Single(player.Affects).DurationHours));
        Assert.Equal(
            [
                newFormat
                    ? $"Affects[{(brokenFirst ? 0 : 1)}] has \"Hours\" \"invalid\", not a whole number; kept as it was, granting nothing"
                    : $"Affects[{(brokenFirst ? 0 : 1)}] has \"DurationHours\" \"invalid\", not a whole number; kept as it was, granting nothing",
                .. newFormat ? Array.Empty<string>() : ["Affects: old type 16 (spell 3) has 1 of the 2 bonuses it had; restored whole"],
                "Affects kept 1 entry of spell 3, which is on; retired, never restored"
            ],
            Warnings());
        player.TickAffects();
        Save(character, player);
        AssertRetiredOnce(character, broken, newFormat);

        Assert.Empty(MendAndLoad(character, "5").Affects);
        Assert.Equal(["Affects holds 1 retired entry of affects that have been on since; kept as it was, never restored"],
            Warnings());
        Save(character, Load(character));
        AssertRetiredOnce(character, broken.Replace("\"invalid\"", "5"), newFormat);
    }

    /// <summary>Bless on beside a sibling that couldn't be read, then removed: the sibling, mended, brings no bless.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AKeptSiblingOfAnAffectRemoved_DoesntBringItBack(bool newFormat)
    {
        var (good, broken) = newFormat
            ? (NewBlessAt0.Replace("\"Hours\":0", "\"Hours\":5"), NewBlessInvalid)
            : (BlessHitrollAt0.Replace(":0}", ":5}"), BlessSavesInvalid);
        var character = Character(newFormat ? $$"""{"Version":2,"Affects":[{{good}},{{broken}}]}""" : $"[{good},{broken}]");
        var player = Load(character);

        Assert.True(player.RemoveAffect(TestAffects.BlessSource));
        Save(character, player);

        Assert.Empty(MendAndLoad(character, "5").Affects);
        AssertRetiredOnce(character, broken.Replace("\"invalid\"", "5"), newFormat);
    }

    /// <summary>
    /// Armor that couldn't be read, then armor cast, which replaces it, then ended: the kept armor, mended, brings no
    /// armor back. The same for one the game didn't have when it was saved. Either format.
    /// </summary>
    [Theory]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":"invalid"}""", false)]
    [InlineData(ArmorWithAnInvalidDuration, true)]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":11}""", false)]
    public void AKeptEntryReplacedByANewAffectThatEnded_DoesntBringItBack(string kept, bool old)
    {
        var character = Character(old ? $"[{kept}]" : $$"""{"Version":2,"Affects":[{{kept}}]}""");
        var player = Load(character, kept.Contains("invalid") ? null : new AffectDefinitions([Bless]));
        player.AddAffect(Armor.Give(30, AffectOrigin.Cast(new SpellId(1))));
        Save(character, player);
        Assert.Equal((24, 30), (Load(character).Affects[0].DurationHours, Load(character).Affects[0].InvocationLevel));
        player.Affects[0].DurationHours = 0;
        player.TickAffects();
        Save(character, player);

        Assert.Empty(MendAndLoad(character, "11").Affects);
        AssertRetiredOnce(character, kept.Replace("\"invalid\"", "11"), !old);
    }

    /// <summary>
    /// Beside bless's retired sibling, armor that couldn't be read belongs to no affect that was on: mended, it is armor
    /// again, for the time it had.
    /// </summary>
    [Fact]
    public void AnUnrelatedKeptEntry_IsStillRestoredWhenMended()
    {
        var character = Character($"[{BlessHitrollAt0},{BlessSavesInvalid},{ArmorWithAnInvalidDuration}]");
        var player = Load(character);
        player.TickAffects();
        Save(character, player);

        var mended = MendAndLoad(character, "7");

        var armor = Assert.Single(mended.Affects);
        Assert.Equal((TestAffects.ArmorSource, 7), (armor.Source, armor.DurationHours));
        Save(character, mended);
        AssertRetiredOnce(character, BlessSavesInvalid.Replace("\"invalid\"", "7"), newFormat: false);
    }

    private PlayerState MendAndLoad(Character character, string hours)
    {
        character.Affects = character.Affects!.Replace("\"invalid\"", hours);
        _log = new FakeLogger();
        return Load(character);
    }

    /// <summary>The save's retired part holds that entry once, in the list of its format, and nothing else does.</summary>
    private static void AssertRetiredOnce(Character character, string entry, bool newFormat)
    {
        using var document = JsonDocument.Parse(character.Affects!, new JsonDocumentOptions { MaxDepth = 128 });
        var retired = document.RootElement.GetProperty("Retired");
        Assert.Equal([entry],
            retired.GetProperty(newFormat ? "Affects" : "OldAffects").EnumerateArray().Select(e => e.GetRawText()));
        Assert.Equal(1, Occurrences(character.Affects!, entry));
    }

    /// <summary>
    /// A formula that fails for the level an affect was saved at keeps that entry as it was, granting nothing; the
    /// others load, and the character logs in.
    /// </summary>
    [Fact]
    public void AnAffectWhoseFormulaFailsNow_IsKept_AndTheOthersLoad()
    {
        var definitions = TestAffects.DefinitionsOf(Spells(armor: ("return div(100, level - 10)", "return 24")));
        const string armor = """{"Source":{"Kind":"spell","Id":1},"Hours":5,"Level":10}""";
        var character = Character($$"""{"Version":2,"Affects":[{{armor}},{"Source":{"Kind":"spell","Id":3},"Hours":5}]}""");

        var player = Load(character, definitions);

        Assert.Equal(TestAffects.BlessSource, Assert.Single(player.Affects).Source);
        var warning = Assert.Single(Warnings());
        Assert.StartsWith("Affects[0] (spell 1) can't be worked out now (", warning);
        Assert.EndsWith("; kept as it was, granting nothing", warning);
        Save(character, player);
        Assert.Equal(1, Occurrences(character.Affects!, armor));
    }

    /// <summary>
    /// docs/intents/29-formula-limit.md, scenario 5: a bonus whose formula loops only at the level it was saved at is
    /// kept as it was, through a save and the next login; the character logs in with the others, which work. Once the
    /// formula is mended, it comes back.
    /// </summary>
    [Fact]
    public Task ABonusThatLoopsAtItsSavedLevel_IsKept_AndComesBackWhenMended() =>
        Isolated.Run<SavedAffectsTests>(nameof(BonusThatLoops));

    internal void BonusThatLoops() =>
        ABrokenBonusAtItsSavedLevel_IsKept_AndComesBackWhenMended(
            "if level < 15 then return -20 end while true do end", "didn't finish within 100000 steps");

    /// <summary>
    /// docs/intents/30-numeric-range-validation.md, scenario 6: the same for a bonus that comes to no whole number only
    /// at the level it was saved at.
    /// </summary>
    [Theory]
    [InlineData("if level < 15 then return -20 end return 1/0", "came to Infinity, which is no number")]
    [InlineData("if level < 15 then return -20 end return -2147483648.5",
        "came to -2147483648.5, beyond the whole numbers the game can count")]
    public void ABonusThatIsNoWholeNumberAtItsSavedLevel_IsKept_AndComesBackWhenMended(string formula, string why) =>
        ABrokenBonusAtItsSavedLevel_IsKept_AndComesBackWhenMended(formula, why);

    private void ABrokenBonusAtItsSavedLevel_IsKept_AndComesBackWhenMended(string formula, string why)
    {
        var broken = TestAffects.DefinitionsOf(Spells(armor: (formula, "return 24")));
        const string armor = """{"Source":{"Kind":"spell","Id":1},"Hours":5,"Level":20}""";
        var character = Character($$"""{"Version":2,"Affects":[{{armor}},{"Source":{"Kind":"spell","Id":3},"Hours":5}]}""");

        foreach (var login in new[] { 1, 2 })
        {
            _log = new FakeLogger();
            var player = Load(character, broken);

            Assert.Equal(TestAffects.BlessSource, Assert.Single(player.Affects).Source);
            Assert.Equal((2, 5, 0), (_stats.Read<Hitroll>(player).Value, _stats.Read<SavingMagic>(player).Value,
                _stats.Breakdown<ArmorClass>(player).Affects));
            var warning = Assert.Single(Warnings());
            Assert.Matches(@"^Affects\[\d\] \(spell 1\) can't be worked out now \(", warning); // after a save, it is second
            Assert.Contains(why, warning);
            Save(character, player);
            Assert.Equal(1, Occurrences(character.Affects!, armor));
        }

        _log = new FakeLogger();
        var mended = Load(character, TestAffects.DefinitionsOf(Spells(armor: ("return -20", "return 24"))));

        Assert.Equal(-20, _stats.Breakdown<ArmorClass>(mended).Affects);
        Assert.Equal(2, mended.Affects.Count);
        Assert.Empty(Warnings());
    }

    /// <summary>
    /// An old row's formula that fails for a reason other than the level it lacks is kept as it was, not given its
    /// saved amount as if it only lacked the level.
    /// </summary>
    [Fact]
    public void AnOldRowWhoseFormulaFails_IsKept_NotTakenForAMissingLevel()
    {
        var definitions = TestAffects.DefinitionsOf(Spells(armor: ("return div(1, 0)", "return 24")));
        var character = Character("""[{"Type":15,"Location":17,"Modifier":-20,"DurationHours":5}]""");

        var player = Load(character, definitions);

        Assert.Empty(player.Affects);
        var warning = Assert.Single(Warnings());
        Assert.StartsWith("Affects: old type 15 (spell 1) can't be worked out now (", warning);
        Save(character, player);
        Assert.Contains("\"OldAffects\":[{\"Type\":15", character.Affects);
    }

    /// <summary>
    /// A formula that declares a name it reads first, the level, is level-dependent too: an old save keeps its amount.
    /// </summary>
    [Fact]
    public void AFormulaReadingTheLevelBeforeItsOwnLocal_KeepsTheSavedAmount()
    {
        var definitions =
            TestAffects.DefinitionsOf(Spells(armor: ("local level = math.min(level, 30); return level", "return 24")));

        var player = Load(Character("""[{"Type":15,"Location":17,"Modifier":7,"DurationHours":5}]"""), definitions);

        Assert.Equal(7, _stats.Breakdown<ArmorClass>(player).Affects);
        Assert.Single(Warnings());
    }

    /// <summary>
    /// A row as deep as an old list can be is kept in the next save one level deeper, and that save still loads.
    /// </summary>
    [Fact]
    public void ADeepOldRow_IsKept_AndTheSaveStillLoads()
    {
        var deep = new string('[', 63) + new string(']', 63);
        var character = Character($$"""[{{deep}},{"Type":15,"Location":17,"Modifier":-20,"DurationHours":5}]""");
        Save(character, Load(character));
        _log = new FakeLogger();

        var player = Load(character);

        Assert.Equal(TestAffects.ArmorSource, Assert.Single(player.Affects).Source);
        Assert.StartsWith("OldAffects[0] is ", Assert.Single(Warnings()));
        Save(character, player);
        Assert.Equal(1, Occurrences(character.Affects!, deep));
    }

    /// <summary>
    /// A row as deep as an old list can be, retired beside its affect, is kept two levels deeper, and that save still
    /// loads with its affect.
    /// </summary>
    [Fact]
    public void ADeepRetiredRow_IsKept_AndTheSaveStillLoads()
    {
        var deep = """{"Type":16,"Location":22,"Modifier":5,"DurationHours":"invalid","X":""" +
                   new string('[', 62) + new string(']', 62) + "}";
        var character = Character($$"""[{{deep}},{"Type":16,"Location":18,"Modifier":2,"DurationHours":5}]""");
        Save(character, Load(character));
        _log = new FakeLogger();

        var player = Load(character);

        Assert.Equal(TestAffects.BlessSource, Assert.Single(player.Affects).Source);
        Save(character, player);
        AssertRetiredOnce(character, deep, newFormat: false);
    }

    /// <summary>A name with half a surrogate pair escaped in it is an entry that can't be read, not a failed login.</summary>
    [Theory]
    [InlineData("""{"Source":{"Kind":"\uD800","Id":1},"Hours":5}""", "Affects[1] has \"Source\"")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":5,"Origin":{"Kind":"\uD800","Id":1}}""", "Affects[1] has \"Origin\"")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":5,"Amounts":[{"Stat":"\uD800","Amount":1}]}""", "Affects[1] has \"Amounts\" entry")]
    public void ANameThatCantBeDecoded_IsAnEntryThatCantBeRead(string entry, string problem)
    {
        var character = Character($$"""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5},{{entry}}]}""");

        var player = Load(character);

        Assert.Equal(TestAffects.BlessSource, Assert.Single(player.Affects).Source);
        Assert.StartsWith(problem, Assert.Single(Warnings()));
    }

    [Fact]
    public void AKeptTextThatCantBeDecoded_MakesTheFieldUnreadable()
    {
        const string saved = """{"Version":2,"Affects":[],"Unreadable":"\uD800"}""";

        Assert.Empty(Load(Character(saved)).Affects);
        Assert.StartsWith("Affects is neither", Assert.Single(Warnings()));
    }

    /// <summary>A save with nothing in it is an ordinary empty save.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    public void NothingSaved_IsNoAffects(string? saved)
    {
        var character = Character(saved);

        Save(character, Load(character));

        Assert.Null(character.Affects);
        Assert.Empty(Warnings());
    }

    private static void AssertKeptOnce(Character character, string saved, int? blessHours)
    {
        using var document = JsonDocument.Parse(character.Affects!);
        Assert.Equal(saved, document.RootElement.GetProperty("Unreadable").GetString());
        Assert.Equal(blessHours is null ? 0 : 1, document.RootElement.GetProperty("Affects").GetArrayLength());
        var written = JsonSerializer.Serialize(saved,
            new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.Equal(1, Occurrences(character.Affects!, written));
    }

    private void AssertArmorAndBless(PlayerState player, int armorHours, int blessHours)
    {
        Assert.Equal([TestAffects.BlessSource, TestAffects.ArmorSource], player.Affects.Select(affect => affect.Source));
        Assert.DoesNotContain(player.Affects, affect => affect.Source.Id is 15 or 16);
        Assert.Equal([("hitroll", 2), ("saving_magic", 5)], TestAffects.Bonuses(player.Affects[0]));
        Assert.Equal([("armor_class", -20)], TestAffects.Bonuses(player.Affects[1]));
        Assert.Equal([blessHours, armorHours], player.Affects.Select(affect => affect.DurationHours));
        Assert.Equal((2, 5, -20), (_stats.Read<Hitroll>(player).Value, _stats.Read<SavingMagic>(player).Value,
            _stats.Breakdown<ArmorClass>(player).Affects));
    }

    private static int Occurrences(string text, string part) =>
        (text.Length - text.Replace(part, "").Length) / part.Length;

    /// <summary>The content's spells, with armor's duration and bonus written as these formulas.</summary>
    private static Dictionary<int, SpellMetadata> Spells((string Bonus, string Duration) armor)
    {
        var spells = ContentLoader.LoadSpells(Path.Combine(RealWorld.RepositoryRoot, "content")).ToDictionary();
        var effect = Assert.Single(spells[1].Effects!);
        var written = new Dictionary<string, object>
        {
            ["duration"] = armor.Duration, ["modifiers"] = new[] { new { stat = "armor_class", modifier = armor.Bonus } }
        };
        spells[1] = spells[1] with
        {
            Effects =
            [
                effect with
                {
                    Fields =
                    [
                        .. effect.Fields.Select(field => written.TryGetValue(field.Key, out var value)
                            ? KeyValuePair.Create(field.Key, JsonSerializer.SerializeToElement(value))
                            : field)
                    ]
                }
            ]
        };
        return spells;
    }

    private PlayerState Load(Character character, AffectDefinitions? definitions = null) =>
        CharacterMapper.ToPlayerState(character, 1, _world, definitions ?? TestAffects.Definitions, _log);

    private static void Save(Character character, PlayerState player) =>
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);

    /// <summary>The warnings logged, without the character's name in front.</summary>
    private string[] Warnings() =>
        _log.Collector.GetSnapshot().Select(record => record.Message.Replace("[Load] Character 7 'Hero': ", "")).ToArray();

    private static Character Character(string? affects) => new()
    {
        CharacterId = 7, AccountId = 1, Name = "Hero", Race = "Human", CharacterClass = "Cleric", Sex = "Male",
        Level = 10, RoomId = Room, HitPoints = 100, MaxHitPoints = 100, Mana = 100, MaxMana = 100, Movement = 100,
        MaxMovement = 100, CreatedAt = DateTime.UtcNow, Affects = affects
    };
}
