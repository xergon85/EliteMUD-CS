# Combat

**What belongs to a character and what belongs to a fight?**

Start with the [game architecture discussion](../game-architecture.md) and
[existing decisions](../../architecture.md). This is a design conversation.
Keep implementation and project moves out of this session.

## Walk through the case

Have two attackers fight one target. Let the target flee or die before the next round. Check every participant’s opponent and position. Compare a hostile affect that never starts a fight.

## Decision to discuss

Trace authorization, engagement, damage and cleanup separately. Preserve Attack.Start as the shared authority. Identify who clears stale references when someone leaves. Leave room membership to World.

## Starting points

- [Attack.cs](../../../src/EliteMud.Application/Combat/Attack.cs)
- [CombatCalculator.cs](../../../src/EliteMud.Game/CombatCalculator.cs)
- [CombatDamage.cs](../../../src/EliteMud.Application/Combat/CombatDamage.cs)
- [FightingTests.cs](../../../tests/EliteMud.Tests/Combat/FightingTests.cs)
- [CombatTickTests.cs](../../../tests/EliteMud.Tests/Combat/CombatTickTests.cs)

## Before closing

Follow the [handoff instructions](../game-architecture.md#closing-a-session).
