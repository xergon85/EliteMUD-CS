# A character stays in the world when the connection is lost

Part of #69, which stays open for the idle count.

## Why

Thor is fighting a troll that is about to win. His player pulled the plug, and Thor was gone
from the room, saved and safe, although `quit` is refused in a fight. Someone whose internet
really failed lost the fight and their place in it too, instead of coming back to it. In legacy
the character stays, the fight goes on, and the player who logs in again gets the same live
character. The owner's picture is that Thor has lost his driver, not his body.

## Shape

A character leaves the game only when the player quits or the server shuts down. If a connection
ends in any other way, the character only loses the connection.

| | |
|---|---|
| The link is lost | The room sees "$n has lost $s link." The character is saved and stays |
| In the room | "(linkless)" after the name and title, with only the word in red, as legacy's `(#Rlinkless#N)` |
| `tell` and `reply` | "$E's linkless at the moment." |
| `who` | Not listed, since legacy lists connections |
| The player logs in again | "Reconnecting.", and the room sees "$n has reconnected." |

- `ConnectionContext.HasQuit` is set by `quit` and nothing else. `TelnetServer.EndInGameAsync`
  reads it under `GameStateGate`, since the link can drop while the `quit` still runs.
- `ConnectionRegistry.LoseLink` removes the connection and keeps the character online, so
  `FindOnline` still finds them for the next login and for a deletion, which is refused.
- Whether someone is linkless is asked through `ICharacterOutput.IsConnected`. There is no flag
  on the character that has to be kept in step.
- Combat, affects, regeneration, mobs and death don't ask. Only what shows it to players does:
  `LookHandler`, `TellHandler`, `ReplyHandler` and `WhoCommand`.
- The save when the link is lost is queued under the gate and waited for by nobody. If it fails,
  the next tick tries again, as for any requested save.
- A shutdown takes those without a connection out of the world and saves them, beside the
  connections that leave and within the same 5 seconds.
- Lines typed but not yet run belong to the connection and go with it.

## Choices

- **The fight goes on and Thor can die,** with everything in combat working as if the player were
  there, `wimpy` too. The owner chose this over any mercy for a lost connection.
- **No divine rescue.** Legacy moves a linkless character to safety if they aren't fighting. As
  its code reads, that happens only once they are down and the next hit doesn't kill
  (`fight.c:821`, `:1018`). A connected character gets no such rescue, so losing the link would be
  better than staying.
- **Death is the same with and without a connection.** Legacy leaves the gold out of the corpse
  and gives the killer no experience (`fight.c:343`, `:1034`). It needed to, because it never
  saves a character without a connection (`db.c:2678`), so gold and experience came back at the
  next login. Here the death is saved.
- **A command that crashes counts as a lost connection.** The server closes the connection when
  our own code fails, and the player didn't choose to leave. Every way for a connection to end is
  a lost link unless it is named as leaving, so a new one is safe by default.
- **The idle count is a job of its own.** Until it is there, a linkless character stays until the
  player logs in or the server stops. The game has no players yet.

Legacy: losing the link `comm.c:1378-1384`, reconnecting `interpreter.c:1527-1543`, the room
`act.informative.c:417-418`, tell and reply `act.comm.c:249` and `:287`, who `act.informative.c:1440`.

## Tests

- `LinklessTests`: the fight, `wimpy`, player killing (scenarios 1 and 3), and what others see (4).
- `OneSessionTests`, over sockets: a dropped connection and a crash in a fight (1), reconnecting
  with a save held up and old lines thrown away (2), leaving, a takeover and dropping before the
  game (5), shutdown (6), deleting (7), and a save that fails.
- `CharacterIdTests.WithoutAConnection_ADeathTakesTheGoldAndTheExperience_AndIsSavedSo` (3).
- `SessionCharacterOutputTests`: the registry when a link is lost.

### Changed

- `OneSessionTests.LosingTheConnectionInAFight_EndsItAtOnce_AndSavesHim` said the opposite of this
  job, and is now `LosingTheConnectionInAFight_LeavesHimInIt_AndSavesHim`.
- `StraightBackIn_...`, `WithoutANewLogin_...` and `IfTheLeavingSaveFails_...` ran once for `quit`
  and once for a lost connection. A lost connection is no longer leaving, so they run for `quit`.
- `ConnectionRegistry.Find(int)` was used only by tests and is gone.

## Not this time

The idle count, the void and removing idle characters, connected or not, and keeping a character
in the game until the last save has worked: the next job, for which #69 stays open. The rest of
#69 is about `quit`: `NO_QUIT` rooms, the item cap and dying players. Noticing a connection that
dies without telling the server: until the server notices, the player still counts as connected.
Switching into mobs. `who`'s options.
