# A builder can give equipment a bonus to any modifiable stat without a legacy location code

## Why

> What if the stat itself knew how to retrieve its base value and apply its limits?

> yes, we do need some kind of validator/syntax check for builders

[Stat Foundation](21-stat-foundation.md) (#179, `9d3171f`) proved a stat can work without
a location code in a test. Real equipment still goes through `AffectLocation`. A builder
can misspell a bonus and silently lose it. The zone loader maps an unknown name to
`None` and the standalone object loader can skip it entirely.

Let a developer add one stat definition and a builder immediately use it on a ring.
Preserve existing player and mob behaviour while active spell affects still use old codes.
This advances the equipment side of #57 and #59. Leave those broader issues open.

## Shape

A new item and future legacy imports use this format for explicit bonuses.

```json
{
  "modifiers": [
    { "stat": "hitroll", "modifier": 3 },
    { "stat": "saving_magic", "modifier": 5 }
  ]
}
```

- Bind through the generated stat catalog once when loading equipment. Carry validated stat
  identity and amount into typed contributions. Keep Game independent of Application.
  Both item loading paths, startup and `--validate` must agree about the same input.
  Keep enough original context to report a bad field even after skipping its effect.
- Complete the modifiable stats currently supported by items. Alongside Strength and
  Hitroll, cover the other five abilities (promote Intelligence and Wisdom), Damroll,
  one ArmorClass, max HP/mana/movement, four saves and magic resistance. Each owns its
  player and mob base and intrinsic limits. Keep exceptional Strength and ToHit read-only.
  Preserve racial limits, mob defaults, negative saves and the 85 limit on the resistance
  roll only. Keep permanent progression and current resource values untouched.
- Give equipped items their own contribution source. Remove gear enumeration from
  `LegacyLocations` when switching over. Keep old active affects and old read entry
  points working through the adapter. Use the same typed rules for reads and optional
  breakdowns. Preserve individual item identity and slot, even for identical rings.
  Keep the existing player display and its gear/affect subtotals. Ordinary reads should
  not need to construct a detailed report.
- Keep old names, aliases and numbers at the relevant boundaries. The content adapter
  owns item spellings such as `Mana`, `Hit`, `Move` and `AC`. The legacy importer owns C
  object indices. `LegacyLocations` owns C# compatibility codes for active affects and
  old callers. No equipment lookup should require a C# location. Preserve existing
  item details conversions separately, including armor rating and HP bonuses.
- Guard the extension boundary with an architecture test in the style of `StatRuleTests`.
  Adding a modifiable stat with no legacy equivalent changes none of the generator,
  stat contracts, resolver, gear aggregation, loaders, validation, compatibility maps
  or importer. Keep concrete stat names and key switches out of generic infrastructure.
  Use generated metadata for eligibility. Keep legacy codes out of stat definitions,
  contracts and the new runtime gear representation. No runtime assembly scanning.

## Choices

- The owner chose `modifiers` with `stat` and `modifier` over keeping `Location` for new
  content. Accept existing `Affects` entries through an adapter. Future imports write
  the new format. Leave checked-in zones and old object files untouched.
- The source determines the amount. One ArmorClass stat receives slot-adjusted armor,
  flat enchantments and spell bonuses. Legacy `handler.c:818–838` scales armor by slot
  and `handler.c:153–166` applies flat modifiers. Preserve the current C# equipment
  conversion, including existing wear-flag behaviour. Defer unrelated legacy differences.
- Known inactive modifiers warn. Unknown keys and read-only targets fail validation.
  Startup still succeeds and valid bonuses still work. If both lists are present,
  report a validation error and use only the new list for explicit bonuses.
- Split equipment from active affects so each change can be reviewed and tested on its
  own. The player can wear migrated equipment and keep existing buffs throughout.
- After review, the owner asked that a modifier of something that isn't a modifiable stat be impossible to write, in
  this change, since active affects will build on it: `new ItemModifier(typeof(string), 3)` and
  `new ItemModifier(typeof(ToHit), 3)` compiled. Game now holds a modifier only as `IStatModifier` (its amount), and
  the one implementation is Application's `StatModifier<T> where T : IModifiableStat`, the type the stat reader
  already summed: the stat is the type argument, so the compiler rejects any other (CS0311, CS0315 for a value
  type). Content gets one from the generated catalog by key: a modifiable stat's entry is a
  `ModifiableStatInfo<T>`, whose `Modifier(amount)` makes a `StatModifier<T>`; a read-only stat's entry makes none.
  Nothing takes a stat as a `Type` to make a modifier, there is no reflection or registration, and a new modifiable
  stat still needs only its file. Active affects can later carry `IStatModifier`s the same way, in place of a location
  code and an amount.
- Also from review: the old list may be empty beside the new one, as the legacy import wrote `"Affects": []` on every
  item; a populated one is the mixed-format error. Both loaders read an object the same way, `WearSlots` before
  `WearFlags`, for where it is worn and for its armor rating.

## Scenarios

Items in the tests are loaded from zone files in a folder of their own (`ZoneFolder`: a zone file
`zones/zone_030_Test.json` with the Temple and the given objects), through the server's loader, unless said otherwise.

1. **One-file extension.** In an isolated test compilation add a modifiable Fire Resistance
   stat with key `fire_resistance`, base 0 and no legacy code. Load a ring with a +10
   modifier through the real item binding path. Validation succeeds. Equip and remove
   it on a player and a mob and read 0 → 10 → 0. Use the generated catalog in the fixture.
   A hand-built item or a fake contribution source alone cannot prove this. Keep the
   fixture stat out of production.
   - Tests: `OneFileStatTests.AStatInOneFile_CanBeGivenByARing_ThroughTheItemLoader` (FireResistance compiled with
     the generator into the Fixture assembly; its generated `StatCatalog.All` is given to
     `ContentLoader.LoadFromZoneFiles`; the ring `{ "stat": "fire_resistance", "modifier": 10 }` loads with no finding;
     `new EffectiveStats(rules).Read<FireResistance>` in the fixture reads 0, 10, 0 for a player and a mob; the game's
     catalog has no `fire_resistance`).
   - `StatRuleTests.ItemBonuses_AreBoundAndCounted_ByTheCatalogAlone`: `ItemModifierBinder`, `ContentValidator`,
     `WornItems`, Game's `IStatModifier` and `ObjectDefinition` depend on no stat, on `StrengthApply`, on `AffectLocation`
     or on `Assembly`; the binder and the validator depend on neither `IStat` nor `IModifiableStat` (whether an item can
     change a stat is the catalog's `Modifiable`); no stat depends on `AffectLocation`.
   - `StatRuleTests.OnlyAStatAndTheOldVocabularies_NameAStatByItsKey`: read as syntax, a stat's key is a string literal
     in exactly the stat's own file (once) and in the two translations of older vocabularies,
     `ContentLoader.ItemModifiers.cs` and `LegacyImportLookup.cs`.
   - `StatRuleTests.TheReaderAndTheContracts_KnowNoStatAndNoLocationCode` and
     `TheGeneratorAndSharedCode_NameNoStat` now also cover `StatBreakdown`, `ModifierSource`, `WornItem`,
     `ActiveAffect`, and the files `WornItems.cs`, `ItemModifierBinder.cs` and `ContentValidator.cs`.
   - Checked by hand: `typeof(IModifiableStat).IsAssignableFrom(stat.Stat) && key != "hitroll"` in the binder fails the
     three tests above; `typeof(T) != typeof(Damroll)` in `WornItems` fails
     `ItemBonuses_AreBoundAndCounted_ByTheCatalogAlone` and `TheGeneratorAndSharedCode_NameNoStat`.
   - A modifier can't name anything but a modifiable stat, in isolated compilations (`StatCompilation`):
     `StatModifierCompilationTests.AModifierOfAModifiableStat_Compiles` (`new StatModifier<Hitroll>(3)` and
     `<SavingMagic>` as `IStatModifier`: no error), `AModifierOfAnythingElse_DoesntCompile` (`StatModifier<string>`,
     `<ToHit>` and `<StrengthAdd>`: exactly one error, CS0311, at the type argument, naming `IModifiableStat`;
     `<int>`: CS0315), `ACatalogEntryForAReadOnlyStat_DoesntCompile` (`ModifiableStatInfo<ToHit>`: CS0311),
     `TheCatalog_MakesModifiersOnlyOfModifiableStats` (`hitroll`'s entry makes `StatModifier<Hitroll>(3)`, `to_hit`'s
     none, and every entry makes one exactly when it is modifiable).
     `StatRuleTests.AModifier_IsAlwaysAModifiableStats_AndGameKnowsNoStat`: in Game, Application, Server and Legacy,
     `StatModifier<>` is the only implementation of `IStatModifier`, and Game references no Application.
2. **Old spell and new gear.** Base hitroll 1, a +3 ring and existing Bless +2 give 6.
   Removing the ring first leaves 3. Expiring Bless first leaves 4. Both gone leaves 1.
   Check the effective read, the breakdown and the existing display. Equip two identical
   +2 rings with Bless and get 7. Removing one leaves 5 with the right ring still
   identifiable. Check an existing saved Bless still works after reload.
   - Tests: `EquipmentModifierTests.ARingAndBless_CountUntilTheyGo_WhicheverGoesFirst` (both orders; the breakdown is
     base 1, gear 3, affects 2, value 6; `Read<Hitroll>` and `Get(…, AffectLocation.Hitroll)` agree; `stat` shows
     `Hitroll[#R6#N  Mod: #w5#N (#wEq: 3, Spell: 2#N)]`, then `(#wSpell#N)` at 3 or `(#wEq#N)` at 4, then
     `Hitroll[#R1#N]`; Bless runs out through `TickAffects`),
     `EquipmentModifierTests.TwoIdenticalRings_CountApart_AndTheOneLeftIsKnown` (7, then 5, and the breakdown's one worn
     modifier is `WornItem(FingerLeft, <the left ring's instance>)` with 2),
     `EquipmentModifierTests.ASavedBless_StillCounts_WithANewRing` (a character whose saved affects are
     `{"Type":…,"Location":18,"Modifier":2,…}`, loaded by `CharacterMapper`, with the ring: 6).
3. **Malthus' thinking cap.** Object 1820 in The Chessboard grants Intelligence +2,
   Wisdom +2 and max mana +40 on an uncapped fixture. Current mana stays put. Age +40
   remains inactive with a warning identifying the file, item and field. A warning alone
   leaves `--validate` successful. Preserve this result after reimport. Legacy C changes
   birth time for Age (`handler.c:148`). Keep the port's current gameplay.
   - Tests: `ItemModifierContentTests.MalthusThinkingCap_GivesItsBonuses_AndWarnsOfItsAge` (the real zones: the cap's
     modifiers are intelligence 2, wisdom 2, max mana 40, and its one finding is the warning
     `Inactive item modifier` at `zones/zone_018_The Chessboard.json, object 1820 (a thinking cap), Affects[2]`:
     `'Age' +40 does nothing in this game yet; skipped`),
     `ItemModifierContentTests.ThinkingCap_RaisesMaxMana_ButNotMana_AndItsWarningAloneDoesntFailValidation` (the real
     cap in a zone folder, worn by a human with 13 and 13: 15, 15, max mana 140, mana still 50; taken off: 13, 13, 100,
     50; the folder's check has the warning and no error),
     `ItemModifierContentTests.ThinkingCap_Reimported_LoadsTheSame` (the record of 18.obj through the legacy importer,
     then through both loaders: the same three modifiers, and the warning at `modifiers[2]` for `'age' +40`).
4. **Armor and limits.** Base AC 100, body rating 3, flat −2 and Armor −20 give 69.
   Show gear −11 and affects −20. Removing gear gives 80, expiry gives 100. Verify both
   old armor names and an equivalent new item. Cover the existing limits and mob save
   defaults with parity tests. Removing +10 max HP gear at 110/110 leaves 110/100.
   - Tests: `EquipmentModifierTests.BodyArmor_AFlatBonus_AndTheArmorSpell_MakeOneArmorClass` (the flat −2 as
     `Armor`, `AC`, `ArmorClass` or `{ "stat": "armor_class" }`: breakdown 100, −11, −20, 69; `stat` shows
     `AC[#R69/10#N  Mod: #w-31/10#N (#wEq: -11/10, Spell: -20/10#N)]`; 80; 100),
     `EquipmentModifierTests.TakingOffMaxHitPoints_LeavesTheCurrentOnes` (110 of 110, then 110 of 100),
     `EquipmentModifierTests.EveryStat_KeepsItsLimits_ForPlayersAndMobs` (by location code, for a human and a level 20
     mob: abilities 0 to 18 and 0 to 25, max hit points at least 1, mana and movement at least 0 with a mob's at 0,
     saves below 0 and a mob's from level / 2, magic resistance 120, hitroll and damroll unlimited; the same theory
     passes on `origin/main`), `EquipmentModifierTests.MagicResistance_FromGear_CountsInFull_AndTheRollStopsAt85`
     (120 from a charm reads 120; a roll of 84 is resisted, 85 isn't). All of `EffectiveStatsTests`, `StrengthTests`,
     `ToHitTests`, `MeleeRollTests`, `ResistanceTests` and `StatCommandTests` pass with only their items rewritten
     as typed modifiers.
   - Checked against `origin/main`: every object of the real zones and `content/objects/objects.json` (2828), worn on
     the body of a human, a troll and a mob, gives the same `GearBonus` and `Get` for all 17 location codes before and
     after.
5. **Builder mistakes.** In otherwise valid JSON put a good +3 hitroll beside
   `Inteligence` and `to_hit`. Assert separate errors for an unknown key (suggest
   `intelligence`) and a known read-only target. Include item ID, file, field/index and
   offending key. Require the precise diagnostics and a failing validation result.
   Startup keeps the item with just +3. Repeat with old-style input to catch bypasses
   such as accepting an undefined numeric enum string. Preserve supported legacy aliases.
   - Tests: `ItemModifierContentTests.ABuildersMistakes_AreErrorsAtTheirField_AndTheGoodBonusStillCounts` (the item
     loads with hitroll 3 only; exactly two findings, `Unknown item modifier` at
     `zones/zone_030_Test.json, object 3050 (a ring), modifiers[1]`:
     `'Inteligence' is not a stat (did you mean 'intelligence'?); skipped`, and `Read-only item modifier` at
     `modifiers[2]`: `'to_hit' is a stat items can't change; skipped`; the folder's check counts 2 errors),
     `ItemModifierContentTests.TheOldFormat_HasTheSameChecks_AndKeepsItsSpellings` (in `Affects`, through both
     loaders: `Inteligence`, `to_hit`, `99` and `18` are errors at their index; `Hitroll`, `Mana`, `AC` and
     `MagicResistance` count).
     `ItemModifierContentTests.AnIncompleteBonus_IsAnErrorAtItsField_AndTheOthersCount` (through both loaders: a `null`
     entry and one with no `stat` are `Incomplete item modifier` errors, `has no "stat"; skipped`; one with
     `"modifer": 3` is `has no "modifier"; skipped`, not a bonus of 0; `"modifier": 0` written out is damroll 0; the
     good hitroll 3 counts),
     `ItemModifierContentTests.ABonusOfTheWrongType_IsAnErrorAtItsField_AndTheZoneStillLoads` (`"modifier": "3"` and
     `"stat": 5` beside a good +3 hitroll, in a zone with a second room, a mob and a second item: two
     `Malformed item modifier` errors, `"modifier" is "3", not a whole number; skipped` and `"stat" is 5, not a name;
     skipped`; the check counts 2 errors; both rooms, the mob, both items and the +3 load; the standalone loader gives
     the same), `ItemModifierContentTests.AnOldBonusOfTheWrongType_IsAnErrorAtItsField_AndTheZoneStillLoads`
     (`"Modifier": "x"` in `Affects`, through both loaders),
     `ItemModifierContentTests.AnOldBonusWithoutItsAmount_IsAnError_NotABonusOf0` (in `Affects`, through both loaders:
     `"Modifer": 3` is `has no "Modifier"; skipped`, an entry without `Location` and a `null` one
     `has no "Location"; skipped`; `"Modifier": 0` written out is damroll 0; the good hitroll 3 counts).
6. **Both lists.** Old +2 hitroll and new +3 on the same item produce a specific mixed
   format error and exactly +3 at runtime. A separate body rating 3 still contributes
   −9 AC once. An invalid entry in the new list must not revive the old list.
   - Tests: `ItemModifierContentTests.BothLists_AreAnError_AndOnlyTheNewOneCounts` (hitroll 3 and armor class −9; the
     one finding is `Mixed item modifier formats` at `zones/zone_030_Test.json, object 3060 (a breastplate)`:
     `has both 'modifiers' and 'Affects'; only 'modifiers' counts, 'Affects' is skipped`),
     `ItemModifierContentTests.AMistakeInTheNewList_DoesntBringTheOldOneBack` (`hitrol`: armor class −9 only, a mixed
     and an unknown error).
   - `ItemModifierContentTests.BothLoaders_WearAnItemAlike_AndScaleItsArmorBySlotsTheSame`: the same breastplate,
     `[ "Take", "Body" ]` as `WearSlots` or as `WearFlags`, through the zone loader and the standalone one: the same
     wear slots and −9 either way (with only `WearFlags` read by the zone loader, the `WearSlots` case fails).
   - `ItemModifierContentTests.AModifiersListThatIsntAList_IsAnError_AndDoesntBringTheOldOneBack`
     (`"modifiers": { "stat": "hitroll", "modifier": 3 }` beside a populated `Affects`, in a zone with a second room,
     a mob and a second item: a mixed-format error and `Malformed item modifier` at `..., modifiers`:
     `is { "stat": "hitroll", "modifier": 3 }, not a list; skipped`; the breastplate keeps its −9 and gets neither
     hitroll; both rooms, the mob and both items load; the check counts 2 errors; the standalone loader gives the
     same), `AnAffectsListThatIsntAList_IsAnError_AndTheItemStillLoads` (the old list, through both loaders),
     `AnEmptyOldList_BesideTheNewOne_IsAllowed` (`"Affects": []` beside `modifiers`: no finding, hitroll 3, through
     both loaders), `ANullModifiersList_IsAnError_AndDoesntBringTheOldOneBack` (`"modifiers": null` beside a populated
     `Affects`: the mixed-format error and `is null, not a list; skipped`; neither hitroll counts).
7. **Import and compatibility.** Import legacy object indices 18 (+2 hitroll), 22
   (+5 saving magic), 17 (flat armor) and 9 (Age). Check emitted JSON and reload it
   through the server. Compare with old-format fixtures through both loaders. C index
   15 means Gold while saved C# location 15 means Armor. Never conflate them. Preserve
   unsupported data and surface diagnostics. Keep legacy `None` with amount 0 a no-op.
   - Tests: `ItemModifierContentTests.ImportedBonuses_AreWrittenByStatKey_AndLoadThroughTheServer` (A lines 18 2,
     22 5, 17 −3, 9 40, 15 100 and 0 0 are written, with no `Affects`, as
     `"modifiers":[{"stat":"hitroll","modifier":2},{"stat":"saving_magic","modifier":5},{"stat":"armor_class","modifier":-3},{"stat":"age","modifier":40},{"stat":"gold","modifier":100},{"stat":"none","modifier":0}]`;
     through both loaders they are hitroll 2, saving magic 5 and armor class −3, with a warning each for age and gold
     and nothing for none),
     `ItemModifierContentTests.TheOldFormat_LoadsTheSameAsTheImport_ThroughBothLoaders` (`Armor` and `ArmorClass`
     flat, `Age` and `Gold` warnings, `None` 0 nothing),
     `ItemModifierContentTests.ALegacyBonus_CountsOnceTheCatalogHasItsStat` (with a catalog that has a modifiable
     `age`, `{ "stat": "age", "modifier": 40 }` binds with no finding; with the game's, it is the inactive warning). A saved affect at C# location 15 is armor class
     (`EffectiveStatsTests.ArmorClass_CountsBothArmorLocations_FromAffectsAndGear`, unchanged).
   - The real zones: `ContentValidatorTests.Validate_RealZones_HaveNoOpenErrorsOrWarnings` now checks the item findings
     too. They are 34 warnings: 32 `Age`, one `Height` (13148) and one `Weight` (14304), of which three come from
     `content/objects/objects.json` (objects 2416, 2445 and 13100, which no active zone file has). Each is accepted in
     `content/meta/accepted-findings.json` for its file, object and field, with the legacy line it would have changed.
     Object 13115 is in two zone files (64 and 131), so its entry names no file. A new typo on an accepted item is
     still open: `ItemModifierContentTests.AnAcceptedItem_StillFailsOnAFreshTypo` (the cap with an `Inteligence` added
     at `Affects[4]`, checked with the real accepted list).

The full suite: 1385 tests, all passing but `LegacyImporterTests.ImportAsync_WritesObjectData`, which fails at
`9d3171f` too (1326 of 1327 there). Build warnings are the same nine.
`--validate` exits 0 with the 34 item findings accepted; the server started in the worktree, logged no warning and
listened.

A new stat's generated `Resolve`, in `src/EliteMud.Application/obj/Debug/net11.0/generated/`:

```csharp
partial class MaxMana
{
    public static int Resolve(global::EliteMud.Application.Stats.StatReader stats, global::EliteMud.Game.ICombatant combatant) =>
        stats.Modified<global::EliteMud.Application.Stats.MaxMana>(combatant);
}
```

## What changed

- Game: an item's bonuses are `ObjectDefinition.Modifiers`, a list of `IStatModifier` (an amount; the stat is in the
  implementation's type), with no location code. `ObjectAffect` is gone.
- Application, `Stats/`:
  - New modifiable stats, each with its player and mob base and its limits: `Dexterity`, `Constitution`, `Charisma`
    (0 to the race's maximum, 25 for a mob), `Intelligence` and `Wisdom` (the same; they were adapted reads),
    `Damroll`, `ArmorClass` (no limit), `MaxHit` (at least 1), `MaxMana` and `MaxMovement` (at least 0, a mob's from
    0), `SavingPhysical`, `SavingMental`, `SavingMagic`, `SavingPoison` (a player's from 0, a mob's its own or level /
    2, no limit) and `MagicResistance` (a mob's own or 0, no limit; `MagicResists` still counts at most 85). Keys:
    `dexterity`, `constitution`, `charisma`, `intelligence`, `wisdom`, `damroll`, `armor_class`, `max_hit`,
    `max_mana`, `max_movement`, `saving_physical`, `saving_mental`, `saving_magic`, `saving_poison`,
    `magic_resistance`. `StrengthAdd` and `ToHit` stay read-only.
  - `StatModifier<T>` implements `IStatModifier`. The catalog lists a modifiable stat as `ModifiableStatInfo<T>`, which
    makes its modifiers (`Modifier(amount)`), and a read-only one as a `StatInfo`, which makes none; `Modifiable` is
    which of the two it is.
  - `WornItems`, the source of worn items' modifiers: each worn item's `StatModifier<T>`s of the stat read, with the item
    and its slot. `LegacyLocations` lists every location code's stat (Armor and ArmorClass both armor class) and turns
    only active affects into modifiers. `LegacyReads` keeps only exceptional strength.
  - A modifier carries where it comes from (`WornItem(slot, item)` or `ActiveAffect(affect)`).
    `StatReader.Breakdown<T>` gives a `StatBreakdown`: the base, every modifier with its source, and the value, by
    the same base and limits as `Read<T>`, with `Gear` and `Affects` subtotals. `Modified<T>` only sums.
- `EffectiveStats` reads by location code through `LegacyLocations` for every code (0 for a code with no stat);
  `ByLocation` and its base and limit switches are gone. `AffectBonus` and `GearBonus` are the breakdown's subtotals,
  and `Breakdown<T>` is new. The `stat` command takes its gear and spell subtotals from typed breakdowns.
- `ItemModifierBinder` (Application, `World/Validation`): binds a key to the catalog's stat when it is modifiable;
  otherwise an `Unknown item modifier` error (with the closest modifiable key within two letters) or a
  `Read-only item modifier` error. It also makes the `Inactive item modifier` warning and the
  `Mixed item modifier formats` error. `ContentValidator.Validate` takes what loading found and applies the accepted
  findings to it.
- Server: the content adapter, `ContentLoader.ItemModifiers.cs`, reads `modifiers`, or else `Affects` with its old
  spellings, then the armor and weapon details, as before. It reads both lists, and each bonus in them, as written
  (`JsonElement`), so a list or a bonus of the wrong JSON type is a finding, not a zone file that fails to load. Both
  loaders read an object with the same `ParseObjectDefinition`. Both item loaders (`LoadFromZoneFiles`, including its
  standalone `objects.json`, and `LoadObjects`) use it and return its findings, at
  `<folder>/<file>, object <id> (<short description>), <field>[<index>]`. Startup puts them in the content check
  summary; `--validate` lists them. The loaders take the catalog, the game's by default.
- Legacy importer: A lines are written as `modifiers` by stat key (`LegacyImportLookup.ModifierFromApply`), the apply's
  name for one with no stat (`age`, `gold`, …), `apply_<n>` for an unknown number with an import log warning.
- `content/meta/accepted-findings.json`: the 34 inactive item bonuses. `docs/content-schema.md`: the `modifiers` field.

## Different on purpose

- A misspelled or unknown bonus, a number as a location, a read-only stat and an item with both lists are now errors in
  `--validate`, and inactive legacy bonuses (age, height, weight) warnings. Before, the zone loader made them `None`
  silently. The game plays the same: those bonuses did nothing before either.
- The standalone loader (`LoadObjects`, used only when there is no `zones/` folder) now reads items like the zone
  loader. Before, it took a location only by its C# enum name or any number (`Enum.TryParse`), so `Hit`, `Mana` and
  `Move` were dropped and `"99"` became an undefined code, and it didn't turn armor and weapon details into bonuses.
- An item's `Affects` count as present only when the list has entries, since the legacy import wrote an empty one for
  every item: `"Affects": []` beside `modifiers` is no mixed-format error.
- `None` with an amount other than 0 is now an inactive warning; before it was nothing, silently.
- A bonus with no stat or no amount, or a `null` one, is an error and skipped, in either list (`stat` and `modifier`,
  or the old `Location` and `Modifier`); a missing amount is not taken as 0, and a missing old location is
  `Incomplete item modifier` rather than an unknown stat `''`. A list written as `null` is a list that isn't a list,
  not a missing one. The real content has none of these. A bonus of the wrong JSON type (`"modifier": "3"`, `"stat": 5`), in either list, is an error at its
  field and skipped, as written, and so is a list that isn't a list (`"modifiers": { ... }`), whose item keeps its
  other bonuses and not the old list's; before, either made the whole zone file fail to load, with only a log line.
  A legacy name such as `age` stays inactive only while the catalog has no stat with that key.
- The zone loader now reads where an object is worn from `WearSlots`, else `WearFlags`, as the standalone loader did,
  and both scale the armor rating by those slots. The two objects of the test zone 999 (99901, 99902) have only
  `WearSlots`, so they can now be held and worn as a shield. The standalone loader now also reads `Flags` before
  `ExtraFlags`, as before, skips an object without a name (none in `objects.json`), and gives one without a type
  `Unknown`, as the zone loader does.
- `Get`, `AffectBonus` and `GearBonus` by `AffectLocation.Armor` now read armor class, as `ArmorClass` does. Before,
  they summed only what carried the Armor code, without a base. Nothing called them with it.
- The legacy importer writes `modifiers` instead of `Affects`. The checked-in zone files are unchanged.

## Left for later

- Active affects, saved characters and old callers still use location codes, through `LegacyLocations`: Armor, Bless
  and every affect, `Get`, `AffectBonus`, `GearBonus`, `Saves`, the score and regeneration reads.
- Age, height, weight and the other legacy bonuses with no stat stay inactive (34 accepted findings).
- Legacy scales armor by the slot it is worn in and only for armor (`apply_ac`, handler.c:818–838, hold 0); the port
  still uses the item's wear flags and any item type.
- An object in more than one zone file (such as 13115, in zones 64 and 131) is the one from the file read last, in the
  order the file system lists them.
- A player's saves and magic resistance start at 0 and a mob's max mana and movement at 0, as before.
- Any other part of a zone file of the wrong JSON type, outside the bonus lists, still makes the whole
  file fail to load with a log line and no finding, so `--validate` doesn't fail on it.
- `--validate` reads only `zones/`; without it, it exits 1 as before, though startup's standalone fallback now
  reports item findings in its log.
- A stat that is both calculated and modifiable, and Damage's strength bonus as a stat, as in #179.
