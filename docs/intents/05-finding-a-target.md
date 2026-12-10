# Intent 5: finding a target is shared, not part of bash

## Why

> We got alot of helper methods that are general purpose like FindCharacter, FindExit, IsName KeywordsOf, NameOf etc,
> that relates to stuff that has nothing to do with bash, so its stuff that really is unrelated to bash, but information
> it needs, and I assume it will also be needed in other places

And about the target:

> Im also wondering if its possible to pattern match the target, so we can switch on it its type

## What

- A shared `TargetFinder` in Application (`Commands/Shared`) takes over `FindCharacter` and `FindExit`, with legacy's
  name matching. It is the `TargetFinder` from section 4.6 of `docs/plans/command-architecture.md`, started with only
  what `bash` needs: characters in the room, and exits.
- Splitting the typed words (skipping legacy's fill words) isn't about bash either, so it moves out as well, as small as
  it can be.
- One shared name rule (legacy `isname`: whole words) lives next to the finder, and replaces `IsName` in bash.
- `KeywordsOf` and `NameOf` move to `ExitDefinition`: an exit knows its own name.
- The finder returns a closed set of target types that a command can switch on: a character, an exit, or not found with
  the reason to tell the actor. The command says which kinds it accepts, and the order it lists them is the order
  they're tried.
- A player and a mob are one case, the character (`ICombatant`).
- Being in a fight still comes first. That choice, and breaking the door, stay in `BashCommand`.

## Not this time

- Moving `kick`, `cast`, `track`, `consider`, `open`, `get` and the others to the finder. They match names differently
  today, so moving them changes the names they accept. Each is a later job. `TargetParser`'s behaviour, `DoorFinder` and
  `PortalFinder` are left alone.
- Finding objects, or unused code that prepares for it.
- Moving the lawful-room and player-killing checks out of the bash attack. They will become guards shared by all
  attacks, in a later job.
- Any other cleanup, including `BashSkillExecutor` and `BashSkill`.
- New architecture rules.

## Scenarios (agreed with Christoffer)

This is a refactoring, so they are about what stays the same.

1. **Same bash.** `bash` does exactly what it does today: same targets, same order, same messages, including legacy's
   oddities. The existing bash tests pass without changing what they expect.
2. **Only bashing.** `BashCommand` holds only what is about bashing. No name matching, word splitting or searching is
   left in it.
3. **Works without bash.** The finder can be used and tested on its own. Its tests cover characters, exits, the order of
   the kinds, `2.guard`, too large a number, and not found.
