# Possessions

**Who guarantees that an item has exactly one location?**

Start with the [game architecture discussion](../game-architecture.md) and
[existing decisions](../../architecture.md). This is a design conversation.
Keep implementation and project moves out of this session.

## Walk through the case

Compare wearing a carried shield, restoring it at login and equipping a newly spawned mob. Try an occupied slot after the item is found. Check the command response, both collections and the next save.

## Decision to discuss

Identify the owner of transfers and the checks specific to each command. Distinguish placing a new item from moving an existing one. Leave equipment bonuses to Stats.

## Starting points

- [WorldState.cs](../../../src/EliteMud.Application/World/WorldState.cs)
- [WorldModels.cs](../../../src/EliteMud.Game/WorldModels.cs)
- [IWorldState.cs](../../../src/EliteMud.Application/World/IWorldState.cs)
- [WearHandler.cs](../../../src/EliteMud.Application/Commands/Wear/WearHandler.cs)
- [CharacterMapper.cs](../../../src/EliteMud.Application/Session/CharacterMapper.cs)
- [WorldStateObjectResetTests.cs](../../../tests/EliteMud.Tests/Server/WorldStateObjectResetTests.cs)

## Before closing

Follow the [handoff instructions](../game-architecture.md#closing-a-session).
