# Players have their own aliases, as in legacy

## Why

> mm should be a personal alias

> we got scripts and aliases, and you started to remember the ID so very seldom i typed out something like 'magic missle'

> i want it to work like legacy alias system

What was wrong before:

- There are no personal aliases. #163 took away the built-in `mm`, so `cast 32 guard` is the shortest way to cast.

How legacy does it, for shaping (modify.c:792 `do_alias`, interpreter.c:795 `alias_interpreter`, objsave.c:1393 and 1466):

- The first word of a line is replaced if it is exactly an alias, before the command is looked up, so an alias can hide a
  command. Once per line, not repeatedly. What follows is put at each `%`, or at the end if there is none.
- Names are expanded too: `alias z zugerunerweisen`, then `rescue z` (handler.c:1488, 1518, 1533, 1562).
- At most 32 aliases, 8 characters for the name and 60 for the text. `alias` lists, `alias rr` removes, `alias clear` removes
  all, `alias save` and `alias load` use the player's own file. It is also saved on quit and autosave, and loaded on entering.
- `alias clear` followed by quitting brings them all back: the old file is never removed. Looks like a bug.
- `&` in an alias becomes `;`, several commands on one line (interpreter.c:767). The rest is kept on the connection and runs when
  the wait is over (comm.c:414). A new typed line replaces it.
