# Intent 1: how commands are handled

## Why

> It is messy having 3+ files for one command

## What

> I would prefer if it was contained in one place.

## Not this time

> We dont really need any of that, we just need a foundation we can use to convert/add/etc the rest

"That" was: all 513 legacy command names, socials as data, queueing commands during wait state, and converting
every command at once.

## Scenarios (drafted by the agent, confirmed by Christoffer)

1. **One place.** Open the one file for `flee` and find its name, its checks, what it does and its messages.
2. **Same game.** A player in a fight types `flee` and sees the same messages, XP loss and new room as today.
   Automatic fleeing (`wimpy`) also works as it does now.
3. **Side by side.** Commands that haven't been converted, such as `look`, still work exactly as before.

## Decisions

- Dec 9, 2026: "one file per command for now", instead of the family files in `docs/plans/command-architecture.md`.
- `flee` is the first command on the foundation.
