# Where we are

**Intent 3 of 3:** commands for any character, player or mob (`docs/intents/03-commands-for-any-character.md`)
**Step 4 of 5:** try and merge
**Next action:** Christoffer tries the branch `commands-for-any-character`: `score`, then a fight and `flee`.

## The steps

1. **Intent:** why, what, not this time. In Christoffer's own words, saved in `docs/intents/`.
2. **Scenarios:** 1-3 examples that show it works. For a refactoring: what must behave as it does today.
3. **Build:** the agent builds it on its own branch, tests first.
4. **Try and merge:** Christoffer tries it, reads it, then merges or says what to fix.
5. **Three questions:** Did it get finished? Where did I get stuck or drift? Did it feel like mine?

## For the agent

- Start by saying which step we're on, then give **one** next action. Never a list of things to do.
- The steps are frozen until three intents are finished. Park ideas for improving them.
- When a new idea comes up, add one line under Parked and return to the current step.
- Christoffer writes the why and makes the decisions. Ask questions; don't write the intent for them.
- Update the top of this file whenever the step or next action changes.

## Parked

- The `create-api` branch (account API): paused Dec 9, 2026, everything pushed. Cards #146-#150 are left.
- `look` and `examine` in one file each (#127): seven other places use `look`, and it runs room scripts. Could be intent 3.
- Mobs get their skills (#72) and their natural attacks (#34): the data is in the zone files, but the game ignores it.
  To see a mob kick or bash, skills must also accept a mob, and the mob must choose to use them.
- `bash <mob>` never works: two commands are called `bash`, and the door one wins (#124, #133). Found while trying
  intent 3; it was broken before it.

## Answers to the three questions

### Intent 1: how commands are handled (PR #154, merged Dec 9, 2026)

1. Did it get finished? "yes, the first step"
2. Where did I get stuck or drift? "No it felt smooth and no drift from the intent"
3. Did it feel like mine? "Yes"

### Intent 2: convert more commands (PR #155, merged Dec 10, 2026)

1. Did it get finished? "yes"
2. Where did I get stuck or drift? "no problems"
3. Did it feel like mine? "yes"
