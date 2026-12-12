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
- The importer loses its place: in `400 500 100 3d6+9-1` the `-1` ending the attacks is glued to the dice, so it reads the
  next mobs' data as resistances. Mob 12077 (the Roman general) has some 50 entries like `Resist_0:524432`; 16 mobs have
  impossible values.
- Both kinds are stored as `Resist_N`, so `Resist_4` is slot 4 (magic resistance) or spell 4 (blindness).
- Nothing reads them: every mob resists with the defaults.

```json
"Saves":   { "Physical": 15, "Mental": 15, "Magic": 15, "Poison": 15, "MagicResistance": 50 },
"Resists": [ { "Type": "Charm", "Percent": 100 }, { "Type": "Bash", "Percent": "Level2" } ]
```

The importer is fixed and writes these two fields; every skip or fix is logged with its reason. `EffectiveStats.Base` uses a
mob's own saves where content gives them, else legacy's defaults. The list is imported and loaded, but nothing reads it yet.

## Choices

- **Import both kinds right, use only the saves now.** Options were: A, this; B, also cut every damage by the list
  (fight.c:858) and add the race tables, which mixes the importer and combat in one pull request, as #169 chose not to; C,
  only the `R` line and the five values, leaving the list broken for the next job to fix in the same parser. The owner chose
  A. The list's use is parked.

## Scenarios

1. **A mob's `R` line counts.** A mob whose legacy `R` line is `-1 -1 -1 -1 50` has magic resistance 50 and level / 2 in the
   four saves; `0 0 0 0 10` gives 0, 0, 0, 0 and 10; a value over 100 is 100. With rolls fixed, magic missile at it is stopped
   as #169's rule says (`ResistanceTests` style).
   - Tests: importer tests for the line, `ResistanceTests` for the effect.
2. **Old-format mobs keep their five values.** A mob in legacy's long format gets the five numbers it lists, capped as legacy
   does.
3. **The importer keeps its place.** `3d6+9-1` reads as the dice 3d6+9 and the end of the attacks. Mob 12077 has no
   resistances (its lists are all empty), and the mob after it is imported whole. No mob in the imported content has a save
   or percent outside what legacy allows (0 to 100, -100 to 100 for the list, or a level code).
4. **The list is imported apart from the saves.** A mob with `7 100 38 100 40 100 -1` gets charm, sleep and summon 100 in
   `Resists`, named, and nothing in `Saves`; level codes come out as `Level`, `Level2`, `Level3`. A number the importer can't
   name is kept as its number, with a warning.
5. **Without anything in content, a mob resists as today.** A mob with no `Saves` has legacy's defaults (#169's scenario 3
   still passes); content written before this change still loads, with a warning for the old `Resistances` field, which is
   ignored.
6. **Every skip or fix is logged**, with the mob and the reason (the importer's log), e.g. an `R` line with fewer than five
   numbers.

What must stay the same: players' resistances; how the two rolls work (#169); every other field of every mob, apart from
those that were wrong because of the misread (say which in the archive file).

What players notice: mobs that should resist magic do (many have magic resistance 20 to 50 in legacy); a few mobs that were
broken by the misread import are right.

## Not this time

- Using the list: damage cut by type (fight.c:858), negative values as extra damage, the race tables, blocking charm, sleep
  and summon (parked).
- The gods' `stats mob` (parked).
- Players' resistances from race or class.

## Question

Work stopped before any code, on two things found while reading legacy and re-running the importer as it is on main.

### 1. The importer is already fixed; the content is stale, and a fresh import changes much more than resistances

The misread in "What is wrong today" is in `content/mobs/mobs.json`, not in today's importer. The parser already splits
`3d6+9-1` into the dice and the end of the attacks (`LegacyImportParser.ReadDiceString`, from 976a25e "Match legacy string
and number reading so no mobs are dropped"), and reads `~~` as legacy does. `mobs.json` was last written in 2df45c5, before
that fix and before 0023607 ("Import only what the original loaded"). Re-running the import on main, unchanged, into a copy of
`content/`:

- Mob 12077 has no resistances and its attack is `3d6+9`; no mob has a value outside legacy's range. Scenario 3 already holds
  for the importer; only the content is wrong.
- `mobs.json`, beyond `Resistances`:
  - 39 mobs the misread dropped come back (9309-9332 in Galaxy, after 9308's `~~`; 502, 505, 507, 511, 3097, 12026, 12036,
    12078, 12080, 12083, 12620, 14921, 15404, 18221, 18224). The committed zones already reset all but 15404.
  - 16 mobs the misread broke change gold, experience, attacks, skills, sex, action or position (12025, 12035, 12077, 12079,
    12082, 3096, 12619, 18220, 18223, 15402, 501, 504, 506, 510, 9308, 14920).
  - From the skipped files (0023607), not the misread: the 25 Gnome City mobs from `mob/15.mob` (1500-1526) and 6514, 6516,
    6517 from `mob/65.mob` go, and 6500-6511 change name, level, flags and more (they now come from the file legacy loads).
    The committed `zones.json` still resets 1500-1526 in zone 15 and 6514-6517 in zone 65.
- `rooms.json` and `zones.json` change too (150 rooms gone, 21 new, `SourceFile` on most rooms; zones' `Active`,
  `ResetCommands`, `SourceFile`), which this job doesn't touch.

Options:
- **A. Take the fresh `mobs.json` whole**, with the two new fields. All mob changes above land here, including the skipped
  files' ones, and zones 15 and 65 would reset mobs that no longer exist until `zones.json` is refreshed. Not recommended.
- **B. Take only what the misread broke.** Write the fresh import's mobs for the 39 dropped and 16 broken ones, and the two
  new fields on every mob; keep the 1500s and 6500s as committed (they'd get no `Saves`/`Resists`, so legacy's defaults).
  Needs a one-off merge by mob id, which is a special case, so not done without asking.
- **C. Refresh all content from the importer first, as its own job** (mobs, rooms, zones, reviewed together), then this job
  on top, where a re-import changes only `Saves`/`Resists`. Recommended: it matches the rule that a re-import changes nothing
  else, and the zone 15/65 question belongs with the zones.

### 2. Legacy throws away the old-format mobs' five values

Scenario 2 says a mob in legacy's long format keeps the five numbers it lists, capped. Legacy reads them (db.c:1596) and then
overwrites them for every mob, whatever its format: four saves at level / 2 and magic resistance 0 (db.c:1668-1670, after the
format branches). Only an `R` line changes them, and it caps at 100; the long-format read never caps. No mob in the files
legacy loads uses the long format (2189 `S`, 427 `A`), so the choice changes no content either way.

Options:
- **A. As legacy:** read and drop the five numbers, with a log line naming the mob; an `R` line still counts. Scenario 2 is
  reworded to "old-format mobs get legacy's defaults". Recommended.
- **B. As the scenario says:** keep the five numbers, capped at 100, written as `Saves`, and note it under Different on
  purpose.
