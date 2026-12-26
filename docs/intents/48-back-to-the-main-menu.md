# Quitting leads back to legacy's main menu

## Why

Thor quit, and the window closed. To play again, or to play Freja instead, his player had to connect, type
the account name and the password, and go through the whole login. The main menu was there already, but only
on the way in, and most players saw its frame as question marks, since the game sends ASCII. In legacy
`quit` leads back to the menu, and that is where you decide whether to go in again or leave. Now it does
here too, with legacy's own menu. The next job, where death leads there, needs it.

## Shape

**One connection can play several times.** `TelnetServer` loops: `ChooseCharacterAsync`, the login and the
menus, gives a character, and `PlayAsync` is one time in the game with it.

- `quit` leads to the main menu once the first try to save is done, whatever came of it.
- Every other way out closes the window: a takeover, the idle count, a shutdown, a crash and a lost link.
- Each time a character is played starts with a fresh read of what is saved, in a database context of its
  own. One that has read the character before gives them back as they were then.
- Lines that arrive after `quit` go to the menu, and what follows `1` goes to the game. None is lost.

**The menu is legacy's,** with its colours. The blue background with a yellow row and a yellow column is the
Swedish flag. `PromptCatalog.GetMainMenu` has it.

| Choice | What it does |
|---|---|
| `0` | Says goodbye and disconnects |
| `1` | Into the game with the same character |
| `2`, `p` | "That isn't ready yet." and the menu again |
| `3` | Legacy's background story, "*** PRESS RETURN:", and then the menu |
| `c` | The list of characters, read anew, where one can also be created or deleted |
| Anything else | "That's not a menu choice!" and the menu again |

`ColorTranslator` knows legacy's background colours, `#:b` and the others. A few places in the world content
used them already, and showed the codes as text.

## Choices

- **`quit` leads to the main menu, not to the list of characters.** It is closest to legacy, and going back
  in is one step. Choosing another character is one step too.
- **Legacy's menu, and one line more.** The owner wanted the original with "Choose another character". It is
  `(c)`, since legacy uses the numbers.
- **All of legacy's choices except two, and what isn't built yet is marked as planned.** The owner chose to
  show it over leaving it out. Changing the password and deleting the character are left out, because the
  owner doesn't want them there. A character can still be deleted from the list.
- **The same menu on the way in.** There is only one main menu.
- **The screen isn't cleared.** Legacy clears it before the menu, which also wipes away "Goodbye!" and
  "That's not a menu choice!" before anyone can read them. The owner chose to leave the screen as it is.
- **Death comes in the next job.** Until then a dead player wakes up in the temple, still playing. That
  includes someone who types `quit` while dying: it kills them, and shows no menu
  ([dying](47-dying-is-a-countdown.md)).

Legacy: the menu `config.c:229`, its choices `interpreter.c:2031`, the menu after `quit` `extract_char` in
`handler.c`, the background colours `scrcol.h:109-126`, the story `lib/text/background`.

## Tests

- `OneSessionTests` (`OneSessionTests.MainMenu.cs`), over sockets: quit and back (scenario 1), what was saved
  last (2), another character (3), the rest of the menu (4), a save that fails (5), a shutdown (6), a lost
  link in the menu (7), and lines typed ahead.
- `MainMenuTests`: how the menu looks. `ColorTranslatorTests`: the background colours.
- `TelnetInputTests`: a cancelled read loses nothing, and lines given back come first.

### Changed

These in `OneSessionTests` waited for the window to close after `quit`, and now wait for the menu:

- `AnOnlineCharacter_CantBeDeleted_ButAnotherCan`
- `EnteringAndDeletingAtOnce_EndsInOneOfTheTwo`, which then answers `0`
- `WithoutANewLogin_HeIsOfflineOnceSaved_AndTheNextLoginLoadsWhatWasSaved`
- `ASaveAskedForAfterASnapshot_IsAlwaysWritten_AndOneFromBeforeItIsNot`
- `ATickWhileHeIsSaved_DoesntSaveHimAgain`
- `AfterReconnecting_HeCanQuit_OrLoseTheLinkAgain`
- `ASkillsetGrant_IsSavedByTheRunningTick_WhileHePlays_AndIsThereAfterReconnecting`
- `AMobHeHurt_LeavesFreyaAlone_AndAttacksHimAfterANewLogin`
- Those that use `QuitWhileSavingFailsAsync`: `IfTheLeavingSaveFails_HeStaysOnlineOutOfTheWorld_UntilTheTickHasSavedHim`,
  `BackWhileTheLeavingSaveFails_HeGetsTheLiveCharacter`,
  `ALeavingSaveThatWorksOnceHeIsBack_DoesntTakeHimOffline` and `AShutdown_TriesAFailedSaveAgain`

The tests of the other ways out also check that the menu isn't shown.
`TypedDuringWaitTests.AQueuedQuit_RunsWhenTheWaitIsOver_AndEndsTheSession` also checks that the line after
`quit` is kept.

## Not this time

Death leading to the menu, and 1 HP after it (the next job, parked). Entering a description, and plans with
`finger`. Closing windows that sit idle in the menu (parked, legacy `comm.c:611-626`). "$n has left the
game." to the room, which legacy says and we don't. The frames in the other menus, which show as question
marks for the same reason.
