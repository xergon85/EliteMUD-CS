using System.Text.Json;
using EliteMud.Application;
using EliteMud.Application.Progression;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Legacy.Import;
using EliteMud.Server;

namespace EliteMud.Tests.Server;

/// <summary>
/// An item's bonuses as content gives them (docs/intents/22-equipment-modifiers.md): the new "modifiers" list names
/// stats by their keys; the old "Affects" list still loads through the content adapter's spellings. Each is bound to
/// its stat once, when the item loads; what can't be bound is skipped with a finding at its field, the same at startup
/// and in --validate, and from either loader.
/// </summary>
public sealed class ItemModifierContentTests : IDisposable
{
    private const string Ring = "zones/zone_030_Test.json, object 3050 (a ring)";

    private static readonly RulesContent Rules =
        RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;

    private readonly ZoneFolder _zones = new();

    public void Dispose() => _zones.Dispose();

    /// <summary>
    /// Scenario 5: a good +3 hitroll beside a misspelled stat and a stat items can't change. Each mistake is an error of
    /// its own at its field, so --validate fails; the server still starts with the item and its +3.
    /// </summary>
    [Fact]
    public void ABuildersMistakes_AreErrorsAtTheirField_AndTheGoodBonusStillCounts()
    {
        _zones.With(Item("""
            "modifiers": [
              { "stat": "hitroll", "modifier": 3 },
              { "stat": "Inteligence", "modifier": 2 },
              { "stat": "to_hit", "modifier": 1 }
            ]
            """));

        var (objects, findings) = _zones.Load();

        Assert.Equal([new StatModifier<Hitroll>(3)], Assert.Single(objects).Modifiers);
        Assert.Equal(
        [
            new ContentFinding(ContentSeverity.Error, "Unknown item modifier", $"{Ring}, modifiers[1]",
                "'Inteligence' is not a stat (did you mean 'intelligence'?); skipped"),
            new ContentFinding(ContentSeverity.Error, "Read-only item modifier", $"{Ring}, modifiers[2]",
                "'to_hit' is a stat items can't change; skipped")
        ], findings);
        Assert.Equal(2, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    /// <summary>
    /// Scenario 5 in the old format: the same mistakes, a number that is no stat (the standalone loader used to take
    /// any number as a location code) and the old spellings that still mean a stat (Mana, AC, MagicResistance).
    /// </summary>
    [Fact]
    public void TheOldFormat_HasTheSameChecks_AndKeepsItsSpellings()
    {
        var item = Item("""
            "Affects": [
              { "Location": "Hitroll", "Modifier": 3 },
              { "Location": "Inteligence", "Modifier": 2 },
              { "Location": "to_hit", "Modifier": 1 },
              { "Location": "99", "Modifier": 4 },
              { "Location": "18", "Modifier": 4 },
              { "Location": "Mana", "Modifier": 10 },
              { "Location": "AC", "Modifier": -1 },
              { "Location": "MagicResistance", "Modifier": 5 }
            ]
            """);
        _zones.With(item);

        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(item) })
        {
            Assert.Equal(
            [
                new StatModifier<Hitroll>(3), new StatModifier<MaxMana>(10),
                new StatModifier<ArmorClass>(-1), new StatModifier<MagicResistance>(5)
            ], Assert.Single(objects).Modifiers);
            Assert.Equal(
            [
                ("Unknown item modifier", "Affects[1]", "'Inteligence' is not a stat (did you mean 'intelligence'?); skipped"),
                ("Read-only item modifier", "Affects[2]", "'to_hit' is a stat items can't change; skipped"),
                ("Unknown item modifier", "Affects[3]", "'99' is not a stat; skipped"),
                ("Unknown item modifier", "Affects[4]", "'18' is not a stat; skipped")
            ], findings.Select(Field));
            Assert.All(findings, finding => Assert.Equal(ContentSeverity.Error, finding.Severity));
        }
    }

