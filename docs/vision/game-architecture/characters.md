# Characters

**What makes a character the same individual over time?**

Start with the [game architecture discussion](../game-architecture.md) and
[existing decisions](../../architecture.md). This is a design conversation.
Keep implementation and project moves out of this session.

## Agreed behaviour

Spawn two guards from one definition. Attack A, quit and log in again.
Only A remembers the attacker. Kill A and spawn a replacement. Neither
remaining guard remembers the attack. Each guard owns its memory. Legacy
stores the player's ID (`mobact.c:288–296`). Today `MobMemory.cs:21` stores
`player.Id`, which `CharacterMapper.cs:52` takes from the connection.
Another guard needs no new memory rule. Persistent mobs can wait until
the core is stable.

Control owns switch, return and disconnect. On link loss while switched,
release the mob to AI and leave the original player linkless. This makes
cleanup explicit where legacy detaches the active mob (`comm.c:1377–1383`)
and AI checks a separate flag (`mobact.c:121`). Prove it by reconnecting
to the original and observing the guard act independently again.

## Agreed representation

The [character design target](../../architecture.md#character-design-target)
keeps player saves type-safe and gives shared actions one implementation.
With a single class and an origin field, saving the whole player would need
a runtime check. With separate implementations behind `ICombatant`, both
must supply each new shared component. Keep personal aliases on the player
and memory on the individual mob. A new kind of guard needs no subclass.

## Scenarios to prove

Test identity and control together in both legacy cases.

- **Linkless and reconnect.** A disconnected player character stays in the
  world until idle timeout. Change its HP while linkless. Reconnect before
  timeout and verify the same live character keeps the change. Legacy saves
  and detaches in `comm.c:1377–1383`. Reconnect discards the temporary login
  character and attaches to the existing one in `interpreter.c:1527–1543`.
- **Switch and return.** An immortal takes control of a mob. The connection
  remembers the original character while commands act through the mob.
  Return restores control of the original character. Try switching into an
  already controlled mob and verify both sessions retain control of their
  original characters (`act.wizard.c:1694–1716, 1723–1741`).

Control tracks the original player and the acting character. A switched
original still has a controller even while the mob receives the commands.

Today `TelnetServer.cs:236–248,275–293` creates a fresh player on entry
and removes it on disconnect. In the reconnect case above, start at 100 HP,
take 25 damage while linkless and verify 75 HP on reconnect and after
the next save and reload. For a failed switch after permission succeeds,
the second immortal hears the body is in use. Neither player's save changes.

Keep the same flee action for an autonomous and a switched guard. Only the
guard moves and ends its fight. The immortal sees the result and neither
character loses experience. Extend the existing mob flee scenario in
[MobCommandTests](../../../tests/EliteMud.Tests/Commands/MobCommandTests.cs).

## Open questions

Legacy uses the acting character for tells
and gossip (`act.comm.c:208–216,619,688–694`). Should a reply still reach
the guard after the immortal returns? Leave communication policy and the
original body's idle treatment open.

Legacy remembers the live sender (`act.comm.c:216,283–288`). Decide where
that relationship lives when settling reply behaviour. Switching starts at
level 110, idle immunity at 115 (`structs.h:742–747`, `act.wizard.c:1671`,
`limits.c:538–557`). See [Time](time.md).

## Starting points

- [WorldModels.cs](../../../src/EliteMud.Game/WorldModels.cs)
- [IWorldState.cs](../../../src/EliteMud.Application/World/IWorldState.cs)
- [WorldPopulation.cs](../../../src/EliteMud.Application/World/WorldPopulation.cs)
- [TelnetServer.cs](../../../src/EliteMud.Server/TelnetServer.cs)
- [CharacterRuleTests.cs](../../../tests/EliteMud.Tests/Architecture/CharacterRuleTests.cs)
- [03-commands-for-any-character.md](../../intents/03-commands-for-any-character.md)

## Before closing

Follow the [handoff instructions](../game-architecture.md#closing-a-session).
