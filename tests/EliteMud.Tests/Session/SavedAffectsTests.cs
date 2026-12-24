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
/// A character's affects survive a logout as one entry per source with one timer, rebuilt from today's definitions
/// (docs/intents/23-active-affects.md). One the game can't use at login is dropped with a warning, costs the others
/// nothing and never comes back (docs/intents/42-unusable-affects-dropped.md).
/// </summary>
public sealed class SavedAffectsTests : IDisposable
{
    private const int Room = 1;

    private const string SavedBless =
        """{"Source":{"Kind":"spell","Id":3},"Hours":5,"Level":10,"Origin":{"Kind":"cast","Id":3}}""";

    private const string SavedArmor =
        """{"Source":{"Kind":"spell","Id":1},"Hours":11,"Level":10,"Origin":{"Kind":"cast","Id":1}}""";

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

    // ===== Scenario 1: working affects =====

    /// <summary>
    /// Bless with 5 hours left and armor with 11 are saved as the literal text saves have had since version 2, and come
    /// back with their bonuses, hours, level and origin; saved again, the text is the same.
    /// </summary>
    [Fact]
    public void BlessAndArmor_ComeBackAsTheyWere_AndTheSaveIsTheSameText()
    {
        var character = Character(null);
        var player = Load(character);
        player.AddAffect(Bless.Give(10, AffectOrigin.Cast(new SpellId(3))));
        player.AddAffect(Armor.Give(10, AffectOrigin.Cast(new SpellId(1))));
        player.Affects[0].DurationHours = 5;
        player.Affects[1].DurationHours = 11;
        Save(character, player);
        Assert.Equal(Saved(SavedBless, SavedArmor), character.Affects);

        var loaded = Load(character);

        Assert.Equal(
            [
                (TestAffects.BlessSource, 5, 10, AffectOrigin.Cast(new SpellId(3))),
                (TestAffects.ArmorSource, 11, 10, AffectOrigin.Cast(new SpellId(1)))
            ],
            loaded.Affects.Select(affect =>
                (affect.Source, affect.DurationHours, affect.InvocationLevel, affect.Origin!.Value)));
        Assert.Equal([("hitroll", 2), ("saving_magic", 5)], TestAffects.Bonuses(loaded.Affects[0]));
        Assert.Equal([("armor_class", -20)], TestAffects.Bonuses(loaded.Affects[1]));
        Assert.Empty(Warnings());
        Save(character, loaded);
        Assert.Equal(Saved(SavedBless, SavedArmor), character.Affects);
    }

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

    /// <summary>An affect below 0 hours had worn off: it loads as nothing, without a word, whatever else it lacks.</summary>
    [Theory]
    [InlineData("""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":1},"Hours":-1}]}""")]
    [InlineData("""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":1},"Hours":-1,"Level":10}]}""")]
    public void AnAffectBelow0Hours_StaysWornOff(string saved)
    {
        var character = Character(saved);

        Assert.Empty(Load(character).Affects);
        Assert.Empty(Warnings());
        Save(character, Load(character));
        Assert.Null(character.Affects);
    }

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

