# Thor is the same character after a new login, and is saved with or without a connection

Closes #66 and #98.

## Why

Thor attacks a troll that remembers its enemies, then quits and logs back in. The troll had
forgotten him, because the game knew Thor by the number of his connection, and he gets a new
one at every login. In legacy it would still come after him: `remember` stores the character's
lasting number (`mobact.c:280-296`). The same gap was in the way of the next job, where Thor
stays in the world when his connection drops: only the connection knew which saved character he
is, so without one he couldn't be saved, and a death or lost gold could be undone by logging in
again.

## Shape

`PlayerState.Id` is the ID of the saved character. The connection's number stays in Server.

```csharp
var player = CharacterMapper.ToPlayerState(character, _worldState, _affects, _log);  // Id = character.CharacterId

foreach (var player in _worldState.Population.Players.ToList())
    await _saveQueue.QueueSaveAsync(player, cancellationToken);
```

- The save queue takes the player and nothing else, so nobody can save Thor under someone
  else's ID.
- Autosave and requested saves go through the players in the world, not the connections.
  `GameTickService` no longer has the `ConnectionRegistry`.
- `ConnectionContext` has no character ID of its own, and the registry finds who is online by
  the player's.

## Choices

- **Thor carries his ID.** The other way was to let the connection registry list everyone online
  with their ID. That is a smaller change, but everything that saves would have to ask the
  registry who Thor is, even when he has no connection. The owner sees a lost connection as Thor
  losing his driver, not his body, and saving belongs to the body.
- **A job of its own, before lost connections (#69).** It can be reviewed by itself, and the next
  job is then only about the driver.

## Who uses `PlayerState.Id`

Nothing depended on it being the connection's number.

- `MobMemory` and `MobAiService` store and look up who a mob remembers. This is the change a
  player notices.
- `ActMessageService.IsViewerEntity` tells "you" from a name. A character is in the game once
  ([one session](38-one-session.md)), so two players in a room never have the same ID.
- `ScriptingEngine.BuildPlayerTable` gives scripts `player.id`. No script in the content reads it.
  One that does now gets the same number after every login.
- `CharacterSaveQueue` and `ConnectionRegistry`, new here.

The log's `[Session N]` is still the connection's number.

## Tests

- `CharacterIdTests`, where every login loads a new `PlayerState` from the database, on a
  connection whose number isn't the character's: a mob that attacks or hunts Thor after a new login and leaves
  Freja alone (scenarios 1 and 2), one that killed him, one that respawned and another of its
  kind (3), an autosave, a level-up, a death and a failed save without a connection (4), two
  players saved as themselves (5), and "you" and the name in a room message (6).
- `OneSessionTests.AMobHeHurt_LeavesFreyaAlone_AndAttacksHimAfterANewLogin`: scenarios 1 and 2
  over real logins. The other tests there cover scenario 6 as before.
- `CharacterMapperPersistenceTests.Load_GivesThePlayerTheIdOfTheSavedCharacter`.

### Changed

No assertion changed.

- Every test that calls `ToPlayerState`, the save queue, `ConnectionContext` or `GameTickService`
  leaves out the argument that is gone.
- `CharacterSaveQueueTests.ASaveThatFails_IsLoggedAsAnError_AndTheNextIsStillSaved` made the save
  fail with no player at all. The queue now needs the player to know whom to save, so the player
  has no race instead, which the database refuses.
- `NumericRangeInGameTests.SavedAndLoaded` stores the character under the player's ID before the
  save, instead of giving the queue the ID the database chose.
- `TestGame.Connect` can take a connection number that isn't the player's ID, and the rat in
  `OneSessionTests` can have flags.

## Not this time

Thor staying in the world when the connection drops, "(linkless)", the idle count, and keeping
him online until his last save has worked (all #69). A separate type for the ID (#37). The save
port, and replacing `SaveRequested` (#118). Mobs remembering across a server restart, which
legacy doesn't do either.
