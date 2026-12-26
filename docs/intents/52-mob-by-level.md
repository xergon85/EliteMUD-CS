# A mob is what its level says, unless its file says otherwise

## Why

In legacy the Janitor, level 1, has 41 hit points. Here he had 10, the wrong armor, and Thor got 1 experience point for
killing him. The legacy files of 391 mobs say only level and sex, and legacy works out the rest from the level. The
import had written zeros instead. No mob had abilities of its own either: all had 10 in everything. And every young
spider had the 610 hit points its dice could give at most. Now the game knows what is normal for a level, a zone file
says only what is special about a mob, and each mob rolls its own hit points.

## Shape

**One place knows what a mob of a level is:** `MobByLevel` in `EliteMud.Game`. It is asked for every mob, so there is no
"automatic" kind of mob, in the code or in the content.

**What is written wins, one value at a time.** `ContentLoader.ReadNumbers` puts the two together, for both loaders. A mob
with only its hit dice written has its level's armor, and one with only its strength written has its level's dexterity. A
written `0` is 0.

| Value | From the level | Level 1 | 10 | 30 | 109 |
|---|---|---|---|---|---|
| Hit dice | `1d<level>`, + level × 15 + 25 | 41 | 176-185 | 476-505 | 1661-1769 |
| Armor class | 100 - 10 × level / 1.8, decimals cut off | 94 | 44 | -66 | -505 |
| Experience | a tenth of what a warrior needs at the level | 266 | 2,133 | 100,000 | 4,000,000 |
| Strength | 9 + level / 10 | 9 | 10 | 12 | 19 |
| Intelligence, wisdom | 9 + level / 12 | 9 | 9 | 11 | 18 |
| Dexterity, constitution | 9 + level / 8 | 9 | 10 | 12 | 22 |
| Charisma | 9 + level / 16 | 9 | 9 | 10 | 15 |

The formulas are legacy's (`character_with_EEMMS`, db.c:1276; `set_character_abilities`, db.c:1249; `exp_needed`,
limits.c:149). What a warrior needs is the content's `mobXpCurve`, the only rule the loaders have to know.

**Each mob rolls its own hit points** when it enters the world, and starts with all of them. The definition has the
dice (`MobDefinition.HitDice`) and the mob its own maximum (`MobInstance.MaxHitPoints`). Whoever asks for a mob's maximum
asks the mob: healing, `consider`, fleeing and its own hunting.

**Hit dice are read in one place,** `HitDice.Parse`: `"60d10+10"`, `"2d6"`, `"3d8-4"`, or a plain number.
In a file the number can be without quotes: `5000` and `"5000"` mean the same, with the same limits. Dice need quotes.

**A mistake is an error at its field,** at startup and in `--validate`, as with a weapon's damage type: `zones/…, mob 3098
(a troll), Resources.HitDice: '60x10' is not hit dice`. The mob gets its level's hit dice, and the rest of it and its zone
load as usual (`HitDiceBinder`). A field that isn't there is not a mistake.

**The import writes only what the legacy file says.** Types `S` and `A` have no abilities. Type `A` has no hit dice, mana,
movement, armor class, to-hit and damage bonus, attacks, gold or experience either.

## Choices

- **The game works it out, not the import,** chosen by the owner. The zone files then say what is special, and a changed
  level changes the mob. The cost: a builder who forgets a boss's hit dice gets a normal mob, and no error.
- **One rule for all mobs.** Legacy has three kinds of files, and only one of them gets its hit points from the level.
- **What a mob is now, how it hits right after** (#34), chosen by the owner. Attacks and to-hit are as before, so until
  then the 391 have legacy's hit points and blows that are too hard. Strength and dexterity do count from now on: high
  levels hit a little harder and are harder to hit.
- **Rolled hit points in the same job** (#104), chosen by the owner.
- **A plain number is allowed.** Evil (5791, level 109) has `5000` in legacy's file. Legacy's reader leaves the numbers
  of the mob before it in the dice, and ours gave 1,090. It plainly means 5000.
- **With or without quotes,** chosen by the owner. The brief made `5000` without quotes an error, and a builder would
  have been told that 5000 is not hit dice, such as "5000". The import still writes a text.
- **A roll is at least 1.** `3d8-4` can come to -1, and nobody should enter the world dead.
- **A tenth of the curve at every level,** confirmed by the owner for level 109: 4,000,000.

## Tests

- `HitDiceTests`: what can be read and what can't, and the lowest and highest roll.
- `MobByLevelContentTests`: the table, one written value at a time, the mistakes through both loaders, the real content
  and the import.
- `MobHitPointsTests`: two of the real young spiders, the world's dice, and healing.
- `ConsiderCommandTests` (a mob that rolled low), `MeleeRollTests` (the damage of the Janitor and the cityguard, and
  strength from the level) and `CombatExperienceTests` (66 for the Janitor).

## Not this time

Mobs' own attacks, their words and their to-hit (#34). Gold, mana and movement. Skills by class (#72). Healing over time,
race resistances and mobs' effects. Showing gods the numbers worked out, and the old fallback `content/mobs/mobs.json`
(both parked). The hit points in legacy's old mob format, which the import still drops: no mob in `zones/` has it.
