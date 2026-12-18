# Time

**What does advancing one unit of game time guarantee?**

Start with the [game architecture discussion](../game-architecture.md) and
[existing decisions](../../architecture.md). This is a design conversation.
Keep implementation and project moves out of this session.

## Walk through the case

Trace a combat round and a game hour separately. Follow a waiting player and a mob with the same timed affect as the player. Check expiry, messages and the first action allowed after waiting.

## Decision to discuss

Separate scheduling from simulation. Identify ordering, which characters are visited, and what GameStateGate protects. Describe how a test could advance each interval without wall-clock delays. Leave resource arithmetic to Vitals.

When considering idle time, see [Characters](characters.md#open-questions).
Should activity through a mob count for the original player?

## Starting points

- [GameTickService.cs](../../../src/EliteMud.Server/GameTickService.cs)
- [InputPulse.cs](../../../src/EliteMud.Server/InputPulse.cs)
- [AffectList.cs](../../../src/EliteMud.Game/AffectList.cs)
- [AffectTickTests.cs](../../../tests/EliteMud.Tests/Spells/AffectTickTests.cs)
- [CombatTickTests.cs](../../../tests/EliteMud.Tests/Combat/CombatTickTests.cs)
- [15-mob-affects-wear-off.md](../../intents/15-mob-affects-wear-off.md)

## Before closing

Follow the [handoff instructions](../game-architecture.md#closing-a-session).
