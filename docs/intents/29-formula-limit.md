# A broken formula stops without freezing the game or disconnecting a player

## Why

During the review of #186, a spell formula that never finished stopped the
game for everyone. A recursive formula disconnected the caster. A builder
can miss both mistakes because startup tries one set of inputs. A formula
that works at level 1 can loop at level 20. The builder needs to know which
formula failed, and the player needs to be able to issue the next command.

## Shape

Start from main including #186 (`0dcf5f4`). Read `docs/architecture.md`
on failed actions, intents 23–28 and the formula section of the content
schema. This is a safeguard for the port's Lua formulas. Legacy balance,
dice, costs and casting requirements stay as they are.

1. Give each formula evaluation a fresh, finite execution budget. Own it
   once in `EliteMud.Scripting/FormulaEvaluator`, where numeric and boolean
   paths converge. Cover direct calls, bound slots, startup samples,
   `--validate`, spells, active and passive skills, saved affects and
   progression. Include both randomness modes and nested Lua calls.
   Keep the same environment restrictions. The separate world scripting
   engine is outside this job.
2. Stop actual execution on exhaustion. Guard recursion before the interpreter
   or host stack fails, including recursion that reaches its limit before the
   instruction budget. Return a named `FormulaEvaluationException` with a
   clear reason. Preserve the existing location details and distinguish bad
   input from a defect in the game. Do not mask unrelated exceptions.
3. Trace each caller to its recovery point. Startup and validation must finish
   checking independent formulas and retain their existing severity and exit
   behavior. At runtime a content error must leave the session, game loop and
   next evaluation usable. Retain the spell failure and save recovery contracts.
   Check skill and progression callers explicitly. They do not all catch
   formula errors today. Document the state before and after each failure.
4. Keep checks and use on the same execution path. A valid formula still
   evaluates once with the same inputs and random draws. Adding a new slot
   should require no timeout wrapper, per-effect budget or command change.
   Keep game rules and user messages out of Scripting.

## Choices

- Use one shared limit policy for all formula authors. Prefer a deterministic
  interpreter instruction budget with stack protection. Demonstrate the
  chosen settings against shipped content and explain the headroom. Keep
  limit values out of individual content files. A caller timing out while
  Lua continues on another thread still leaves runaway work behind.
- Give a failed evaluation no opportunity to resume. Never retry a roll
  or substitute zero, false or a successful result for a failed formula.
  A second cast must start with a clean environment and fresh budget.
- The owner chose separate jobs. Preserve #186's existing numeric checks.
  Execution limits apply to heals, skills and progression here. Changes to
  integer result conversion belong to `numeric-range-validation`.

## Scenarios

Run potentially hanging or process-fatal probes in a disposable process
with an external deadline and cleanup. An external timeout, disconnect,
crash or static rejection for an unrelated reason fails the test.

Each test below that runs a formula without end runs its body through `Isolated.Run`
(`tests/EliteMud.Tests/Isolation/Isolated.cs`): the test assembly is started again as a process of its own, which runs
that one method, and the test fails on any exit code but 0, or when it hasn't ended after 60 seconds, when its process
tree is killed. The tests are in `FormulaLimitTests` (the evaluator) and `FormulaLimitInGameTests` (what builders and
players meet) unless another class is named.

1. **The evaluator recovers.** Exercise `while true do end`, an endless
   repeat loop, tail recursion and non-tail recursion that consumes stack.
   Cover number and boolean results and both integer entry points. Assert
   the formula name and failure reason. On the same evaluator run a valid
   formula immediately afterwards. Repeat failures to catch leaked state,
   held locks or unfinished work.
   - Tests: `AFormulaWithoutEnd_Stops_AndTheEvaluatorGoesOn` (the four, and a loop in a nested function; through
     `EvaluateInt` with a name, `EvaluateInt` with a slot, `EvaluateNumber` without dice and `EvaluateBool`; three
     rounds, each followed by valid formulas, then one from another thread), `AStoppedFormula_DoesNothingMore` (a loop
     that rolls rolls no more once stopped), `AFaultOfTheGame_IsntAFormulaError` and `OtherFailures_SayWhatTheyAre`.
