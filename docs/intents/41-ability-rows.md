# The database keeps what a character knows as one row per ability

## Why

In the game, everything Thor knows is in one store. The database split it into four text
columns: skills, spells, and when each last improved. Every save sorted the store back
into halves and rewrote the texts, and one damaged value could lose a whole column. If the
time for Hunt couldn't be read, Thor also lost the time for Kick. A developer who wanted to
know who has Track above 90% couldn't ask the database. The game has no players yet, so
this was the cheapest time to change it.

## Shape

A table, `CharacterAbilities`, replaces `Skills`, `LastSkillgainTimes`, `Spells` and
`LastSpellgainTimes`.

| CharacterId | Kind | Number | Proficiency | ImprovedAt |
|---|---|---|---|---|
| 7 | skill | 333 | 75 | 2026-12-24 18:10:00 |
| 7 | spell | 32 | 60 | |

- A character has at most one row for each kind and number: they are the key.
- Only `CharacterMapper` turns an `AbilityId` into a kind and number and back.
- `Character.SetAbilities` changes the rows that are there in place, so EF Core writes only
  those that differ.
- `OldCharacters.AreIn` looks for characters from before, and `ServerBootstrap` stops with
  an `OldDatabaseException` if there are any.

## Choices

- **A table rather than one JSON column.** One column would be a smaller change, but the
  database still couldn't check or search it, and one damaged value would still affect the
  rest.
- **Each row says its kind.** No two abilities in the content share a number, so the number
  alone could do. But then loading would need the content, and an ability removed from it
  could no longer be told to be a skill or a spell.
- **Characters saved before this change can't be loaded.** The owner agreed to lose them
  and clears the database. The old skill and spell names are gone, and so is the code that
  kept entries it couldn't read.
- **A database with characters from before stops the server at startup,** with a message
  that says why, which file it is and that it has to be cleared. Otherwise Thor could log in
  having silently lost everything he knew. The check comes before any migration and opens
  the file read-only. The server never clears it by itself. A new database, or one without
  characters, just starts.
- **A deleted character counts too.** Its row is still there, and would have lost what it
  knew.
- **The migration refuses such a database as well,** for whoever runs it without the server.
  It can't be undone: `Down` asks for a backup.
- **A save writes only the ability rows that changed.** `UpdateAsync` marks only the
  character's own row as changed when the character was read by the same context. A new
  ability row has its key from the start, and `Update` would take it for a stored one.
- **A save that meets another reads the character again,** also when both added the same
  ability. It forgets everything it had read first, then stores what the character knows now.
  It does so once. If the second try fails too, the error reaches the save queue, which logs
  it, answers that the save failed and doesn't skip a request that was already waiting. A
  character deleted meanwhile is nothing to save, and no error.
- **The database refuses bad values:** a proficiency outside 0 to 100, a kind that is
  neither skill nor spell, a number below 1, and a second row for the same ability. SQLite
  keeps text in a number's column, so the type is checked too. A time must be one the
  game reads back as the same UTC time, since one it can't read would fail the whole login:
  `yyyy-MM-dd HH:mm:ss` as EF Core writes it, with or without up to seven decimals, from year
  1 to 9999. SQLite alone would also take year 0, a time without a date, a number and 30
  February.
- **An index on every character's name.** The check for a free name read every stored
  character, because the unique index covers only living ones. That unique index stays.

## Tests

- `AbilityRowsTests`: quitting and logging in, the rows a save writes, skill 333 beside
  spell 333, an ability the content no longer has, and a save whose second try fails.
- `AbilityRowsDatabaseTests`: refused values, accepted times, saves that meet, and the query plan for names.
- `AbilityRowsMigrationTests`: the schema, the refusal, and the hand-written model.
- `AbilityRowsStartupTests`: old and new databases at startup.

### Deleted, since the format they tested is gone

From `CharacterMapperPersistenceTests`:

- `LastRecognizedSkillKeyWinsInEachField`
- `ASkillKeyWrittenTwice_WinsWhereItWasLastWritten_InEachField_AcrossSqliteSaves`
- `AMalformedKnownValue_MakesTheFieldUnreadable_EvenIfItsKeyIsWrittenAgain`
- `ASkillKeyThatIsNoNumberAsSaved_IsWarnedAbout_AndKeptAsItWas`
- `ASkillSavedAbove100_IsWarnedAbout_AndLoadedAs100`
- `ASkillSavedAboveAByte_IsLoadedAs100_AndTheOtherEntriesSurviveSqliteSaves`
- `AnOversizedNumberUnderAnUnrecognizedSkillKey_IsKeptAsItWas_BesideKnownSkills`
- `AnUnrecognizedSkillKey_KeepsAnyValue_BesideKnownEntries_AcrossSqliteSaves`
- `AKnownSkillsGainTimeThatIsNoTime_MakesTheFieldUnreadable`
- `ASkillValueThatIsNoWholeNumber_MakesTheFieldUnreadable`
- `Load_ASaveByName_LoadsAsBefore_AndIsSavedByNumber`
- `WhatTheGameDoesntKnow_IsWarnedAbout_AndSavedBackAsItWas`
- `ASpellKeyThatIsNoNumberAsSaved_IsWarnedAbout_AndKeptAsItWas`
- `ASpellSavedAbove100_IsWarnedAbout_AndLoadedAs100`
- `ASpellSavedAboveAByte_MakesTheFieldUnreadable`
- `Load_AnOldSpellName_IsItsNumber_AndIsSavedByIt`
- `Skills_ThatCantBeRead_AreInTheWarning_AndTheNextSaveWritesWhatTheCharacterKnows`
- the four cases of `Load_AFieldThatCantBeRead_IsReported_AndLoadsAsNone` for the four columns

From `AbilityStoreSaveTests`: `LoadingAndSaving_WritesTheFieldsAsBefore`.

### Changed

- `LegacySkillResetTests` migrates to the reset itself instead of starting the server, which
  now refuses its characters. It checks the stored texts as before, but no longer loads them
  into the game.
- `UniqueNamesMigrationTests.TheMigrationsOwnModel_IsTheSnapshots` moved to
  `AbilityRowsMigrationTests`, since it is about the newest migration.

## Not this time

`OldAffectRows` and old saves of affects, inventory, equipment and aliases as rows, how
equipment is written, splitting `CharacterMapper` or moving saving behind a port
([#118](https://github.com/xergon85/EliteMUD-CS/issues/118)), what mobs know, and `skillset`.
