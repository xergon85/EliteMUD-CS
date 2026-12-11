# Known skills and spells are saved by their number, and nothing a character knows is lost when loading fails

## Why

> "it shouldnt be an enum really" (about `SpellType`)

> "we also talked about skill ids being stored as enums"

> "It needs to log there was a discrepency" (#164; done: `SavedJson` warns)

Known skills and spells were saved by their enum name, `{"SecondAttack": 85}`. Renaming a member dropped that skill or spell
from every character: the load warned and skipped it, and the next save wrote the list without it. One rename was already
patched by hand (`CureSeriousWounds`, which is now `CureCritic`). The enums already hold the legacy numbers, the same `id` as in
`skills.json` and `spells.json`; that number is what should be saved.

## Shape

```
saved:   Skills = {"326": 85, "323": 40}          was {"SecondAttack": 85, "Kick": 40}
load:    a number → the skill or spell with that number in the content
         an old name → as today (CureSeriousWounds included), so old saves load
         anything else → warned, and kept aside
save:    numbers; what was kept aside is written back as it was
```

The same for `LastSkillgainTimes` and `LastSpellgainTimes`. No database migration: a character's fields turn into numbers the
first time they are saved.

What was kept aside needs no new field on `PlayerState`: the save worker reads the stored row fresh before each save
(`CharacterSaveQueue`), so `CharacterMapper.UpdateCharacterFromPlayerState` can take the entries it doesn't know from the
stored JSON and write them back.

## Choices

- **Split in two.** This job saves by number and loses nothing. Replacing the enums with a small `SkillId`/`SpellId` type is the
  first step of spells as data (#31), since it only pays off once a new spell needs nothing but data. Not one job: 287 uses in 47
  files on top would be too big to review. The owner chose this split.
- **Losing nothing is done here**, not as its own job: before, what couldn't be read was logged (`SavedJson`), then written over
  at the next save (#118). The likely cause is a rename, which this job takes away. The owner chose to fold it in.
- **A whole field that can't be read** (damaged JSON, not one unknown entry): the load warning holds the old text in full, so it
  is in the log file and can be put back by hand, and the next save writes the new value. Not: leaving the old text and not
  saving that field, which loses the player's new progress; not: refusing to save the character, which loses everything else.
  The owner chose the warning with the old text. It goes in `SavedJson`, so it counts for every saved JSON field.

## Scenarios

The tests are in `CharacterMapperPersistenceTests`.

1. **Saved by number.** A character with kick at 40, second attack at 85 and magic missile at 70 is saved as
   `{"323":40,"326":85}` and `{"32":70}`. Their skill and spell gain times are saved by number too.
   - Tests: `Save_KnownSkillsAndSpells_ByTheirNumber`
2. **Old saves still load.** A row saved by name (`{"Kick":40}`, and `CureSeriousWounds`) loads exactly as before, with no
   warning; the next save writes numbers.
   - Tests: `Load_ASaveByName_LoadsAsBefore_AndIsSavedByNumber`
3. **What the game doesn't know is kept.** A row with `{"Kick":40,"999":50,"FireBreath":20}` loads with kick 40 and a warning for
   each of the other two. The next save writes kick by number and `"999":50` and `"FireBreath":20` back as they were. The same
   for spells and the gain times.
   - Tests: `WhatTheGameDoesntKnow_IsWarnedAbout_AndSavedBackAsItWas`
4. **A field that can't be read keeps its text in the log.** `Skills` holding `{"Kick":4` loads with no skills and one warning
   that holds `{"Kick":4` in full. The next save writes what the character knows by then. This counts for every field read
   through `SavedJson`: aliases, affects, inventory and equipment too.
   - Tests: `Skills_ThatCantBeRead_AreInTheWarning_AndTheNextSaveWritesWhatTheCharacterKnows`,
     `Load_AFieldThatCantBeRead_IsReported_AndLoadsAsNone`,
     `Load_AnEquippedItemThatCantBeRead_IsReported_AndLoadsAsNew`
5. **Save, then load, gives the same character.** Skills, spells and both gain times come back equal, with no warnings.
   - Tests: `SaveThenLoad_GivesTheSameSkillsAndSpells`

What must stay the same: no database migration and no column changes; the enums `SkillType` and `SpellType` stay, with the same
names and numbers; affects, aliases and inventory are saved as before; `skills`, `spells`, `setskill` and `setspell` show and do
the same.

What players notice: nothing. A rename in the code no longer takes a skill or spell away from anyone.

## Not this time

- `SkillId` and `SpellId` instead of the enums: the first step of spells as data (#31, parked).
- Checking a known skill or spell against the class tables (#27).
- The rest of #118: a character store, snapshots, and a load that waits for a pending save.
- Affects are already saved by number (`AffectDto.Type`); their numbers are left as they are.

## What changed

- `CharacterMapper` reads the four fields with one helper, `LoadByNumber`, and writes them with another, `SaveByNumber`.
  A key is a skill or spell if it is its number or its enum name (`ReadKey`); for spells `CureSeriousWounds` is still read as
  `CureCritic`. Every content `id` in `skills.json` and `spells.json` is the same as its enum number.
- The warning for an unknown entry now ends in `kept as it was` instead of `skipped`, for example
  `[Load] Character 1 'Xergon': Skills has no skill 'FireBreath'; kept as it was`.
- `SaveByNumber` reads the field as it is stored in the row it updates. If loading could read that field, every entry whose key
  isn't a known skill or spell is written back after the known ones, with its value as it was. If loading couldn't read the
  field, nothing is kept from it, and the field holds only what the character knows now.
- What is kept is written with the relaxed JSON encoder, so a value such as `2025-12-24T18:00:00+01:00` isn't written back as
  `2025-12-24T18:00:00+01:00`.
- `SavedJson` adds the text the field held to its warning: `Skills can't be read (...); loaded as none; it held: {"Kick":4`.
- The comments on `Character`'s four fields show the saved format by number.
- The tests that checked the old format or the old wording were changed: `Load_CureSeriousWounds_IsCureCritic_AndIsSavedAsThat`
  became `Load_ASaveByName_LoadsAsBefore_AndIsSavedByNumber`, and the skills and spells part of
  `Load_WhatIsSkippedInAReadableField_IsReported` moved to `WhatTheGameDoesntKnow_IsWarnedAbout_AndSavedBackAsItWas`, which
  saves through the database the way the save queue does. That test keeps the aliases.

## Different on purpose

- A key is read more strictly than before. A number that isn't a skill or spell, such as `"999"`, used to load as a skill that
  doesn't exist; now it is warned about and kept aside. A key such as `"Kick, Bash"`, which the old enum parsing read as another
  skill (the two numbers OR-ed together), is now unknown too.

## Left for later

- An entry kept aside stays in the field until someone removes it by hand, and is warned about at every login.
- Names in saves from before this change remain in the database until each character is saved once.