2. **The builder can locate every failure.** Put a looping damage formula
   and a recursive skill formula alongside another independent error.
   Exercise startup and `--validate` against the same copy. Check actual
   file and field for spells, named skill slot, the other finding and
   controlled failure. Verify shipped content still validates and starts.
   - Test: `EveryFailure_IsToldWhereItIs`: `rules/spells/test-bolt.json, effects[0].amount (spell 991 'test bolt')`
     didn't finish, `kick.hitFormula` went too deep, and `rules/spells/test-dud.json`'s `effects[0].save` is told
     beside them; startup stops on the two formulas, `--validate` counts 3 errors, and the shipped content passes both.
3. **A branch missed at startup.** Use a valid sample at level 1 and a
   loop at level 20. Cast after concentration succeeds. Keep the wait,
   mana, proficiency, target HP and existing affect as #186 specifies for
   preparation failure. No new combat. Show the broken-spell message.
   Verify the caster can issue another command and another player can act.
   Repeat with recursion and a friendly spell.
   - Test: `ASpellThatFailsAtTheCast_CostsOnlyTheWait`, for a damage spell that loops, one that recurses, and a heal
     that loops cast at a blessed friend at 50 hit points.
4. **Skills share the guard.** Exercise a real active skill and a passive
   defense. Make Dodge activation succeed before its effect loops. Try a
   boolean formula that recurses. Check the caller's message or log, both
   participants' state and the next combat round. Ensure a failed roll
   is never treated as success. Record any costs already committed.
   - Tests: `ASkillWhoseFormulaFails_ChangesNothing` (kick's damage that loops at level 20, kick's roll to hit that
     recurses: neither a hit nor a miss, so no fight; and bash's damage that loops after it hit, so nobody falls down)
     and `ADodgeWhoseEffectLoops_EndsThatSwing`. The costs each caller
     has committed are under "What a failure leaves".
5. **Restore and progression.** A saved bonus loops only at its saved level.
   Login continues, the broken entry stays recoverable across save and
   reconnect, and unrelated bonuses work. Separately exercise a level gain
   where an earlier formula succeeds before a later one exhausts its budget.
   Verify no partial gain is persisted and the next action works.
   - Tests: `SavedAffectsTests.ABonusThatLoopsAtItsSavedLevel_IsKept_AndComesBackWhenMended` (two logins, then the
     formula mended) and `ALevelUpThatLoops_GivesNothing` (the gain cap, hit points and mana work out, the movement
     loops; also `setlevel 5`, which rebuilds from level 1). `SetLevel_WhenTheSecondGainLoops_PreservesTheSavedCharacter`
     rebuilds a level 10 character, reaches level 2 in staging, then fails on the next gain and checks the original
     character both in memory and after saving and loading.
6. **Normal work still fits.** Check a finite loop and nested calls under
   the chosen limit and work just beyond it. Verify the budget resets for
   each formula, including a long series of valid evaluations. Keep known
   random sequences, forbidden randomness, numeric bounds and the nine
   shipped spells unchanged. Run the full suite and identify any difference
   from the known object importer failure.
   - Tests: `ALoop_FitsUpToTheLimit_AndNoFurther` (9000 turns of a sum fit, 9100 don't), `NestedCalls_FitUpToTheLimit`
     (199 calls deep fit, 250 don't), `EachEvaluation_HasAFreshBudget` (50 evaluations of nine tenths of the budget,
     then 10000 small ones), `ShippedFormulas_FitAThousandTimesOver` and `Dice_RollAsBefore`. Forbidden randomness,
     numeric bounds and the shipped spells keep their tests: `FormulaEvaluatorTests`, `FormulaCheckerTests`,
     `WholeNumberTests`, `DamageSpellTests`, `DamageUseTests`, `BuffFailureTests`, all unchanged. The full suite
     fails only `LegacyImporterTests.ImportAsync_WritesObjectData`, as before.

## Not this time

- No new spells, class migration, balance tuning, world script redesign,
  general transaction framework or unrelated kill recovery changes.
- No claim that an instruction budget limits all memory use or time spent
  compiling arbitrary source. Document what the guard actually covers.

## What changed

**The limits.** `FormulaEvaluator` has one policy for every formula: `MaxSteps` (100000 Lua instructions for one
evaluation) and `MaxCallDepth` (200 Lua calls open at once, the formula itself the first). Each evaluation runs in a
runner, a MoonSharp coroutine whose `AutoYieldCounter` makes the interpreter itself stop every 100 instructions and hand
back to the evaluator. There the evaluator counts the steps and reads the depth of the runner's stack, and either
resumes it or throws. A runner whose formula fails, whatever the reason, is never resumed again: the next evaluation
gets a new one, and its own budget. A runner whose formula returned waits for the next formula, so a valid formula
costs about what it did (a new runner allocates two of MoonSharp's 131072-entry stacks, about 2 MB, so it is made only
after a failure). A valid formula runs once, with the same environment, built-ins and dice as before; it isn't run
again to check it.

The headroom: the longest shipped formula, Magic Missile's amount, takes about 50 steps, and none calls a function of
its own. `ShippedFormulas_FitAThousandTimesOver` runs each shipped formula a thousand times in one evaluation, within
the limit. A loop that reaches the limit is stopped within a few milliseconds. 200 calls deep is Lua's own limit for
C calls; MoonSharp's own stacks hold 131072 calls. The depth is read every 100 instructions, and a formula fails
when it is found deeper than 200 there. As a call takes at least about 4 instructions, calls go at most about 25 past
200 before a read, never near 131072, and calls that go past 200 and come back between two reads pass
(`NestedCalls_FitUpToTheLimit`: 199 deep pass, 250 deep fail). Recursion stops on its depth after about 900 steps, long before the
budget.

What the limits cover: the instructions Lua runs, in the formula and in any Lua function it calls. Not covered: the time
to compile the text (MoonSharp's parser runs before the first instruction), the time or memory of one built-in call
(`math.floor` is one step), memory a formula builds, such as a long string, and Lua called back from a built-in: no
built-in calls Lua today, and one that did would run that call outside the limits, as MoonSharp doesn't auto-yield
inside a call from C#.

**The failure.** `FormulaEvaluationException` now has a `Reason` (`LuaError`, `WrongResult`, `BudgetExhausted`,
`RecursionTooDeep`) and the `FormulaName` the caller gave; the messages are as before, and the two new ones read
`formula kick.hitFormula ("...") went more than 200 calls deep; it may call itself without end.` and
`... didn't finish within 100000 steps; it may loop without end.` The exception means the content is wrong. A fault of
the game's own while a formula runs, such as dice that throw, comes out unchanged and is never wrapped as one
(`AFaultOfTheGame_IsntAFormulaError`).

**What a failure leaves.** Each caller's recovery point, and what is changed by the time a formula fails:

| Where the formula runs | Before this change, a loop / a recursion | Now |
|---|---|---|
| Startup and `--validate` (`FormulaChecker`) | Startup hung / the error escaped the check and broke every later formula | A broken formula like any other: the others are still checked, startup stops, `--validate` counts it and exits 1 |
| A cast (`SpellCasting`, before paying) | The game stopped / the caster was disconnected | The broken-spell line; only the wait is spent |
| A saved affect at login (`SavedAffects.Restore`) | Login hung, and the game with it / the login failed | The entry is kept as it was, with a warning; the others load |
| A typed command (`InputPulse`): kick, bash, backstab, rescue, track, `kill`'s first hit, `setlevel` | The game stopped / the session ended, as for any fault | `Something is wrong with that, and it stops here.`, logged with the line; the session goes on |
| A swing in a combat round (`CombatRound`), dodge and parry | The game stopped / that turn ended, logged | That turn ends, logged; the next round as usual |
| A mob's decision (`GameTickService.ProcessMobAi`) | The game stopped / that mob's tick ended, logged | That mob's tick ends, logged |
| A kill's experience (`CombatExperience.Killed`): the gain cap and the level-up | The game stopped / the kill stopped halfway | The killer gains nothing from that kill, logged; the kill is done |

What a typed command has done by the time its formula fails stays done; the session is kept because the content is at
fault, not the game. Each command works its formulas out before what it can't keep:

- Kick: the roll to hit and the damage come before the wait and the hit: nothing is changed.
- Bash: the damage is now worked out before the victim falls down, so a failure changes nothing. Its roll to hit came
  first already.
- Backstab: the wait (three rounds) is spent before the roll to hit, as legacy spends it hit or miss; the melee damage
  dice are rolled before the multiplier. No hit, no fight.
- Rescue and track: the roll comes first: nothing is changed.
- `kill`: its wait and, for a player with a weapon, the weapon's movement are spent before the victim's dodge or parry;
  no damage, no fight. The same movement is spent before a dodge in a combat round.
- Level gains: `PlayerProgression.GainExperience` works out the level-up before it sets the experience, and `setlevel`
  works out every level before it changes anything, the rebuild from level 1 included, so a failure leaves the player as
  they were. Before, the experience was set to 0 for the new level before the level-up was worked out, so a failure
  there took the player's experience and gave no level. The kill's damage experience, added as the hit lands, isn't the kill's and stays.

The tests: `EveryFailure_IsToldWhereItIs`, `ASpellThatFailsAtTheCast_CostsOnlyTheWait`,
`ABonusThatLoopsAtItsSavedLevel_IsKept_AndComesBackWhenMended`, `ASkillWhoseFormulaFails_ChangesNothing`,
`ADodgeWhoseEffectLoops_EndsThatSwing` and `ALevelUpThatLoops_GivesNothing`.

**Why a recursion disconnected the caster.** MoonSharp keeps its calls in fixed arrays of 131072. A recursion filled
them and failed with an `IndexOutOfRangeException`, a fault, which ended the session. Worse, the formulas ran on the
script's main processor, whose arrays stayed full: every later formula, anyone's, failed the same way until the server
restarted. A runner has arrays of its own, and is dropped after a failure. A tail call didn't fail at all: MoonSharp
reuses the frame past 65536 calls, so `return f()` looped forever.

Also: `ServerBootstrap.FormulaSlots` lists the content's formulas, which `CheckFormulas` checks and the headroom test
runs. `TestGame` takes a content folder, and the test project's entry point is `Isolated.Main`.

## Different on purpose

- A content formula that fails in a typed command no longer ends the session: the player is told and goes on. A fault of
  the game's own still ends it, as before (`DamageUseTests.AFaultAfterThePrice_EndsTheSession_AndIsntTriedAgain`).
- A kill whose experience formula fails gives the killer nothing for the kill, and the kill is done. Before, the
  failure stopped the kill halfway. The killer isn't told; the log names the formula.
- Bash works out its damage before the victim falls down. Legacy knocks down first; the dice are the same, as the
  knockdown rolls none, and the damage is dealt after the knockdown as before (`ASkillWhoseFormulaFails_ChangesNothing`).
- `setlevel` changes nothing when a level-up formula fails; before, it could leave the character rebuilt at level 1.

## Left for later

- Integer result conversion, for a direct `EvaluateInt` and a slot without a `WholeNumber`, is `numeric-range-validation`.
- The world scripting engine (`ScriptingEngine`, room scripts) has no limits and no sandbox; it is #112.
- Each evaluation compiles its text again, and MoonSharp keeps the bytecode of every compile in the script for the life
  of the evaluator, so its memory grows with every formula worked out. This was so before; compiling each formula once
  would end it.
- Backstab's wait is spent before its roll to hit, so a broken backstab formula costs the wait, as a failed cast does.
- A broken experience formula isn't told to the killer, only logged.
