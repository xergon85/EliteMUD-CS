# A saved affect loads if the game can use it, and is dropped otherwise

## Why

When Thor quits with Bless on, the save keeps its spell, the hours left, the level it was
cast at and what gave it. That part is simple. Around it was code for two other things:
affects saved in a format the server no longer accepts, since a database with characters
from before [#201](41-ability-rows.md) stops it, and affects the game couldn't use right
then. The second kind was kept in the save, and the character had to remember which of them
had been replaced since, so that an ended Bless didn't come back. Anyone who changed how
affects are saved had to follow all of it, to protect a few minutes of play.

## Shape

The save is the same text as before for every affect that works:

```json
{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5,"Level":10,"Origin":{"Kind":"cast","Id":3}}]}
```

- `SavedAffects.Load` gives the affects the game can use and warns about each other entry:
  `Affects[0] (spell 3 'bless') is an affect the game can't use now; dropped; it held: {...}`.
- `SavedAffects.Save` writes the affects that are on, and nothing else. The character
  carries nothing kept from the save.
- `Affect.InvocationLevel` and a bonus's rule (`AffectBonus`) take a plain level.

## Choices

- **An affect the game can't use at login is dropped.** Thor enters without it, the log has
  a warning with what the save held, and the next save no longer has it. If Bless is fixed
  later, someone has to cast it again. Keeping it would save Thor a few minutes of Bless: an
  hour is 75 seconds. This replaces the recovery rules of
  [active affects](23-active-affects.md), [Armor and Bless](25-armor-and-bless.md),
  [the formula limit](29-formula-limit.md) and
  [numeric ranges](30-numeric-range-validation.md).
- **What Thor knows is different.** A skill or spell is kept even if the content no longer
  has it. It took long to learn, while an affect ends by itself.
- **One bad affect costs only itself.** The others load as usual. The text may be nested
  1000 deep before it can't be read, so a damaged entry doesn't cost the rest.
- **Old formats go:** the rows from before one affect had one timer, and affects saved
  without a level, with the amounts kept in place of it. The game always saves the level, so
  one without a level is an affect it can't use.
- **Only old saves needed a level that may be missing.** Nothing else gave a bonus rule
  `null`, so `int?` is gone from the rules, and `BoundNumber.WithoutInputs` with it. An
  affect can't be made without a level, so none can be saved without one.
- **An effect still changes each stat once.** That content rule came with the amounts saved
  without a level. It stays, since dropping it would change what content is accepted.
- **The warning has the spell's name when its file still says it,** also when the file is
  left out for an error, such as a misspelled field. The names come from what each file
  claims to be (`SpellFile.Names`). The warning says only `spell 3` if the file is gone,
  isn't JSON, is of another version, which is read no further, or has no readable name or
  number.
- **What the last version kept is told too.** `OldAffects`, `Unreadable` and `Retired` in a
  save get one warning each, with what they held, and are gone at the next save.
- **The affects stay JSON, in the same format.** Characters saved since #201 load as before.
  Rows would be another change.

## Tests

- `SavedAffectsTests`: working affects and their text (scenario 1), an affect the game
  doesn't have (2), damaged entries in every place and unreadable text (3), a bonus that
  fails now (4), the same affect twice (5), nothing comes back (6), and what the last
  version kept (7).
- `MissingArmorTests`: scenario 2 through the rules startup builds, with the spell's file
  missing, or broken in its effect or in a field of the spell, what the character knows, and casting it once it is mended.

### Deleted

From `SavedAffectsTests`, since the old rows are no longer read:

- `AnOldSave_LoadsOneAffectPerSpell_AndSavesOneTimerEach`
- `OldBlessRows_ComeBackAsOneWholeBless`
- `TwoOldRowsOfOneBonus_AreWarnedAboutAsOneBonusOfTwo`
- `ALoneOldBlessRowAt0_IsAWholeBlessForOneLastTick`
- `OldFlatArmor_IsArmorClass`
- `AnOldRowThatCantBeRead_IsWarnedAboutAtItsField_AndKept_InEitherPlace`
- `AnOldRowWhoseFormulaFails_IsKept_NotTakenForAMissingLevel`
- `ADeepOldRow_IsKept_AndTheSaveStillLoads`

Since an affect without a level is no longer used, and its amounts aren't read:

- `ALevelDependentBonus_WithoutItsLevel_KeepsItsSavedAmount_UntilItEndsOrIsCastAgain`
- `AFormulaReadingTheLevelBeforeItsOwnLocal_KeepsTheSavedAmount`

Since nothing is kept, so nothing is retired or restored when mended:

- `AKeptSiblingOfAnAffectThatEnded_DoesntBringItBack`,
  `AKeptSiblingOfAnAffectRemoved_DoesntBringItBack` and
  `AKeptEntryReplacedByANewAffectThatEnded_DoesntBringItBack`: replaced by
  `ADroppedBless_DoesntComeBack_WhenANewOneEnds`
- `AnUnrelatedKeptEntry_IsStillRestoredWhenMended`
- `ADeepRetiredRow_IsKept_AndTheSaveStillLoads`: its depth is now in
  `WhatTheLastVersionKept_IsDropped_AndTheWorkingAffectsLoad`
- `AKeptTextThatCantBeDecoded_MakesTheFieldUnreadable`: `Unreadable` is no longer read

### Changed

In `SavedAffectsTests`:

- `AnAffectBelow0Hours_StaysWornOff`: the old row is gone, and an affect with a level is new.
- `TheOrigin_IsWhatLastGaveIt`: the affect without an origin was an old row and is now an
  entry of version 2. The assertions are the same.
- `AnAffectTheGameDoesntHave_IsKept_WithItsTimeFrozen_UntilItDoes` is
  `AnAffectTheGameDoesntHave_IsDropped_AndDoesntComeBack`.
- `AnEntryThatCantBeRead_IsKeptAsItWas_AndTheOthersWork` and
  `ANewEntryThatCantBeRead_IsWarnedAboutAtItsField_AndKept` are
  `AnEntryTheGameCantUse_IsDropped_WhereverItStands_AndTheOthersLoad`. The cases for damaged
  `Amounts` are gone, since those aren't read.
- `AFieldThatCantBeRead_IsKeptApart_AndNewAffectsWork` is
  `AFieldThatCantBeRead_IsNoAffects_AndNewOnesWork`. The cases for damaged `OldAffects`,
  `Unreadable` and `Retired` are gone: they no longer cost the working affects. The deep list
  is `ADeepEntry_IsDroppedAlone`.
- `AnAffectWhoseFormulaFailsNow_IsKept_AndTheOthersLoad`,
  `ABonusThatLoopsAtItsSavedLevel_IsKept_AndComesBackWhenMended` and
  `ABonusThatIsNoWholeNumberAtItsSavedLevel_IsKept_AndComesBackWhenMended` are
  `ABonusThatLoopsAtItsSavedLevel_IsDropped` and
  `ABonusThatCantBeWorkedOutAtItsSavedLevel_IsDropped`.
- `ANameThatCantBeDecoded_IsAnEntryThatCantBeRead`: the case in `Amounts` is gone, one with
  the entry's own field name is new, and the warning names the spell.
- `NothingSaved_IsNoAffects`: `[]` was an empty list of old rows, and is now text of another
  format. An empty save of version 2 is new.

Elsewhere:

- `MissingArmorTests.WithoutArmor_TheGameStarts_AndASavedArmorWaits_UntilItIsBack` is
  `WithoutArmor_TheGameStarts_AndASavedArmorIsDropped_UntilItIsCastAgain`, and
  `ARetiredArmor_StaysRetired_WhenArmorIsBack` is `ARetiredArmor_IsDropped`: nothing is kept.
- `AffectRuleTests.ThePath_DependsOnNoSpell_AndNotOnTheOldRows` is
  `ThePath_DependsOnNoSpell`: there is no reader of old rows to stay away from.
- `EquipmentModifierTests.ASavedBless_StillCounts_WithANewRing`: its Bless was an old row and
  is now an entry of version 2. The assertions are the same.
- `StatModifierCompilationTests.AnAffectBonusOfAnythingElse_DoesntCompile`: the compiler's
  text has `Func<int, int>` instead of `Func<int?, int?>`.
- `TestAffects`, `InformationCommandTests`, `OneSessionTests` and `WorldPopulationMobTests`
  give the affects they make a level, since an affect must have one. No assertion changed.

## Not this time

Affects, inventory or aliases as rows, new affects or stacking rules, what mobs do with
affects, content's old `Affects` lists on items, splitting `CharacterMapper`, and
[#118](https://github.com/xergon85/EliteMUD-CS/issues/118).
