# Mobs resist spells with their own resistances, as in legacy

## Why

> mobs should resist spells like in legacy

Legacy mobs have their own resistances (the `R` line of a mob, and per-race tables). Ours are imported wrong (content holds
values like `Resist_0:524432`) and nothing reads them, so a mob resists only through what #169 gave every character.

## Shape

Legacy has two kinds of mob resistance:

| | What | From | Does |
|---|---|---|---|
| The five saves | physical, mental, magic, poison, magic resistance (`specials2.resistances`) | level / 2 and 0 by default (db.c:1669, done in #169); overridden by the mob's `R` line, -1 keeps the default, capped at 100 (db.c:1688, 221 mobs); old-format mobs list all five (db.c:1596) | `MagicResists` and `Saves` (#169) |
| A list per spell, skill or weapon type | e.g. charm 100, sleep, bash 100, pierce 90; LVL/LVL2/LVL3 (-101..-103) mean level, 2x, 3x (`to_percentage`, utility.c:74) | the mob's own list (db.c:1644, 132 mobs) or its race's table (`npc_resistance_table`) | cuts every damage of that type (fight.c:858), blocks charm/sleep/summon |

What is wrong today:
- The server loads mobs from the per-zone files `zones/zone_*.json` (`ServerBootstrap`, `ContentLoader.LoadFromZoneFiles`),
  written on 2026-10-11 (11ec8e0) by the importer and `elitemud-import group` (`src/EliteMud.Cli/ZoneGrouper.cs`). The
  importer already reads `3d6+9-1` right (976a25e), so that content is clean: mob 12077 has attack `3d6+9` and no
  resistances. `content/mobs/mobs.json`, `rooms.json` and `zones.json` are an old fallback from January, used only when
  `zones/` is missing; they still hold the misread (`Resist_0:524432`) but are not loaded. Leave them alone (parked).
- Both kinds are stored as `Resist_N` strings (194 mobs in `zones/`, e.g. `"Resist_4:30"`, `"Resist_40:100"`), so
  `Resist_4` is slot 4 (magic resistance) or spell 4 (blindness).
- Nothing reads them: every mob resists with the defaults.

```json
"Saves":   { "Physical": 15, "Mental": 15, "Magic": 15, "Poison": 15, "MagicResistance": 50 },
"Resists": [ { "Type": "Charm", "Percent": 100 }, { "Type": "Bash", "Percent": "Level2" } ]
```

The importer and the grouper write these two fields into each mob in `zones/zone_*.json`, and `LoadFromZoneFiles` reads them; every skip or fix is logged with its reason. `EffectiveStats.Base` uses a
mob's own saves where content gives them, else legacy's defaults. The list is imported and loaded, but nothing reads it yet.

## Choices

- **Import both kinds right, use only the saves now.** Options were: A, this; B, also cut every damage by the list
  (fight.c:858) and add the race tables, which mixes the importer and combat in one pull request, as #169 chose not to; C,
  only the `R` line and the five values, leaving the list broken for the next job to fix in the same parser. The owner chose
  A. The list's use is parked.

- **Aim at the content the server loads.** While building, the agent found that the importer bug this job was shaped
  around was already fixed, and that a fresh import differs a lot from `content/mobs/mobs.json`. That file turned out to be
  the old fallback; the loaded `zones/` files are from the fixed importer. Options were: A, go on with this job against
  `zones/`, and park cleaning up the stale fallback; B, first a separate job refreshing all content. The owner chose A.

- **Old-format mobs' five values are dropped, as in legacy.** Options were: A, as legacy, read, drop and log them; B, keep
  them, capped at 100, as different on purpose. The owner: "a and we should add a note that we want to look into enabling
  them later". It goes under Left for later.

## Scenarios

1. **A mob's `R` line counts.** A mob whose legacy `R` line is `-1 -1 -1 -1 50` has magic resistance 50 and level / 2 in the
   four saves; `0 0 0 0 10` gives 0, 0, 0, 0 and 10; a value over 100 is 100. With rolls fixed, magic missile at it is stopped
   as #169's rule says (`ResistanceTests` style).
   - Tests: `LegacyMobResistanceTests.AnRLine_SetsTheSavesItGives_AndMinusOneKeepsTheDefault`,
     `LegacyMobResistanceTests.AnRLine_OfZeros_SetsZeros`, `LegacyMobResistanceTests.AnRLine_ValueOver100_Is100_AndLogged`,
     `EffectiveStatsTests.AMobsOwnSaves_ReplaceTheDefault`, `ResistanceTests.AMobsOwnMagicResistance_StopsTheSpell`
2. **Old-format mobs get the defaults, as in legacy.** Legacy reads the five values of a mob in its long format (db.c:1596)
   and then overwrites them for every mob with level / 2 and 0 (db.c:1668-1670); only an `R` line counts. So the importer
   reads them, drops them and logs it, and such a mob has the defaults unless it has an `R` line. No mob legacy loads uses
   that format today.
   - Tests: `LegacyMobResistanceTests.AnOldFormatMob_DropsItsFiveValues_AsLegacyDoes_AndLogsIt`,
     `LegacyMobResistanceTests.AnOldFormatMob_WithAnRLine_GetsTheRLine`
3. **The importer keeps its place.** `3d6+9-1` reads as the dice 3d6+9 and the end of the attacks (already true; keep a
   test). Mob 12077 has no resistances. No mob in `zones/` has a save or percent outside what legacy allows (0 to 100,
   -100 to 100 for the list, or a level code).
   - Tests: `LegacyMobResistanceTests.DiceGluedToTheEndOfTheAttacks_KeepsItsPlace`,
     `MobResistanceContentTests.TheRealZones_HoldOnlyWhatLegacyAllows`
4. **The list is imported apart from the saves.** A mob with `7 100 38 100 40 100 -1` gets charm, sleep and summon 100 in
   `Resists`, named, and nothing in `Saves`; level codes come out as `Level`, `Level2`, `Level3`. A number the importer can't
   name is kept as its number, with a warning.
   - Tests: `LegacyMobResistanceTests.TheList_IsNamed_AndApartFromTheSaves`,
     `LegacyMobResistanceTests.TheList_NamesSkillsWeaponTypesAndSaves`, `LegacyMobResistanceTests.TheList_LevelCodes_AreNamed`,
     `LegacyMobResistanceTests.TheList_KeepsATypeItCannotName_AsItsNumber_WithAWarning`,
     `MobResistanceContentTests.SavesAndResists_Load`, `LegacyImporterTests.ImportAsync_WritesMobData`
5. **Without anything in content, a mob resists as today.** A mob with no `Saves` has legacy's defaults (#169's scenario 3
   still passes); content written before this change still loads, with a warning for the old `Resistances` field, which is
   ignored.
   - Tests: `EffectiveStatsTests.AMobsResistance_StartsAtLegacysDefault`,
     `MobResistanceContentTests.AMobWithNothing_HasNoSavesOrResists`,
     `MobResistanceContentTests.TheOldResistancesField_StillLoads_WithAWarning_AndIsIgnored`