    /// <summary>
    /// Scenario 6: both lists on one item is an error, and only the new one counts: +3, not +2 or +5. The body armor
    /// rating isn't a bonus of either list, so it still gives −9 armor class, once.
    /// </summary>
    [Fact]
    public void BothLists_AreAnError_AndOnlyTheNewOneCounts()
    {
        _zones.With(Armor("""
            "Affects": [ { "Location": "Hitroll", "Modifier": 2 } ],
            "modifiers": [ { "stat": "hitroll", "modifier": 3 } ]
            """));

        var (objects, findings) = _zones.Load();

        Assert.Equal([new StatModifier<Hitroll>(3), new StatModifier<ArmorClass>(-9)],
            Assert.Single(objects).Modifiers);
        Assert.Equal(
            new ContentFinding(ContentSeverity.Error, "Mixed item modifier formats",
                "zones/zone_030_Test.json, object 3060 (a breastplate)",
                "has both 'modifiers' and 'Affects'; only 'modifiers' counts, 'Affects' is skipped"),
            Assert.Single(findings));
    }

    /// <summary>Scenario 6: a mistake in the new list doesn't bring the old list back.</summary>
    [Fact]
    public void AMistakeInTheNewList_DoesntBringTheOldOneBack()
    {
        _zones.With(Armor("""
            "Affects": [ { "Location": "Hitroll", "Modifier": 2 } ],
            "modifiers": [ { "stat": "hitrol", "modifier": 3 } ]
            """));

        var (objects, findings) = _zones.Load();

        Assert.Equal([new StatModifier<ArmorClass>(-9)], Assert.Single(objects).Modifiers);
        Assert.Equal(["Mixed item modifier formats", "Unknown item modifier"],
            findings.Select(finding => finding.Category).Order());
    }

    /// <summary>
    /// Scenario 3: Malthus' thinking cap (The Chessboard, object 1820) gives intelligence +2, wisdom +2 and max mana
    /// +40. Its age +40 does nothing in the port, as before (legacy moves the birth time, handler.c:148): a warning at
    /// the file, item and field, accepted in content/meta/accepted-findings.json.
    /// </summary>
    [Fact]
    public void MalthusThinkingCap_GivesItsBonuses_AndWarnsOfItsAge()
    {
        var (_, _, objects, _, findings) = ContentLoader.LoadFromZoneFiles(Path.Combine(RealWorld.RepositoryRoot, "zones"));

        Assert.Equal(ThinkingCap, objects.Single(item => item.Id == 1820).Modifiers);
        Assert.Equal(
            new ContentFinding(ContentSeverity.Warning, "Inactive item modifier",
                "zones/zone_018_The Chessboard.json, object 1820 (a thinking cap), Affects[2]",
                "'Age' +40 does nothing in this game yet; skipped"),
            Assert.Single(findings, finding => finding.Location.Contains("object 1820 ")));
    }

    /// <summary>
    /// Scenario 3: worn by a player whose race leaves room for it, the cap raises intelligence, wisdom and max mana, and
    /// leaves their mana as it is. With the age warning alone, --validate succeeds.
    /// </summary>
    [Fact]
    public void ThinkingCap_RaisesMaxMana_ButNotMana_AndItsWarningAloneDoesntFailValidation()
    {
        _zones.With(RealObject(1820));
        var stats = new EffectiveStats(Rules);
        var player = new PlayerState(1, "Tester", 3001, level: 30, "mage", "human", sex: Sex.Male)
        {
            Intelligence = 13, Wisdom = 13, MaxMana = 100, Mana = 50
        };

        player.Equip(new ObjectInstance(1, _zones.Load(1820)), EquipmentSlot.Head);
        Assert.Equal((15, 15, 140, 50), (stats.Read<Intelligence>(player).Value, stats.Read<Wisdom>(player).Value,
            stats.Read<MaxMana>(player).Value, (int)player.Mana));

        player.Unequip(EquipmentSlot.Head);
        Assert.Equal((13, 13, 100, 50), (stats.Read<Intelligence>(player).Value, stats.Read<Wisdom>(player).Value,
            stats.Read<MaxMana>(player).Value, (int)player.Mana));

        var findings = _zones.Validate();
        Assert.Equal("Inactive item modifier", Assert.Single(findings, finding => finding.Location.Contains("object 1820")).Category);
        Assert.Equal(0, ContentValidationReport.CountErrors(findings));
    }

