# Abilities and stats

**Which values are stored and which are derived?**

Start with the [game architecture discussion](../game-architecture.md) and
[existing decisions](../../architecture.md). This is a design conversation.
Keep implementation and project moves out of this session.

## Walk through the case

Give a character a strength bonus from gear and another from an affect. Remove the gear, let the affect expire and reload. Trace the base score and effective score at each step.

## Decision to discuss

Map who supplies modifiers, combines them and applies caps. Compare legacy abilities and tmpabilities. Show how a mob preview gets the same answer as combat. Leave resource spending to Vitals.

## Starting points

- [AbilityScores.cs](../../../src/EliteMud.Application/Progression/AbilityScores.cs)
- [EffectiveStats.cs](../../../src/EliteMud.Application/World/EffectiveStats.cs)
- [EquipmentModifierTests.cs](../../../tests/EliteMud.Tests/Stats/EquipmentModifierTests.cs)
- [EffectiveStatsTests.cs](../../../tests/EliteMud.Tests/Game/EffectiveStatsTests.cs)
- [21-stat-foundation.md](../../intents/21-stat-foundation.md)

## Before closing

Follow the [handoff instructions](../game-architecture.md#closing-a-session).
