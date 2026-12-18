# Progression

**What has the character earned independently of current class rules?**

Start with the [game architecture discussion](../game-architecture.md) and
[existing decisions](../../architecture.md). This is a design conversation.
Keep implementation and project moves out of this session.

## Walk through the case

Learn a spell, lose access to its teacher, save and return. Compare casting, further improvement and training. Trace a kill that grants experience to a mob as well as a player.

## Decision to discuss

Map earned knowledge, gain timestamps, class eligibility and level gains. Distinguish current behaviour from the agreed training target. Leave any changes to training content in the existing plan.

## Starting points

- [PlayerProgression.cs](../../../src/EliteMud.Application/Progression/PlayerProgression.cs)
- [CombatExperience.cs](../../../src/EliteMud.Application/Progression/CombatExperience.cs)
- [CharacterMapper.cs](../../../src/EliteMud.Application/Session/CharacterMapper.cs)
- [PlayerProgressionTests.cs](../../../tests/EliteMud.Tests/Progression/PlayerProgressionTests.cs)
- [class-training.md](../../plans/class-training.md)

## Before closing

Follow the [handoff instructions](../game-architecture.md#closing-a-session).
