# A character is in the game once: a new login takes over the live character, and an online character can't be deleted

Closes #109.

## Why

Logging in to one account from two windows and picking Thor in both gave two Thors.
`who` listed him twice, `tell thor` reached one of them, and both saved to the same
row, so items could be duplicated. It also happened by accident, when a connection
hung and the player logged in again. Deleting Thor from the menu while another
window played him left a deleted character walking around. A player who logs in
again should get back the Thor who is already there, in the same room and the same
fight, and a name should mean one online player.

## Shape

| Situation | What happens |
|---|---|
| Window B enters with Thor, who is played in window A | B gets the live Thor. A is told and disconnected |
| Window B deletes Thor while he is online | Refused: "Thor is in the game. Quit there first." |
| Thor quits and logs straight back in before he is saved | He is still online until the save is done, so the new window takes over the live Thor |
| Two windows enter with Thor at the same moment | One brings him in, the other takes him over |

- The live `PlayerState` stays in the world and only its connection changes. A
  takeover loads nothing, so health, fight, affects and position carry over.
- `ConnectionRegistry` knows who is online by character ID, and each one's
  connection. `Add` replaces the old connection in one step under `GameStateGate`.
  `Remove` goes by connection, so one that was taken over removes nobody.
- Leaving is out of the room, save, then offline. The character leaves the room and
  any fight at once, and stays online until the save is done. A takeover during the
  save puts the same live character back in the room, and the old window closes without
  waiting for that save. Autosave and requested saves skip a character who has left the
  world: the leaving save is already queued.
- `CharacterLocks` has one lock per character ID. It covers entering, from checking
  whether the character is online to being in the world, and deleting. It is taken
  before `GameStateGate`, never inside it. Leaving doesn't need it.
- `AuthenticationHandler` asks `ICharacterDeletion`, which Server implements.

## Choices

- **Take over the live character rather than disconnect and load again.** The owner
  wants the session taken over, and loading again could read an older save.
- **Refuse to delete an online character.** Removing him from the game first would
  let one mistaken choice in a menu end a live session.
- **A lock per character rather than `GameStateGate` alone.** The gate allows no
  database work, and checking under it and deleting afterwards leaves a gap.
- **The takeover happens on entering the game,** not when the character is picked.
  Someone who only looks at the menu disturbs nobody.
- **Legacy's messages** (`interpreter.c:1460–1552`). The old window reads "This body
  has been usurped!" and "Multiple login detected -- disconnecting.", the new one
  "You take over your own body, already in use!", and the room sees the white aura.
  A window that had already quit gets no more messages.
- **Save before the session ends, rather than make the next login wait.** Legacy
  saves within quit too (`act.other.c`, `do_quit`). A quick return is then an
  ordinary takeover, with nothing read from the database.
- **If the leaving save fails,** it is logged and the character goes offline. A save
  queue that stops answers everyone who waits, so nobody stays online for good.
- **The save queue goes by order, never by the computer's clock.** Requests and
  snapshots are numbered from one count as they happen. A request is skipped only if a
  stored snapshot was taken after it; one made after a snapshot is always written. With
  timestamps, a clock set back could pass off a quit's save as done without writing it.
  The owner decided this in review.
- **"Quit there first."** The owner chose this in review over "Log him out first.",
  which the job first asked for. It fits every character.
- **A shutdown saves through the same leaving.** Shutdown used to queue a save of its
  own beside each connection's, and told players they were saved before they were.
  Now it waits, at most 5 seconds, for the connections to leave and close.
- **Lost connections are a separate job (#69).** `FindOnline` gives the live character
  whether or not he has a connection, so that job can use it.

## Tests

- `OneSessionTests`: the real server over sockets, with a database whose saves, loads
  and deletions the test holds up. Takeover, the old window, windows at the same
  moment, deletion, coming straight back, failed saves and shutdown.
  `ASaveAskedForAfterASnapshot_IsAlwaysWritten_AndOneFromBeforeItIsNot` covers the order.
- `OneSessionLocksTests`: `CharacterLocks` counts who waits for a character's lock, so
  the tests of entering against deleting know that the second is held up. Nothing in the
  game uses the count.
- `CharacterSaveQueueTests.StoppingTheQueue_AnswersEveryoneWhoWaits` and
  `TheQueue_NeverAsksAClock`.

## Not this time

Characters staying in the world without a connection, idle timeout and escaping a
fight by disconnecting (#69), giving `PlayerState` the character's ID as its identity
(#66), switching into mobs, a safer delete confirmation, and `skillset`.
