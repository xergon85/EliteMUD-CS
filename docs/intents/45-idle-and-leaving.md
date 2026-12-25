# An idle character goes to the void and then leaves the game, and nobody goes offline before they are saved

Part of #69, which stays open for the rest of `quit`.

## Why

Since #204 Thor stays in the world when his connection drops. If his player didn't come back, he
stood there until the server stopped, where anyone could attack him, and so did a player who walked
away from the keyboard. In legacy an idle character is moved to safety after about 11 minutes and
leaves the game after about 31. Leaving had a gap of its own: Thor found 500 gold and typed `quit`,
the save failed, and he went offline anyway. The next login loaded him without the gold.

## Shape

**One count per character,** `PlayerState.IdleHours`, whether or not they have a connection. It goes
up by one every game hour (75 seconds), and starts again when a line the player typed is run, when
they go from not fighting to fighting, and when a new connection gets the character.

| Count | What happens |
|---|---|
| More than 5 | A `tell` arrives as usual, and the sender also reads "$N has been idle for more than 5 ticks and may not respond." |
| More than 8 | The room sees "$n disappears into the void." The player reads "You have been idle, and are pulled into a void." Any fight stops, on both sides. The character moves to room 1, Limbo, and is saved there |
| Then something is typed | The character is back in the room they came from, which sees "$n has returned.", and the line is run there |
| More than 24 | The character is moved to room 0, The Void, and leaves the game from there. A connection is closed. The next login is in The Void, and typing doesn't bring them back: `up` leads to the temple |

Characters of level 115 and up are exempt.

**One way to leave the game,** `Departures.Leave`, for `quit`, the idle count and a shutdown, with or
without a connection. The character is out of the world at once and the save is queued. Only a save
that worked takes them offline. Until then a login gets the live character back, they can't be
deleted, and every tick tries again.

- `IdleCharacters` owns the steps. Nothing in combat, affects or mobs knows about the count.
- `PlayerState.Fighting` owns what a fight does to it: going from no opponent to one starts it again,
  whoever began, as legacy's `set_fighting`, which is only called for someone without an opponent. A
  second attacker on someone who is fighting doesn't, and neither do later rounds. Turning to another
  opponent once the first is dead does.
- The save in Limbo is an ordinary one, asked for after the move and tried again if it fails. A save
  always has the room the character is in.
- The window of a player who quits closes after the first try to save, whatever came of it. A login
  after that reads "Reconnecting.", since no other window has the character.
- A character who comes back before a save has worked is saved again at the next tick, whether the last
  try has failed or is still running, since that one can fail too.

## Choices

- **Legacy's two steps and times,** also in a fight. A single step that never ends a fight was
  suggested, and the owner chose legacy. The void is the one way a fight ends because nobody is there.
- **You are only brought back while you are idle in the game,** between the two steps, as in legacy.
  Saving the old room, so that the next login is there, was suggested. The owner chose legacy. The
  room to go back to is only kept in memory. In legacy someone who lost the link before the void
  logs in to their old room, because nothing is saved without a connection. Here everyone who is
  removed for being idle ends up in The Void.
- **The same count for everyone, connected or not,** as in legacy. The owner wants it universal,
  without special cases.
- **`quit` waits for the save too.** In [one session](38-one-session.md) a failed save took the
  character offline anyway, so that nobody stays online for good. The owner changed that here: a login
  gets them back, so nobody is stuck. What it costs is that they can't be deleted until the save works.
- **The shutdown uses the same way.** It saved the linkless but left them listed as online (review of
  #204). It waits at most 5 seconds and tries a failed save again every 2 seconds within them, as the
  tick would have. A save that keeps failing is lost then.
- **Only lines the player typed start the count again,** not the rest of a chain. This differs from
  legacy on purpose: there every line that is run does, and two aliases that call each other would keep
  a character in the game for good.
- **Saved in Limbo, not in the room before it.** The job first asked for a save before the move, as in
  legacy. The save queue reads the character later, so that took a save with a room of its own. The
  owner chose the ordinary save in review. What it costs is that after a server crash while Thor waits
  in Limbo, the next login is in Limbo.
- **Nobody is moved out of a `GodRoom`,** as in legacy, but they still leave after 24, saved where they
  are. A move to a room the world lacks is skipped without a message.
- **Whoever leaves the void in another way, such as dying, stays where they went.** Typing doesn't move
  them back.

Legacy: both steps `limits.c:538-575`, the count set to 0 `comm.c:435`, `fight.c:242` and
`interpreter.c:1532`, coming back `comm.c:423-431`, the notice `act.comm.c:204`, the save when the
connection closes `comm.c:1379`.

## Tests

- `IdleCharactersTests`, with a real database: into Limbo (scenario 1), back again (2), what starts
  the count again (3), out of the game (4), and leaving while saving fails (5 and 6).
- `OneSessionTests`, over sockets: an idle player's window (2 and 4), quitting while saving fails (5),
  back before the save has worked (6), and shutdowns (7).
- `TellReplyCommandTests.Tell_ToSomeoneIdleForMoreThanFiveHours_Arrives_AndTheSenderIsTold`.

### Changed

- `OneSessionTests.IfTheLeavingSaveFails_HeGoesOffline_AndCanLogInAgain` said the opposite of this job,
  and is now `IfTheLeavingSaveFails_HeStaysOnlineOutOfTheWorld_UntilTheTickHasSavedHim`.

## Not this time

Closing connections that sit idle in the login or the menu (legacy `comm.c:611-626`). The rest of #69,
which is about `quit`: `NO_QUIT` rooms, the item cap and dying players. Showing idle time in `who`.
Saves that survive a server that stops while saving fails.