6. **Every skip or fix is logged**, with the mob and the reason (the importer's log), e.g. an `R` line with fewer than five
   numbers.
   - Tests: `LegacyMobResistanceTests.AnRLine_WithFewerThanFiveNumbers_KeepsWhatItHas_AndIsLogged`,
     `LegacyMobResistanceTests.TheList_SkipsAPercentLegacyCannotUse_WithAWarning`,
     `MobResistanceContentTests.AResistPercentThatMeansNothing_IsSkipped_WithAWarning`,
     `MobResistanceContentTests.AResistWithoutAPercent_IsSkipped_WithAWarning`

What must stay the same: players' resistances; how the two rolls work (#169); every other field of every mob, apart from
those that were wrong because of the misread (say which in the archive file).

What players notice: mobs that should resist magic do (many have magic resistance 20 to 50 in legacy); a few mobs that were
broken by the misread import are right.

## Not this time

- Using the list: damage cut by type (fight.c:858), negative values as extra damage, the race tables, blocking charm, sleep
  and summon (parked).
- The gods' `stats mob` (parked).
- Players' resistances from race or class.

## What changed

- The importer writes `Saves` only for a mob with an `R` line, and only the values that aren't -1, so a value it leaves
  out keeps legacy's default. A value over 100 is written as 100, and the cap is logged. An `R` line with fewer than five
  numbers keeps the ones it has and gets a warning. The long format's five values are read, dropped and logged.
- The importer writes `Resists` from the list. A spell or skill gets its legacy name in PascalCase, from `spells[]`
  (spellconst.c:17) and `skills[]` (constants.c:231). A weapon type becomes `Weapon` plus its attack name, so
  `WeaponPierce` (type 402) is kept apart from the skill `Pierce` (375). The saves legacy allows in the list (1000-1004)
  are named after their affect locations. A number with no name is kept as a string (`"614"`) with a warning. A percent
  outside -100..100 and the level codes is skipped with a warning.
- `MobDefinition` loses the `Resistances` strings and gains `Saves` (`MobSaves`, each value optional) and `Resists`
  (`MobResist`, whose `ResistPercent` is either `Fixed` or `TimesLevel`). Both loaders read them, so the zone files and
  the old `content/mobs` fallback behave the same. A non-empty `Resistances` field logs a warning and is ignored.
  `LoadFromZoneFiles` takes an optional logger, as `LoadSpells` already did.
- `EffectiveStats.Base` takes each save from the mob's `Saves`, else level / 2, and magic resistance from `Saves`, else
  0.
- `zones/zone_*.json` was rebuilt with the importer and `elitemud-import group`. On main, unchanged, these steps rebuild
  `zones/` byte for byte. After this change, the only differences are in the mobs. All 2,536 mobs in the files lose
  `"Resistances"`, which held something for 194 of them. 111 mobs gain `Saves` and 116 gain `Resists`. Nothing else
  changes in any mob, room, zone or object, and no other content file changes. The zone files never held the misread,
  so no other field of any mob was wrong.
- The grouper needed no change: it copies each mob's fields as they are.
- The legacy files the importer reads have 131 `R` lines and 116 lists, not the 221 and 132 counted when this was shaped.
  The 20 `R` lines in `mob/154.mob` (The Amazeing Maze) don't reach `zones/`, because the grouper puts none of that file's
  mobs in a zone, before and after this change.
- 104 of the 111 have only magic resistance. The most common list entries are summon (106), charm person (104), sleep
  (102) and bash (53). Two mobs in zone 131 (13117, 13148) list type 614, which legacy doesn't define.
- The 40 or so test mobs built by position lose the `Resistances` argument.

## Different on purpose

- An `R` line with fewer than five numbers: legacy's `fscanf` would leave the missing ones at whatever its variables held
  from the previous mob. Here they keep the default, with a warning. No mob in the legacy files has one.
- An entry in the list with a percent legacy couldn't mean (outside -100..100 and not a level code) is skipped with a
  warning. Legacy would have used it. None are left in the files the importer reads.

## Left for later

- Enabling the old-format mobs' five values: legacy drops them, and so do we for now. The owner wants to look into using
  them later. No loaded mob uses that format today.
- Using the list: cutting damage by type (fight.c:858), negative values as extra damage, the race tables
  (`npc_resistance_table`, used when a mob has no list of its own), and blocking charm, sleep and summon (parked).
- The gods' `stats mob` (parked).
- Players' resistances from race or class.
- Cleaning up the stale fallback in `content/mobs`, `content/rooms` and `content/zones`. It dates from January and still
  holds the misread values such as `Resist_0:524432` (parked).
