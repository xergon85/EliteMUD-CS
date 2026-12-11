# You can see your spells and skills, as in legacy

## Why

> bit awkward when we havent added the spells and skills infos, so i cant actually see the values in game

What was wrong before:

- There is no `spells`. `skills` (`SkillsCommandHandler`) lists 5 of the 12 skills from a list in the code, so track, backstab,
  rescue and the extra attacks never show. `skills i` shows a made-up list, the same for every class.

How legacy does it (`do_practice`, act.other.c:476, and `practices`, spec_procs.c:281):

- "You have got N practice sessions left.", then "These are the skills you know:" or "These are the spells you know:", in two
  columns, in the order of their numbers. A spell shows its number first. A skill or spell your class doesn't learn gets a `*`.
- How well is a word, from `how_good` (spec_procs.c:67): (awful) up to 10, (poor) 20, (bad) 40, (average) 55, (fair) 70,
  (good) 80, (very good) 85, (excellent) 95, (Superb) above.
- `skills i` and `spells i` list what your class learns, by level.

## Shape

Both are commands of their own that list what the character knows, from the skill and spell data, so a new one shows up by
itself. They take an `ICombatant`.

| Legacy | Here |
|---|---|
| The two columns, the order, the spell number, the words | The same |
| How well | The word and the number: `(Superb) 100%` |
| Practice sessions, the `*`, and `i` | Not yet: they need the class tables (#27) |

## Choices

- **The number next to the word.** Legacy shows only the word, so 96 and 100 look the same. The owner: "i like b, atleast for
  now, makes it easier to debug."

## Scenarios

The tests are in `SpellsAndSkillsCommandTests`.

1. **You see your spells.** A caster with magic missile at 100 and armor at 95 types `spells` and sees "These are the spells you
   know:" and, in two columns in the order of their numbers,
   `  1 armor                 (excellent)  95% |  32 magic missile            (Superb) 100%`. The colours are legacy's.
   - Tests: `Spells_AreListedInTwoColumns_ByNumber_WithTheWordAndTheNumber`,
     `Spells_AreInTheOrderOfTheirNumbers_WhateverTheOrderOfTheData`,
     `Spells_InLegacysColours`,
     `Spells_AnOddOneOut_EndsTheLastLine`
2. **You see all your skills.** `skills` lists every skill you know, track, backstab, rescue and the extra attacks too, in the
   order of their numbers, with the word and the number.
   - Tests: `Skills_AreAllListed_ByNumber_WithTheWordAndTheNumber`
3. **The words are legacy's.** 1-10 (awful), 11-20 (poor), 21-40 (bad), 41-55 (average), 56-70 (fair), 71-80 (good), 81-85
   (very good), 86-95 (excellent), 96 and up (Superb).
   - Tests: `TheWords_AreLegacys`
4. **Nothing known.** A character who knows no spells sees the heading and no lines, as in legacy; the same for skills.
   - Tests: `NoSkillsKnown_ShowsTheHeadingAlone`,
     `NoSpellsKnown_ShowsTheHeadingAlone`
5. **`i` waits for the class tables.** `skills i` and `spells i` answer "What your class learns can't be shown yet." instead
   of a made-up list. As in legacy, only the first letter counts, so `skills info` is the same.
   - Tests: `TheClassLists_AreNotThereYet`
6. **It works in a fight, asleep and during a wait.** Legacy allows it from sleeping (`POS_SLEEPING`), and it isn't refused
   during a wait.
   - Tests: `ItWorks_InAFight_Asleep_AndDuringAWait`

What must stay the same: `skill` still works for `skills`. Nothing else changes.

## What changed

- `SkillsCommand` and `SpellsCommand` are `ICommand`s in Application. They go through the skill and spell data by number and
  show each one the character has above 0 (`ICombatant.GetSkill`, `GetSpell`). A new skill or spell in the content shows up by
  itself.
- `PracticeList` holds what both share, after legacy's `practices`: the heading, two entries to a line with " | " between, and
  how well as the word and the number. An entry is laid out as in legacy: `#r%-20s`, a space where the `*` would be, then the
  word right-aligned in `#b` (14 wide for a skill, 12 for a spell, after `#y%3d` for its number). The number follows, 3 wide,
  so the columns stay straight.
- The old `SkillsCommandHandler` is gone, and with it its entry in `player-only-types.json`.
- `spells` and `skill` are allowed during a wait, next to `skills`. Before, `skill` was refused during a wait though `skills`
  wasn't.

## Different on purpose

- The number after the word: `(Superb) 100%` (the owner's choice above).
- No "You have got N practice sessions left." line and no `*`: both need the class tables (#27). Without the practice line there
  is no blank line above the heading, and the list doesn't end with a blank line either.
- With an odd number of entries, legacy ends the last line with " | ". Here it ends with the entry.
- The heading drops legacy's "(* = Special/Extra Skill)" with the `*`.

## Left for later

- The practice sessions line, the `*` for what your class doesn't learn, and the class lists for `skills i` and `spells i`
  (#27).
- `practice` at a guildmaster.