    /// <summary>
    /// Scenario 3 after a reimport: the legacy record of the cap (18.obj) comes out in the new format, with age kept,
    /// and loads to the same bonuses and the same warning, at its new field.
    /// </summary>
    [Fact]
    public async Task ThinkingCap_Reimported_LoadsTheSame()
    {
        var imported = await Import("""
            #1820
            cap malthus malthus' thinking~
            a thinking cap~
            Malthus' thinking cap is laying here.~
            ~
            11 40 cdhklnops gk ae
            0 0 0 0 0 0
            5 8000 2667
            E
            cap malthus malthus' thinking~
            It'll help you think.
            ~
            A
            3 2
            A
            4 2
            A
            9 40
            A
            12 40
            #99999
            """);

        _zones.With(imported);
        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(imported) })
        {
            Assert.Equal(ThinkingCap, Assert.Single(objects).Modifiers);
            Assert.Equal(("Inactive item modifier", "modifiers[2]", "'age' +40 does nothing in this game yet; skipped"),
                Field(Assert.Single(findings)));
        }
    }

    /// <summary>
    /// Scenario 7: legacy A lines are written as modifiers by stat key: 18 hitroll, 22 saving magic, 17 armor class
    /// (flat, no slot factor), 9 age, kept though the port has no age. C index 15 is gold (APPLY_GOLD), which is
    /// not the C# location code 15 (Armor) a saved affect may carry. "A 0 0" (APPLY_NONE) is kept and changes nothing.
    /// </summary>
    [Fact]
    public async Task ImportedBonuses_AreWrittenByStatKey_AndLoadThroughTheServer()
    {
        var imported = await Import("""
            #3070
            ring legacy~
            a legacy ring~
            A legacy ring lies here.~
            ~
            11 0 0 0 ab
            0 0 0 0 0 0
            1 100 10
            A
            18 2
            A
            22 5
            A
            17 -3
            A
            9 40
            A
            15 100
            A
            0 0
            #99999
            """);

        using (var document = JsonDocument.Parse(imported))
        {
            Assert.False(document.RootElement.TryGetProperty("Affects", out _));
            Assert.Equal(
                """[{"stat":"hitroll","modifier":2},{"stat":"saving_magic","modifier":5},{"stat":"armor_class","modifier":-3},{"stat":"age","modifier":40},{"stat":"gold","modifier":100},{"stat":"none","modifier":0}]""",
                JsonSerializer.Serialize(document.RootElement.GetProperty("modifiers")));
        }

        _zones.With(imported);
        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(imported) })
        {
            Assert.Equal(
            [
                new StatModifier<Hitroll>(2), new StatModifier<SavingMagic>(5),
                new StatModifier<ArmorClass>(-3)
            ], Assert.Single(objects).Modifiers);
            Assert.Equal(
            [
                ("Inactive item modifier", "modifiers[3]", "'age' +40 does nothing in this game yet; skipped"),
                ("Inactive item modifier", "modifiers[4]", "'gold' +100 does nothing in this game yet; skipped")
            ], findings.Select(Field));
        }
    }

    /// <summary>
    /// Scenario 7: the same bonuses in the old format load the same through both loaders: Armor and ArmorClass are
    /// flat armor class, Age and Gold do nothing, and a None of 0 is no bonus and no finding.
    /// </summary>
    [Fact]
    public void TheOldFormat_LoadsTheSameAsTheImport_ThroughBothLoaders()
    {
        var item = Item("""
            "Affects": [
              { "Location": "Hitroll", "Modifier": 2 },
              { "Location": "SavingMagic", "Modifier": 5 },
              { "Location": "Armor", "Modifier": -3 },
              { "Location": "ArmorClass", "Modifier": -1 },
              { "Location": "Age", "Modifier": 40 },
              { "Location": "Gold", "Modifier": 100 },
              { "Location": "None", "Modifier": 0 }
            ]
            """);
        _zones.With(item);

        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(item) })
        {
            Assert.Equal(
            [
                new StatModifier<Hitroll>(2), new StatModifier<SavingMagic>(5),
                new StatModifier<ArmorClass>(-3), new StatModifier<ArmorClass>(-1)
            ], Assert.Single(objects).Modifiers);
            Assert.Equal(["Affects[4]", "Affects[5]"], findings.Select(finding => Field(finding).Field));
            Assert.All(findings, finding => Assert.Equal(ContentSeverity.Warning, finding.Severity));
        }
    }

    /// <summary>
    /// The real zones: every inactive bonus (age, height, weight) is accepted item by item, so an item's new mistake is
    /// still an open error.
    /// </summary>
    [Fact]
    public void AnAcceptedItem_StillFailsOnAFreshTypo()
    {
        var cap = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(RealObject(1820))!;
        var affects = cap["Affects"].EnumerateArray().Select(affect => affect.GetRawText())
            .Append("""{ "Location": "Inteligence", "Modifier": 1 }""");
        cap["Affects"] = JsonDocument.Parse($"[{string.Join(",", affects)}]").RootElement;
        var chessboard = Path.Combine(_zones.Zones, "zone_018_The Chessboard.json");
        Directory.CreateDirectory(_zones.Zones);
        var zone = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
            File.ReadAllText(Path.Combine(RealWorld.RepositoryRoot, "zones", "zone_018_The Chessboard.json")))!;
        zone["Objects"] = JsonDocument.Parse($"[{JsonSerializer.Serialize(cap)}]").RootElement;
        File.WriteAllText(chessboard, JsonSerializer.Serialize(zone));

        var (world, mobs, objects, zones, loaded) = ContentLoader.LoadFromZoneFiles(_zones.Zones);
        var findings = ContentValidator.Validate(world!, mobs.ToDictionary(mob => mob.Id), objects.ToDictionary(item => item.Id),
            zones, ContentLoader.LoadAcceptedFindings(Path.Combine(RealWorld.RepositoryRoot, "content")), loaded);

        var cap1820 = findings.Where(finding => finding.Location.Contains("object 1820 ")).ToList();
        Assert.True(Assert.Single(cap1820, finding => finding.Category == "Inactive item modifier").IsAccepted);
        var typo = Assert.Single(cap1820, finding => finding.Category == "Unknown item modifier");
        Assert.False(typo.IsAccepted);
        Assert.EndsWith("Affects[4]", typo.Location);
    }

    private static readonly IStatModifier[] ThinkingCap =
    [
        new StatModifier<Intelligence>(2), new StatModifier<Wisdom>(2), new StatModifier<MaxMana>(40)
    ];

    /// <summary>
    /// An entry with no stat, no amount (a misspelled "modifier"), or nothing at all is an error at its field, not a
    /// bonus of 0 or a file that fails to load; an amount of 0 written out is a bonus of 0. The other bonuses count.
    /// </summary>
    [Fact]
    public void AnIncompleteBonus_IsAnErrorAtItsField_AndTheOthersCount()
    {
        var item = Item("""
            "modifiers": [
              null,
              { "modifier": 2 },
              { "stat": "hitroll", "modifer": 3 },
              { "stat": "damroll", "modifier": 0 },
              { "stat": "hitroll", "modifier": 3 }
            ]
            """);
        _zones.With(item);

        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(item) })
        {
            Assert.Equal([new StatModifier<Damroll>(0), new StatModifier<Hitroll>(3)],
                Assert.Single(objects).Modifiers);
            Assert.Equal(
            [
                ("Incomplete item modifier", "modifiers[0]", "has no \"stat\"; skipped"),
                ("Incomplete item modifier", "modifiers[1]", "has no \"stat\"; skipped"),
                ("Incomplete item modifier", "modifiers[2]", "has no \"modifier\"; skipped")
            ], findings.Select(Field));
        }
    }

    /// <summary>
    /// A bonus of the wrong JSON type, a stat that is a number or an amount that is a string, is an error at its field,
    /// as written ("3" is not taken as 3). The rest of the item, and the rest of its zone file, still load.
    /// </summary>
    [Fact]
    public void ABonusOfTheWrongType_IsAnErrorAtItsField_AndTheZoneStillLoads()
    {
        var item = Item("""
            "modifiers": [
              { "stat": "hitroll", "modifier": "3" },
              { "stat": 5, "modifier": 3 },
              { "stat": "hitroll", "modifier": 3 }
            ]
            """);
        _zones.With(
            rooms: ["""{ "Id": 3002, "Name": "Hall", "Description": "A hall.", "Exits": [] }"""],
            mobs: ["""{ "Id": 3000, "Name": "guard", "Level": 10 }"""],
            objects: [item, """{ "Id": 3051, "Name": "stone", "ShortDescription": "a stone", "Type": "Trash" }"""]);

        var (world, mobs, objects, findings) = _zones.LoadAll();

        Assert.Equal([CharacterStart.StartRoom, 3002], world!.Rooms.Keys.Order());
        Assert.Equal(3000, Assert.Single(mobs).Id);
        Assert.Equal([new StatModifier<Hitroll>(3)], objects.Single(o => o.Id == 3050).Modifiers);
        Assert.Contains(objects, o => o.Id == 3051);
        Assert.Equal(
        [
            new ContentFinding(ContentSeverity.Error, "Malformed item modifier", $"{Ring}, modifiers[0]",
                "\"modifier\" is \"3\", not a whole number; skipped"),
            new ContentFinding(ContentSeverity.Error, "Malformed item modifier", $"{Ring}, modifiers[1]",
                "\"stat\" is 5, not a name; skipped")
        ], findings);
        Assert.Equal(2, ContentValidationReport.CountErrors(_zones.Validate()));

        var standalone = _zones.LoadStandalone(item);
        Assert.Equal([new StatModifier<Hitroll>(3)], Assert.Single(standalone.Objects).Modifiers);
        Assert.Equal(findings.Select(Field), standalone.Findings.Select(Field));
    }

    /// <summary>The old "Affects" list too: an amount of the wrong type is an error, and the zone still loads.</summary>
    [Fact]
    public void AnOldBonusOfTheWrongType_IsAnErrorAtItsField_AndTheZoneStillLoads()
    {
        var item = Item("""
            "Affects": [ { "Location": "Hitroll", "Modifier": "x" }, { "Location": "Hitroll", "Modifier": 3 } ]
            """);
        _zones.With(item);

        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(item) })
        {
            Assert.Equal([new StatModifier<Hitroll>(3)], Assert.Single(objects).Modifiers);
            Assert.Equal(
                [("Malformed item modifier", "Affects[0]", "\"Modifier\" is \"x\", not a whole number; skipped")],
                findings.Select(Field));
        }

        Assert.Equal(1, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    /// <summary>
    /// A legacy bonus the game doesn't have yet is inactive only until a stat with its key exists: a stat named age
    /// counts as soon as the catalog lists it, with no change to the loader.
    /// </summary>
    [Fact]
    public void ALegacyBonus_CountsOnceTheCatalogHasItsStat()
    {
        _zones.With(Item("""
            "modifiers": [ { "stat": "age", "modifier": 40 } ]
            """));
        var catalog = StatCatalog.All.Append(new ModifiableStatInfo<Charisma>("age")).ToList();

        var (objects, findings) = _zones.Load(catalog);

        Assert.Equal([new StatModifier<Charisma>(40)], Assert.Single(objects).Modifiers);
        Assert.Empty(findings);
        Assert.Equal("Inactive item modifier", Assert.Single(_zones.Load().Findings).Category);
    }

    /// <summary>
    /// Both loaders read an object the same way: worn where its "WearSlots" say, else its legacy "WearFlags", and its
    /// armor rating scaled by those same slots. The same breakdplate is worn on the body for −9 either way.
    /// </summary>
    [Theory]
    [InlineData("WearSlots")]
    [InlineData("WearFlags")]
    public void BothLoaders_WearAnItemAlike_AndScaleItsArmorBySlotsTheSame(string field)
    {
        var item = $$"""
            { "Id": 3060, "Name": "breastplate", "ShortDescription": "a breastplate", "Type": "Armor",
              "{{field}}": [ "Take", "Body" ], "Details": { "Armor": { "ArmorClass": 3, "Durability": 0 } } }
            """;
        _zones.With(item);

        var zone = Assert.Single(_zones.Load().Objects);
        var standalone = Assert.Single(_zones.LoadStandalone(item).Objects);

        Assert.Equal(["Take", "Body"], zone.WearSlots);
        Assert.Equal(zone.WearSlots, standalone.WearSlots);
        Assert.Equal([new StatModifier<ArmorClass>(-9)], zone.Modifiers);
        Assert.Equal(zone.Modifiers, standalone.Modifiers);
    }

    /// <summary>
    /// An item's durability, in its armor or weapon details, is no bonus through either loader. The armor rating
    /// beside them and a written max_hit still count.
    /// </summary>
    [Fact]
    public void AnItemsDurability_IsNoBonus_ThroughEitherLoader()
    {
        const string Plate = """
            { "Id": 3060, "Name": "breastplate", "ShortDescription": "a breastplate", "Type": "Armor",
              "WearFlags": [ "Take", "Body" ], "Details": { "Armor": { "ArmorClass": 3, "Durability": 450 } },
              "modifiers": [ { "stat": "max_hit", "modifier": 30 } ] }
            """;
        const string Sword = """
            { "Id": 3061, "Name": "sword", "ShortDescription": "a sword", "Type": "Weapon",
              "WearFlags": [ "Take", "Wield" ],
              "Details": { "Weapon": { "DiceCount": 1, "DiceSides": 8, "DamageType": "slash", "Durability": 100 } } }
            """;
        _zones.With(Plate, Sword);

        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(Plate, Sword) })
        {
            Assert.Equal([new StatModifier<MaxHit>(30), new StatModifier<ArmorClass>(-9)],
                objects.Single(item => item.Id == 3060).Modifiers);
            Assert.Empty(objects.Single(item => item.Id == 3061).Modifiers);
            Assert.Empty(findings);
        }
    }

    /// <summary>
    /// The real long sword (3022) and bronze breast plate (3046) still know how much they can take before they break.
    /// </summary>
    [Fact]
    public void AnItemsDurability_IsStillOnItsDefinition()
    {
        _zones.With(RealObject(3022), RealObject(3046));

        Assert.Equal(100, _zones.Load(3022).Details?.Weapon?.Durability);
        Assert.Equal(450, _zones.Load(3046).Details?.Armor?.Durability);
    }

    /// <summary>
    /// A list of bonuses that isn't a list, such as one bonus without its brackets, is an error at the list. The item
    /// still loads, without the old list's bonuses, and so does the rest of its zone; --validate fails.
    /// </summary>
    [Fact]
    public void AModifiersListThatIsntAList_IsAnError_AndDoesntBringTheOldOneBack()
    {
        var item = Armor("""
            "Affects": [ { "Location": "Hitroll", "Modifier": 2 } ],
            "modifiers": { "stat": "hitroll", "modifier": 3 }
            """);
        _zones.With(
            rooms: ["""{ "Id": 3002, "Name": "Hall", "Description": "A hall.", "Exits": [] }"""],
            mobs: ["""{ "Id": 3000, "Name": "guard", "Level": 10 }"""],
            objects: [item, """{ "Id": 3051, "Name": "stone", "ShortDescription": "a stone", "Type": "Trash" }"""]);

        var (world, mobs, objects, findings) = _zones.LoadAll();

        Assert.Equal([CharacterStart.StartRoom, 3002], world!.Rooms.Keys.Order());
        Assert.Equal(3000, Assert.Single(mobs).Id);
        Assert.Contains(objects, o => o.Id == 3051);
        Assert.Equal([new StatModifier<ArmorClass>(-9)], objects.Single(o => o.Id == 3060).Modifiers);
        const string Breastplate = "zones/zone_030_Test.json, object 3060 (a breastplate)";
        Assert.Equal(
        [
            new ContentFinding(ContentSeverity.Error, "Mixed item modifier formats", Breastplate,
                "has both 'modifiers' and 'Affects'; only 'modifiers' counts, 'Affects' is skipped"),
            new ContentFinding(ContentSeverity.Error, "Malformed item modifier", $"{Breastplate}, modifiers",
                "is { \"stat\": \"hitroll\", \"modifier\": 3 }, not a list; skipped")
        ], findings);
        Assert.Equal(2, ContentValidationReport.CountErrors(_zones.Validate()));

        var standalone = _zones.LoadStandalone(item);
        Assert.Equal([new StatModifier<ArmorClass>(-9)], Assert.Single(standalone.Objects).Modifiers);
        Assert.Equal(findings.Select(Field), standalone.Findings.Select(Field));
    }

    /// <summary>A null list is written, so it is the error too: "modifiers": null doesn't bring the old list back.</summary>
    [Fact]
    public void ANullModifiersList_IsAnError_AndDoesntBringTheOldOneBack()
    {
        var item = Armor("""
            "Affects": [ { "Location": "Hitroll", "Modifier": 2 } ],
            "modifiers": null
            """);
        _zones.With(item);

        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(item) })
        {
            Assert.Equal([new StatModifier<ArmorClass>(-9)], Assert.Single(objects).Modifiers);
            Assert.Equal(
            [
                ("Mixed item modifier formats", "object 3060 (a breastplate)",
                    "has both 'modifiers' and 'Affects'; only 'modifiers' counts, 'Affects' is skipped"),
                ("Malformed item modifier", "modifiers", "is null, not a list; skipped")
            ], findings.Select(Field));
        }
    }

    /// <summary>
    /// The old list's bonuses need their location and amount too: a misspelled "Modifier" is an error, not a bonus of 0.
    /// </summary>
    [Fact]
    public void AnOldBonusWithoutItsAmount_IsAnError_NotABonusOf0()
    {
        var item = Item("""
            "Affects": [
              { "Location": "Hitroll", "Modifer": 3 },
              { "Modifier": 2 },
              null,
              { "Location": "Damroll", "Modifier": 0 },
              { "Location": "Hitroll", "Modifier": 3 }
            ]
            """);
        _zones.With(item);

        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(item) })
        {
            Assert.Equal([new StatModifier<Damroll>(0), new StatModifier<Hitroll>(3)], Assert.Single(objects).Modifiers);
            Assert.Equal(
            [
                ("Incomplete item modifier", "Affects[0]", "has no \"Modifier\"; skipped"),
                ("Incomplete item modifier", "Affects[1]", "has no \"Location\"; skipped"),
                ("Incomplete item modifier", "Affects[2]", "has no \"Location\"; skipped")
            ], findings.Select(Field));
        }
    }

    /// <summary>The old list the same: "Affects" that isn't a list is an error at it, and the item still loads.</summary>
    [Fact]
    public void AnAffectsListThatIsntAList_IsAnError_AndTheItemStillLoads()
    {
        var item = Armor("""
            "Affects": { "Location": "Hitroll", "Modifier": 2 }
            """);
        _zones.With(item);

        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(item) })
        {
            Assert.Equal([new StatModifier<ArmorClass>(-9)], Assert.Single(objects).Modifiers);
            Assert.Equal(
                [("Malformed item modifier", "Affects", "is { \"Location\": \"Hitroll\", \"Modifier\": 2 }, not a list; skipped")],
                findings.Select(Field));
        }

        Assert.Equal(1, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    /// <summary>
    /// An empty old list beside the new one is allowed (the legacy import wrote "Affects": [] on every item): no
    /// finding, and the new list counts. A populated old list is the mixed-format error
    /// (<see cref="BothLists_AreAnError_AndOnlyTheNewOneCounts"/>).
    /// </summary>
    [Fact]
    public void AnEmptyOldList_BesideTheNewOne_IsAllowed()
    {
        var item = Item("""
            "Affects": [],
            "modifiers": [ { "stat": "hitroll", "modifier": 3 } ]
            """);
        _zones.With(item);

        foreach (var (objects, findings) in new[] { _zones.Load(), _zones.LoadStandalone(item) })
        {
            Assert.Equal([new StatModifier<Hitroll>(3)], Assert.Single(objects).Modifiers);
            Assert.Empty(findings);
        }

        Assert.Equal(0, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    private static (string Category, string Field, string Message) Field(ContentFinding finding) =>
        (finding.Category, finding.Location[(finding.Location.LastIndexOf(", ", StringComparison.Ordinal) + 2)..],
            finding.Message);

    private static string Item(string modifiers) => $$"""
        { "Id": 3050, "Name": "ring", "ShortDescription": "a ring", "Type": "Worn", "WearFlags": [ "Take", "Finger" ],
          {{modifiers}} }
        """;

    /// <summary>Body armor of rating 3: −9 armor class (the slot factor of the body is 3).</summary>
    private static string Armor(string modifiers) => $$"""
        { "Id": 3060, "Name": "breastplate", "ShortDescription": "a breastplate", "Type": "Armor",
          "WearFlags": [ "Take", "Body" ], "Details": { "Armor": { "ArmorClass": 3, "Durability": 0 } },
          {{modifiers}} }
        """;

    /// <summary>An object as the real zone files have it.</summary>
    internal static string RealObject(int id)
    {
        foreach (var file in Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "zones"), "zone_*.json"))
        {
            using var zone = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var item in zone.RootElement.GetProperty("Objects").EnumerateArray())
            {
                if (item.GetProperty("Id").GetInt32() == id)
                {
                    return item.GetRawText();
                }
            }
        }

        throw new InvalidOperationException($"No object {id} in zones/.");
    }

    /// <summary>One legacy object file imported, as the importer writes the object: its JSON.</summary>
    private static async Task<string> Import(string objectFile)
    {
        var root = Directory.CreateTempSubdirectory("elitemud-legacy-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "wld")); // the importer's sign of a legacy world folder
            Directory.CreateDirectory(Path.Combine(root, "obj"));
            await File.WriteAllTextAsync(Path.Combine(root, "obj", "1.obj"), objectFile.ReplaceLineEndings("\n") + "\n$~\n");
            await new LegacyContentImporter().ImportAsync(root, Path.Combine(root, "out"), CancellationToken.None,
                new LegacyImportOptions(IncludeRooms: false, IncludeZones: false, IncludeMobs: false));
            using var objects = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "out", "objects", "objects.json")));
            return Assert.Single(objects.RootElement.GetProperty("objects").EnumerateArray()).GetRawText();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