- We have no such queue: during a wait we refuse the command (#117, #153).

## Shape

A typed line is translated once, before the command is looked up, so no command knows about aliases.

```csharp
// The character's own aliases, which know their rules: 32 of them, 8 characters for the name and 60 for the text
player.Aliases.Set("mm", "cast 'magic missile'");
line = player.Aliases.Expand(line);        // "mm guard" -> "cast 'magic missile' guard"
```

- `AliasCommand` lists, sets and removes them.
- `ICombatant` says which aliases a character has, and a mob has none. So `AliasCommand` and `TargetFinder` work for any
  character.
- `TargetFinder` translates the name of a character too, which covers `kill`, `kick`, `bash`, `backstab` and `cast`.
- They are saved in a new column `Aliases` on the character, as JSON, like its spells. The migration only adds it.
- The server and the tests translate a line in the same place.

## Choices

- **Several commands in one alias (`&`) come later.** Legacy keeps the rest of the line until the wait is over, and we have no
  queue for what is typed (#117, #153). The owner chose aliases first and the queue with `;` and `&` as the next job, so that
  `mm` is back soon and the queue gets its own review.
- **Aliases belong to the character**, not the account, and are saved with it. The owner: "i think on character is correct, since
  we extended how it works, you currently have an account with characters. But aliases should be character specific not account
  specific." So legacy's own file for them, with `alias save` and `alias load`, isn't needed, and `alias clear` is for good.
- **Saved data that can't be read is reported**, not skipped in silence. The owner: "maybe we shouldnt have a silent error in
  CharacterMapper when loading aliases. I feel its important to add an error log on failures". Of the ways to do it, they chose
  "a, a helper which we later can extend to be a proper logger": one helper reads every saved JSON field of a character and
  writes a warning to the console. A logging framework is not part of this job, and neither is keeping the unreadable data from
  being overwritten at the next save (#118).

## Scenarios

The tests are in `AliasCommandTests` unless another class is named.

1. **An alias stands for what you often type.** `alias mm cast 'magic missile'` answers "Ok - mm = cast 'magic missile'". Then
   `mm guard` does what `cast 'magic missile' guard` does, and `mm` in a fight hits your opponent. Only a whole first word counts:
   `mmm` isn't `mm`.
   - Tests: `AnAlias_StandsForItsText_AndWhatFollowsGoesAtTheEnd`,
     `AnAlias_Alone_InAFight_HitsTheOpponent`,
     `AnAlias_IsAWholeWord`,
     `AnAlias_CountsOnlyAsTheFirstWord`
2. **`%` is where the rest goes.** With `alias greet say Hi %!`, `greet Bob` says "Hi Bob!". Every `%` gets it, and without
   anything after the alias it disappears.
   - Tests: `APercentSign_IsWhereTheRestGoes`
3. **You can see, change and remove them.** `alias` lists them in the order they were made, as "        mm = [cast 'magic missile']".
   Setting one again changes it and keeps its place. `alias mm` removes it: "Alias removed.", or "No such alias to remove.".
   `alias clear`: "Removing all aliases." `alias` without any shows how to use it: "alias [SHORT] [REPLACE]  or  alias clear".
   - Tests: `Aliases_AreListedInTheOrderTheyWereMade_AndAChangedOneKeepsItsPlace`,
     `AnAlias_IsRemovedByItsNameAlone`,
     `Clear_RemovesThemAll`,
     `Alias_WithoutAny_ShowsHowToUseIt`
4. **There are limits, as in legacy.** A name over 8 characters or a text over 60: "Alias too long." The 33rd: "Only 32 aliases
   possible."; changing or removing one of the 32 still works. A translated line over 255 characters: "***Command line too long -
   alias not replaced.", and the line is taken as it was typed.
   - Tests: `TheName_HasAtMost8Characters_AndTheText60`,
     `Only32Aliases_ArePossible_ButOneOfThemCanStillBeChangedAndRemoved`,
     `ALineThatGetsTooLong_IsTakenAsItWasTyped`
5. **A name can be an alias.** With `alias z zugerunerweisen`, `kill z` and `cast 'armor' z` find zugerunerweisen.
   - Tests: `ATargetsName_CanBeAnAlias`,
     `AHelpfulSpellsTarget_CanBeAnAlias`,
     `AnExitsName_IsNoAlias`
6. **They belong to the character.** They are still there after quitting and logging in. Another character on the same account
   doesn't have them. A character saved before there were aliases loads with none, and keeps everything else. Saved data that
   can't be read loads as none, as before, and now a warning names the character and the field.
   - Tests: `CharacterMapperPersistenceTests.Aliases_AreSavedWithTheCharacter_InTheOrderTheyWereMade`,
     `CharacterMapperPersistenceTests.Aliases_ThatAreAllRemoved_AreGoneAfterSaving`,
     `CharacterMapperPersistenceTests.Load_WithoutReadableAliases_HasNone_AndKeepsTheRest`,
     `CharacterMapperPersistenceTests.Load_AFieldThatCantBeRead_IsReported_AndLoadsAsNone`,
     `CharacterMapperPersistenceTests.Load_AnEquippedItemThatCantBeRead_IsReported_AndLoadsAsNew`,
     `CharacterMapperPersistenceTests.Load_WhatIsSkippedInAReadableField_IsReported`,
     `CharacterMapperPersistenceTests.Load_ReadableData_ReportsNothing`
7. **An alias is only shorter typing.** It is translated once, so `alias look look self` is no loop. It can hide a command, as in
   legacy. It gives no rights: an alias for `goto` is unknown to a player who isn't an admin. The wait applies as usual.
   - Tests: `AnAlias_IsTranslatedOnce_AndCanHideACommand`,
     `AnAlias_GivesNoRights`,
     `AnAlias_WaitsAsTheCommandDoes`
8. **What we can't do yet is refused.** An alias with `&` or `;` in its text: "An alias can only hold one command for now."
   `alias save` and `alias load`: "Your aliases are saved with your character."
   - Tests: `WhatWeCantDo_IsRefused`

What must stay the same: a line without an alias means what it means today, for every command. Logging in and the menus don't
translate anything.

## What changed

- `AliasList` holds one character's aliases and all their rules, also when they are loaded. `ICombatant.Aliases` is null for a
  mob, so `alias` does nothing for one, as in legacy (`AMob_HasNoAliases`).
- `CommandRouter.HandleLineAsync` takes what a player typed: it translates the line, parses it and handles the command. The
  server and `TestGame.Type` both call it. Reading the aliases happens while the game state is held, as for any command.
- `TargetFinder` translates the name of a character before it looks at a number such as `2.guard`, as legacy does. So an alias can
  stand for `2.guard`, but `2.z` isn't translated.
- `SavedJson` reads each saved JSON field of a character: skills, spells, their improvement times, affects, aliases, inventory
  and each equipped item. What can't be read loads as before, as none or, for an equipped item, as a new one, and a warning is
  written, such as `[Load] Character 12 'Tester': Aliases can't be read (...); loaded as none`. So is a skill or spell that
  doesn't exist, and a saved alias that is incomplete or breaks the rules. Its `Warn` is the one place to swap for a logger.
  `CharacterMapper.ToPlayerState` takes where the warnings go, so that a test can read them; the server uses the console.
- The migration `AddAliases` adds the column `Aliases`, a list of names and texts, so that the order is kept.
- `StoreClassAndRaceAsContentIdsTests` reads and writes its old rows without today's model, which now has a column the old table
  lacks. What it expects is the same.

## Different on purpose

- Upper and lower case don't matter, as for our commands. In legacy `MM` isn't `mm`.
- The name `alias` can't be an alias: "You can't use that name." Legacy allows it, but there you can still type `alia`; here
  you could never undo it, since we don't have legacy's abbreviations yet (#125).
- Removing only looks for the name. Legacy checks the limits first, so removing one that doesn't exist can answer "Alias too
  long." or "Only 32 aliases possible."
- Legacy refuses an alias whose text has both its own name and the word `at`: "Recursive aliases are not allowed!". Its `at`
  command would run the line again. We have no `at`.

## Left for later

- `&` in an alias, `;` on a line, and the queue they need (#117, #153). Until then an alias with `&` or `;` is refused.
- Speedwalk and repeat counts.
- Alias names in `rescue`, `tell`, `look` and other commands that don't use `TargetFinder` yet (#126).