        var without = Load(Character(Saved("""{"Source":{"Kind":"spell","Id":3},"Hours":5,"Level":10}""")));
        Assert.All(without.Affects, affect => Assert.Null(affect.Origin));
        Assert.Equal(2, _stats.Read<Hitroll>(without).Value);
        Assert.Empty(Warnings());
    }

    // ===== Scenario 2: a spell that can't be used =====

    /// <summary>
    /// Bless when the game doesn't have it: armor loads, one warning says what was saved, the next save no longer has
    /// it, and it isn't back when the game has bless again.
    /// </summary>
    [Fact]
    public void AnAffectTheGameDoesntHave_IsDropped_AndDoesntComeBack()
    {
        var character = Character(Saved(SavedBless, SavedArmor));

        var player = Load(character, new AffectDefinitions([Armor]));

        Assert.Equal(
            [$"Affects[0] (spell 3) is an affect the game can't use now; dropped; it held: {SavedBless}"], Warnings());
        Assert.Equal(TestAffects.ArmorSource, Assert.Single(player.Affects).Source);
        Assert.Equal((0, -20), (_stats.Read<Hitroll>(player).Value, _stats.Breakdown<ArmorClass>(player).Affects));
        Save(character, player);
        Assert.Equal(Saved(SavedArmor), character.Affects);

        _log = new FakeLogger();
        Assert.Equal(TestAffects.ArmorSource, Assert.Single(Load(character).Affects).Source);
        Assert.Empty(Warnings());
    }

    // ===== Scenario 3: damaged affects =====

    /// <summary>
    /// Each entry of the wrong shape, or without what an affect needs, is dropped with a warning of what is wrong and
    /// what it held, first, between the others or last. The others load, and the next save has only them.
    /// </summary>
    [Theory]
    [InlineData("42", " is not an affect")]
    [InlineData("null", " is not an affect")]
    [InlineData("[]", " is not an affect")]
    [InlineData("""{"Hours":5,"Level":10}""", " has no \"Source\"")]
    [InlineData("""{"Source":"spell 1","Hours":5,"Level":10}""", " has \"Source\" \"spell 1\", not a kind and an id")]
    [InlineData("""{"Source":{"Kind":"spell","Id":"1"},"Hours":5,"Level":10}""",
        " has \"Source\" {\"Kind\":\"spell\",\"Id\":\"1\"}, not a kind and an id")]
    [InlineData("""{"Source":{"Kind":"spell","Id":5},"Level":10}""", " (spell 5 'burning hands') has no \"Hours\"")]
    [InlineData("""{"Source":{"Kind":"spell","Id":5},"Hours":1.5,"Level":10}""",
        " (spell 5 'burning hands') has \"Hours\" 1.5, not a whole number")]
    [InlineData("""{"Source":{"Kind":"spell","Id":5},"Hours":"invalid","Level":10}""",
        " (spell 5 'burning hands') has \"Hours\" \"invalid\", not a whole number")]
    [InlineData("""{"Source":{"Kind":"spell","Id":5},"Hours":5}""", " (spell 5 'burning hands') has no \"Level\"")]
    [InlineData("""{"Source":{"Kind":"spell","Id":5},"Hours":5,"Amounts":[{"Stat":"armor_class","Amount":7}]}""",
        " (spell 5 'burning hands') has no \"Level\"")]
    [InlineData("""{"Source":{"Kind":"spell","Id":5},"Hours":5,"Level":null}""",
        " (spell 5 'burning hands') has \"Level\" null, not a whole number")]
    [InlineData("""{"Source":{"Kind":"spell","Id":5},"Hours":5,"Level":"10"}""",
        " (spell 5 'burning hands') has \"Level\" \"10\", not a whole number")]
    [InlineData("""{"Source":{"Kind":"spell","Id":5},"Hours":5,"Level":10,"Origin":5}""",
        " (spell 5 'burning hands') has \"Origin\" 5, not a kind and an id")]
    [InlineData("""{"Source":{"Kind":"spell","Id":5},"Hours":5,"Level":10}""",
        " (spell 5 'burning hands') is an affect the game can't use now")]
    [InlineData("""{"Source":{"Kind":"ward","Id":5},"Hours":5,"Level":10}""", " (ward 5) is an affect the game can't use now")]
    public void AnEntryTheGameCantUse_IsDropped_WhereverItStands_AndTheOthersLoad(string entry, string problem)
    {
        for (var place = 0; place < 3; place++)
        {
            _log = new FakeLogger();
            var entries = new List<string> { SavedBless, SavedArmor };
            entries.Insert(place, entry);
            var character = Character(Saved([.. entries]));

            var player = Load(character);

            Assert.Equal([$"Affects[{place}]{problem}; dropped; it held: {entry}"], Warnings());
            AssertBlessAndArmor(player);
            Save(character, player);
            Assert.Equal(Saved(SavedBless, SavedArmor), character.Affects);
        }
    }

    /// <summary>A name with half a surrogate pair escaped in it is an entry that can't be read, not a failed login.</summary>
    [Theory]
    [InlineData("""{"Source":{"Kind":"\uD800","Id":1},"Hours":5,"Level":10}""", "Affects[1] has \"Source\"")]
    [InlineData("""{"Source":{"Kind":"spell","Id":1},"Hours":5,"Level":10,"Origin":{"Kind":"\uD800","Id":1}}""",
        "Affects[1] (spell 1 'armor') has \"Origin\"")]
    [InlineData("""{"\uD800":1,"Source":{"Kind":"spell","Id":1},"Hours":5}""", "Affects[1]")]
    public void ANameThatCantBeDecoded_IsAnEntryThatCantBeRead(string entry, string problem)
    {
        var player = Load(Character(Saved(SavedBless, entry)));

        Assert.Equal(TestAffects.BlessSource, Assert.Single(player.Affects).Source);
        var warning = Assert.Single(Warnings());
        Assert.StartsWith(problem, warning);
        Assert.EndsWith($"; dropped; it held: {entry}", warning);
    }

    /// <summary>An entry nested deeper than a JSON reader takes by default is dropped alone.</summary>
    [Fact]
    public void ADeepEntry_IsDroppedAlone()
    {
        var deep = new string('[', 200) + new string(']', 200);

        var player = Load(Character(Saved(SavedBless, deep, SavedArmor)));

        AssertBlessAndArmor(player);
        Assert.Equal([$"Affects[1] is not an affect; dropped; it held: {deep}"], Warnings());
    }

    /// <summary>
    /// Text that can't be read, or isn't a save of this version, the rows from before one affect had one timer among
    /// them: the player logs in with no affects, one warning has the text, the next save has nothing of it, and a new
    /// affect works.
    /// </summary>
    [Theory]
    [InlineData("""{"Version":2,"Affects":[{"Source":""", "can't be read (")]
    [InlineData("""[{"Type":16,"Location":18,"Modifier":2,"DurationHours":5}]""", "is not saved affects of this version")]
    [InlineData("[]", "is not saved affects of this version")]
    [InlineData("42", "is not saved affects of this version")]
    [InlineData("\"bless\"", "is not saved affects of this version")]
    [InlineData("""{"Affects":[]}""", "is not saved affects of this version")]
    [InlineData("""{"Version":3,"Affects":[]}""", "is not saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":{}}""", "is not saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":null}""", "is not saved affects of this version")]
    [InlineData("""{"Version":2,"Affect":[{"Source":{"Kind":"spell","Id":1},"Hours":5,"Level":10}]}""",
        "is not saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5,"Level":10}],"Affects":[]}""",
        "is not saved affects of this version")]
    [InlineData("""{"Version":2,"Affects":[],"\uD800":1}""", "is not saved affects of this version")]
    public void AFieldThatCantBeRead_IsNoAffects_AndNewOnesWork(string saved, string problem)
    {
        var character = Character(saved);

        var player = Load(character);

        Assert.Empty(player.Affects);
        var warning = Assert.Single(Warnings());
        Assert.StartsWith($"Affects {problem}", warning);
        Assert.EndsWith($"; loaded as none; it held: {saved}", warning);
        Save(character, player);
        Assert.Null(character.Affects);

        _log = new FakeLogger();
        player.AddAffect(Bless.Give(10, AffectOrigin.Cast(new SpellId(3))));
        player.TickAffects();
        Save(character, player);
        Assert.Equal(Saved(SavedBless), character.Affects);
        Assert.Equal(5, Assert.Single(Load(character).Affects).DurationHours);
        Assert.Empty(Warnings());
    }

    /// <summary>A save with nothing in it is an ordinary empty save.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("""{"Version":2,"Affects":[]}""")]
    public void NothingSaved_IsNoAffects(string? saved)
    {
        var character = Character(saved);

        Save(character, Load(character));

        Assert.Null(character.Affects);
        Assert.Empty(Warnings());
    }

    // ===== Scenario 4: a bonus that fails now =====

    /// <summary>
    /// docs/intents/29-formula-limit.md, scenario 5: a bonus whose formula loops only at the level it was saved at.
    /// </summary>
    [Fact]
    public Task ABonusThatLoopsAtItsSavedLevel_IsDropped() => Isolated.Run<SavedAffectsTests>(nameof(BonusThatLoops));

    internal void BonusThatLoops() =>
        ABrokenBonusAtItsSavedLevel_IsDropped(
            "if level < 15 then return -20 end while true do end", "didn't finish within 100000 steps");

    /// <summary>
    /// docs/intents/30-numeric-range-validation.md, scenario 6: the same for a bonus that comes to no whole number, or
    /// fails, only at the level it was saved at.
    /// </summary>
    [Theory]
    [InlineData("if level < 15 then return -20 end return 1/0", "came to Infinity, which is no number")]
    [InlineData("if level < 15 then return -20 end return -2147483648.5",
        "came to -2147483648.5, beyond the whole numbers the game can count")]
    [InlineData("return div(100, level - 20)", "division by zero")]
    public void ABonusThatCantBeWorkedOutAtItsSavedLevel_IsDropped(string formula, string why) =>
        ABrokenBonusAtItsSavedLevel_IsDropped(formula, why);

    /// <summary>
    /// The character logs in with the others, which work; the warning says why and what was saved; the next save no
    /// longer has it, so it isn't back once the formula is mended.
    /// </summary>
    private void ABrokenBonusAtItsSavedLevel_IsDropped(string formula, string why)
    {
        var broken = TestAffects.DefinitionsOf(Spells(armor: (formula, "return 24")));
        const string armor = """{"Source":{"Kind":"spell","Id":1},"Hours":5,"Level":20}""";
        var character = Character(Saved(armor, SavedBless));

        var player = Load(character, broken);

        Assert.Equal(TestAffects.BlessSource, Assert.Single(player.Affects).Source);
        Assert.Equal((2, 5, 0), (_stats.Read<Hitroll>(player).Value, _stats.Read<SavingMagic>(player).Value,
            _stats.Breakdown<ArmorClass>(player).Affects));
        var warning = Assert.Single(Warnings());
        Assert.StartsWith("Affects[0] (spell 1 'armor') can't be worked out now (", warning);
        Assert.Contains(why, warning);
        Assert.EndsWith($"; dropped; it held: {armor}", warning);
        Save(character, player);
        Assert.Equal(Saved(SavedBless), character.Affects);

        _log = new FakeLogger();
        Assert.Equal(TestAffects.BlessSource, Assert.Single(Load(character).Affects).Source);
        Assert.Empty(Warnings());
    }

    // ===== Scenario 5: the same affect twice =====

    [Fact]
    public void TheSameAffectTwice_IsTheFirst()
    {
        var again = SavedBless.Replace("\"Hours\":5", "\"Hours\":9");

        var player = Load(Character(Saved(SavedBless, again, SavedArmor)));

        AssertBlessAndArmor(player);
        Assert.Equal([$"Affects[1] (spell 3 'bless') is on already; dropped; it held: {again}"], Warnings());
    }

    // ===== Scenario 6: nothing comes back =====

    /// <summary>
    /// Bless is dropped, damaged or because the game doesn't have it; a new bless is given, saved, loaded and ends. At
    /// the next login there is no bless, though the game has it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADroppedBless_DoesntComeBack_WhenANewOneEnds(bool damaged)
    {
        var character = Character(Saved(damaged ? SavedBless.Replace(":5,", ":\"invalid\",") : SavedBless));
        var player = Load(character, damaged ? null : new AffectDefinitions([Armor]));
        Assert.Empty(player.Affects);
        Assert.Single(Warnings());

        _log = new FakeLogger();
        player.AddAffect(Bless.Give(30, AffectOrigin.Cast(new SpellId(3))));
        Save(character, player);
        player = Load(character);
        Assert.Equal((6, 30), (Assert.Single(player.Affects).DurationHours, player.Affects[0].InvocationLevel));
        for (var tick = 0; tick < 7; tick++)
        {
            player.TickAffects();
        }

        Save(character, player);
        Assert.Null(character.Affects);
        Assert.Empty(Load(character).Affects);
        Assert.Empty(Warnings());
    }

    // ===== Scenario 7: what the last version may have kept =====

    /// <summary>
    /// A save with everything the last version could keep: a damaged entry after the live one, old rows, unreadable text
    /// and retired entries, as deep as it wrote them. Bless loads; the rest is warned about once and is gone at the next
    /// save.
    /// </summary>
    [Fact]
    public void WhatTheLastVersionKept_IsDropped_AndTheWorkingAffectsLoad()
    {
        const string damaged = """{"Source":{"Kind":"spell","Id":1},"Hours":"invalid"}""";
        const string oldRows = """[{"Type":15,"Location":17,"Modifier":-20,"DurationHours":5}]""";
        const string unreadable = "\"[{broken\"";
        var retired = "{\"Affects\":[" + SavedArmor + "],\"OldAffects\":[" + new string('[', 63) + new string(']', 63) + "]}";
        var character = Character(
            "{\"Version\":2,\"Affects\":[" + SavedBless + "," + damaged + "],\"OldAffects\":" + oldRows +
            ",\"Unreadable\":" + unreadable + ",\"Retired\":" + retired + "}");

        var player = Load(character);

        Assert.Equal((TestAffects.BlessSource, 5),
            (Assert.Single(player.Affects).Source, player.Affects[0].DurationHours));
        Assert.Equal(
            [
                $"Affects[1] (spell 1 'armor') has \"Hours\" \"invalid\", not a whole number; dropped; it held: {damaged}",
                $"Affects also has \"OldAffects\", which the game doesn't use; dropped; it held: {oldRows}",
                $"Affects also has \"Unreadable\", which the game doesn't use; dropped; it held: {unreadable}",
                $"Affects also has \"Retired\", which the game doesn't use; dropped; it held: {retired}"
            ],
            Warnings());
        Save(character, player);
        Assert.Equal(Saved(SavedBless), character.Affects);
    }

    // ===== Helpers =====

    private void AssertBlessAndArmor(PlayerState player)
    {
        Assert.Equal([(TestAffects.BlessSource, 5), (TestAffects.ArmorSource, 11)],
            player.Affects.Select(affect => (affect.Source, affect.DurationHours)));
        Assert.Equal((2, 5, -20), (_stats.Read<Hitroll>(player).Value, _stats.Read<SavingMagic>(player).Value,
            _stats.Breakdown<ArmorClass>(player).Affects));
    }

    /// <summary>The field as it is saved with these entries.</summary>
    private static string Saved(params string[] entries) =>
        "{\"Version\":2,\"Affects\":[" + string.Join(",", entries) + "]}";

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
