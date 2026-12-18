# World

**Who owns the link between a live instance and its room?**

Start with the [game architecture discussion](../game-architecture.md) and
[existing decisions](../../architecture.md). This is a design conversation.
Keep implementation and project moves out of this session.

## Walk through the case

Spawn two mobs from one definition. Move one, refuse a second move and reset the zone. Compare room membership and each instance’s RoomId after every step. Repeat the failed move with a player.

## Decision to discuss

Draw the boundary between definitions, instances and population indexes. Identify the operation that keeps both views consistent. Leave the character’s internal state and controller to Characters.

## Starting points

- [WorldModels.cs](../../../src/EliteMud.Game/WorldModels.cs)
- [WorldPopulation.cs](../../../src/EliteMud.Application/World/WorldPopulation.cs)
- [WorldState.cs](../../../src/EliteMud.Application/World/WorldState.cs)
- [WorldPopulationMobTests.cs](../../../tests/EliteMud.Tests/Game/WorldPopulationMobTests.cs)
- [WorldPopulationTests.cs](../../../tests/EliteMud.Tests/Game/WorldPopulationTests.cs)

## Before closing

Follow the [handoff instructions](../game-architecture.md#closing-a-session).
