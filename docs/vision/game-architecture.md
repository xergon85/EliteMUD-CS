# Game architecture

*Design discussion opened 18 December 2026. Start with [Characters](game-architecture/characters.md).*

We want to run a complete encounter in EliteMud.Game without opening a database
or accepting a Telnet connection. A test should be able to put a player and a
mob in a room, equip them, start a fight, advance a round and inspect the result.
A future [content editor](content-tooling-and-export.md) should be able to preview
the same mob using the same stat calculations.

## Why start inside Game?

Follow a shield. A player carries it in [PlayerState](../../src/EliteMud.Game/WorldModels.cs),
alongside spell improvement timestamps, a reply target and a save request.
A mob has separate inventory and equipment code in
[IWorldState.cs](../../src/EliteMud.Application/World/IWorldState.cs).
[WorldState](../../src/EliteMud.Application/World/WorldState.cs) moves a player's
shield from inventory into a slot. A zone reset can put one straight onto a mob.
Which code guarantees that a shield ends up in exactly one place?

Moving all three files into one project would leave that question unanswered.
First identify the rule, the state it protects and every way to change it.
[Affects](../intents/15-mob-affects-wear-off.md) give us a useful precedent.
Players and mobs share AffectList, yet someone still has to tick both populations.

## Direction and open decisions

- **Agreed direction.** Design the internal game model before moving code between
  projects. Keep the [existing design decisions](../architecture.md) in force.
  Commands, skills and spells must continue to work for players and mobs.
- **Character model.** [Character](../architecture.md#character-design-target)
  will replace `ICombatant` when it can serve the same callers. Keep inheritance
  one level deep and compose shared behaviour.
- **Deferred.** Revisit project references, command and message placement,
  content loading, scripting integration and the future of Application after
  the ownership questions below. The [solution guide](../../README.md#solution-layout)
  describes today's projects.

## One discussion per session

Open a fresh session with one handoff. For example, copy this request.

> Read docs/vision/game-architecture/characters.md and follow that handoff.
> Discuss the design with me. Keep the session to that area and leave code unchanged.

| Handoff | Question to settle | Status |
| --- | --- | --- |
| [Characters](game-architecture/characters.md) | What makes a character the same individual over time? | Core design agreed. Switched communication and idling remain open. |
| [Abilities and stats](game-architecture/stats.md) | Which values are stored and which are derived? | Open |
| [Vitals](game-architecture/vitals.md) | Who can change current and maximum HP, mana and movement? | Open |
| [Progression](game-architecture/progression.md) | What has the character earned independently of current class rules? | Open |
| [Possessions](game-architecture/possessions.md) | Who guarantees that an item has exactly one location? | Open |
| [Combat](game-architecture/combat.md) | What belongs to a character and what belongs to a fight? | Open |
| [World](game-architecture/world.md) | Who owns the link between a live instance and its room? | Open |
| [Time](game-architecture/time.md) | What does advancing one unit of game time guarantee? | Open |

## Closing a session

1. Check the current branch and relevant intents. Compare the scenario with
   legacy C and cite file and line numbers. Distinguish observed behaviour,
   a proposed change and any deliberate departure from legacy.
2. Discuss the trade-offs with the owner. Record the outcome in that handoff,
   including who owns the rule, which callers stay unchanged, what the next
   example costs and a test that would prove it. Include a failure after an
   initial check succeeds and the visible and saved result where applicable.
3. Update the table with the outcome or the next unanswered question. Link
   questions for other areas from their handoffs so they survive a fresh session.
   Keep tentative ideas here. Record agreed lasting rules in
   [architecture.md](../architecture.md).
4. Stop at the design boundary. Once the areas agree, review dependencies
   across them before proposing a migration plan.
