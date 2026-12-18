# Vitals

**Who can change current and maximum HP, mana and movement?**

Start with the [game architecture discussion](../game-architecture.md) and
[existing decisions](../../architecture.md). This is a design conversation.
Keep implementation and project moves out of this session.

## Walk through the case

Compare a player and a mob casting the same spell. Trace a failed concentration roll and a formula failure after concentration succeeds. Then consider regeneration when a temporary maximum falls.

## Decision to discuss

Separate the decision to charge a cost from how a resource changes. Identify which mob differences are deliberate. Leave the schedule to Time and the consequences of death to Combat.

## Starting points

- [RegenerationService.cs](../../../src/EliteMud.Game/RegenerationService.cs)
- [SpellCasting.cs](../../../src/EliteMud.Application/Spells/SpellCasting.cs)
- [IWorldState.cs](../../../src/EliteMud.Application/World/IWorldState.cs)
- [CastCommandTests.cs](../../../tests/EliteMud.Tests/Commands/CastCommandTests.cs)
- [28-content-driven-damage.md](../../intents/28-content-driven-damage.md)

## Before closing

Follow the [handoff instructions](../game-architecture.md#closing-a-session).
