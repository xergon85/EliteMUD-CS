# A character keeps learned skills by number across saves and reconnects

## Why

A save could hold Hunt (334) at 75% while the player saw no Hunt after
reconnecting. The mapper recognized a skill number only if it also had a
historical name. The stored value survived outside the live character, and
learning Hunt again would collide with it when saving. An administrator can
safely grant a catalogued skill only once the character keeps that knowledge.

## Shape

`CharacterMapper` reads skill proficiency and gain times as it already reads
[spells](19-spell-id.md): a positive number written as a save writes it is the
skill's, whether or not the content defines it. Old names still map to their
numbers. The save format, `SkillId` and `SpellId` stay as they were.

## Choices

- Loading restores knowledge. The catalog decides whether `skills` lists it,
  and the skill registry whether it can be used.
- The last recognized key wins separately in each field, in the order the JSON
  was written. In `{"Kick":25,"323":71,"Kick":90}` that is 90. Unrecognized keys,
  such as `0323`, `+323`, `0` and `FireBreath`, are kept and warned about.
- The owner accepts correcting values above 100. Loading warns and uses 100,
  which the next ordinary save writes. This holds for any whole number, also
  one too large for a byte, such as 300, and the field's other entries survive.
- Which keys are skills is settled before any value is read, in both fields.
  What an unrecognized key holds is never interpreted or corrected. Any JSON
  under it, such as `"20"`, `"later"` or 300, is written back character for
  character, and the known entries beside it load.
- A malformed value under a recognized key still makes its field unreadable.

## Tests

1. `ShippedHuntIsRememberedAndListedAcrossSaveAndReconnect_ButStaysUnavailable`
   checks Hunt in memory and in `skills`, its availability and a fresh character.
2. `ASkillChangedAfterEveryReconnect_KeepsOneEntryAndItsGainTime_AcrossSqliteSaves`
   changes Hunt over three SQLite round trips beside unrelated entries.
3. `ASkillTheContentDoesntDefine_IsRemembered_ButNeitherListedNorPlayable`
   uses skill 999.
4. `LastRecognizedSkillKeyWinsInEachField` tries both key orders.
   `ASkillKeyWrittenTwice_WinsWhereItWasLastWritten_InEachField_AcrossSqliteSaves`
   repeats a key around its alias in both fields.
   `AMalformedKnownValue_MakesTheFieldUnreadable_EvenIfItsKeyIsWrittenAgain`
   holds what stays as before.
   `ASkillKeyThatIsNoNumberAsSaved_IsWarnedAbout_AndKeptAsItWas` covers the rest.
5. `ASkillSavedAbove100_IsWarnedAbout_AndLoadedAs100` and
   `SkillsSavedFrom0To100_LoadAndSaveAsTheyWere` cover the limits.
6. `ASkillSavedAboveAByte_IsLoadedAs100_AndTheOtherEntriesSurviveSqliteSaves`
   saves Hunt at 256, 300 and a 21-digit number beside Kick and `FireBreath`.
   `AnOversizedNumberUnderAnUnrecognizedSkillKey_IsKeptAsItWas_BesideKnownSkills`
   covers unrecognized keys.
   `ASkillValueThatIsNoWholeNumber_MakesTheFieldUnreadable` and
   `ASpellSavedAboveAByte_MakesTheFieldUnreadable` hold what stays as before.
7. `AnUnrecognizedSkillKey_KeepsAnyValue_BesideKnownEntries_AcrossSqliteSaves`
   puts text, a wrong number, null, broken escapes and an object under
   `FireBreath` in both fields, beside Hunt at 150 and Kick.
   `AKnownSkillsGainTimeThatIsNoTime_MakesTheFieldUnreadable` covers a
   malformed time under a recognized key.

## Different on purpose

A skill above 255 is corrected, while a spell above 255 still makes its whole
field unreadable. So does a value of the wrong kind under an unrecognized spell
key, which among the skills is kept. A spell key written twice still counts
where it was first written. `SavedSkillPercent` reads the skill
numbers, and `RawJson` holds what isn't interpreted.

This replaces the choice in [intent 33](33-typed-skill-id.md) and
[intent 35](35-complete-ability-catalog.md) to keep other skill numbers opaque.

## Left for later

Granting planned skills, class migration and skill gameplay. A known
skill's value that is no whole number from 0, such as `-1`, `40.5` or `"40"`,
still makes the whole field unreadable: it is reported with its text and loads as none. A broader
refactor of `CharacterMapper` needs its own design.
