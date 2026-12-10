# Intent 3: commands for any character

## Why

> otherwise attacks and spells will drift apart between them

## What

> commands should work for any character, player or mob

> As part of it, add ArchUnitNET (TngTech.ArchUnitNET.xUnit) to the test project, with this decision as the first
> rule. Use FreezingArchRule and commit the list of known violations.

> Also cover CommandContext, which only accepts a player today.

## Not this time

> Your list is fine

The list was:

- A common `Character` type for players and mobs (#141).
- Converting `cast`, `kick` and the other attacks. Skills and spells stay on the list of known violations.
- Mobs choosing to use commands on their own.

## Scenarios (drafted by the agent, confirmed by Christoffer)

1. **A mob can do it too.** A mob in a fight runs `flee`. It ends up in another room, its fight stops, and players in
   the room it left see it panic. It loses no experience, as in legacy. `score` and `stat` describe a player only: a
   mob gets a short refusal, not a crash.
2. **Same game for players.** All eight converted commands, and automatic fleeing (`wimpy`), show exactly the same text
   and do the same thing as today.
3. **The rule holds.** Someone writes a new command that only accepts a player: the tests fail and name it. The
   player-only code that exists today is on a committed list and doesn't fail them.
