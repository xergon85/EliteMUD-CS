# A broken formula cannot turn an invalid number into a game result

## Why

A builder can write a Cure Light formula that works at level 1 but divides
by zero at level 20. The startup sample passes. When the player casts it,
an invalid number can reach the integer conversion and be treated as a
successful heal. Kick damage and level gains have the same gap. The builder
should hear which calculation failed, and the player should keep the state
they had before the failed calculation.

## Shape

Start from main after `formula-limit`. The evidence below is from #186
(`0dcf5f4`). Check the merged failure handling before editing. Read
`docs/architecture.md` on failed actions, `docs/content-schema.md`, intents
20, 24–26 and 28 and the execution-limit intent. Legacy uses integer math
for cures (`magic.c:415–464`), Kick (`act.offensive.c:672`) and level gains
(`limits.c:245–302`). Preserve the port's truncation toward zero for valid
results. This job concerns values Lua can return where the game needs an int.

1. Put the mandatory check in Scripting at the conversion from a Lua number
   to an integer result. Both `FormulaEvaluator.EvaluateInt` overloads must
   share it. The direct overload casts the raw number today. The slot overload
   checks only when `FormulaSlot.Whole` is set. `FormulaChecker` samples slots,
   while skills and progression often evaluate formula text directly.
   Changing only the heal field or only the checker would leave a bypass.
2. Evaluate once. Reuse #186's `WholeNumber` rule. Require a finite result in
   the inclusive range −2147483648 through 2147483647. Check the original
   double, including any field minimum, before truncating toward zero.
   Reject NaN, either infinity and values even a fraction outside the limits.
   Report a named `FormulaEvaluationException` with the reason and offending
   value. Preserve source locations. Never clamp, wrap, reroll or retry.
3. Keep stricter rules with the field that owns them. Damage and duration
   still reject −0.5. Signed modifiers still accept negative numbers.
   A finite in-range negative heal continues to restore zero HP as in intent
   20. A missing optional constraint cannot disable the integer check.
   Retire redundant opt-in flags where practical. Update their documentation.
4. Use the same rule for startup samples, `--validate` and every real use,
   including restores and legacy field adapters. Keep static checks and the
   existing severity for broken formulas. Reuse the failure paths established
   by `formula-limit`. Verify they handle numeric failures before committing
   dependent changes and that unrelated commands and evaluations still work.
5. The evaluator owns representability. Game code owns gameplay limits,
   messaging and costs. Adding a new integer formula must require no range
   code in a skill, effect, progression caller or checker. Preserve the raw
   `EvaluateNumber` contract, boolean formulas, the Lua environment and dice
   restrictions. Check actual usages again on the job base.

## Choices

- The owner separated execution limits from numeric validity. This job
  handles a formula that finishes and returns a bad number. Keep the shared
  execution budget and recursion safeguards unchanged.
- Apply the check to all integer results, including progression, because
  the two public conversion paths serve multiple domains. Keep per-field
  minima explicit. Do not introduce a blanket rule against negative values.
- Validate the final result. Intermediate Lua arithmetic can be fractional.
  A checked cast alone would accept a fraction just outside an endpoint.
  Keep JSON integer literal validation separate and unchanged.

## Scenarios

Use disposable content copies. For broken examples assert the actual slot,
reason and resulting state. A parse error, an unknown name or the execution
limit firing cannot stand in for rejection of a numeric result.

1. **Both paths agree at the edges.** Exercise direct text, a slot with no
   explicit limits, and a constrained slot. At the evaluator boundary accept
   both Int32 endpoints, 2147483646.5 and −2147483647.5 with truncation.
   Reject `2147483647.5`, `-2147483648.5`, `1e12`, `-1e12`, `0/0`,
   `1/0` and `-1/0` through both paths and the checker. Repeat with a
   field minimum of zero for −0.5 and 0. Prove a valid random result is
   rolled once. Keep the raw number and boolean APIs working as before.
   - Tests: `NumericRangeTests`: `ANumberWithinAnInt_IsMadeWholeTowardZero_EveryWay` (both ends, 2147483646.5,
     −2147483647.5, ±3.7 and −0.5, through the text, a slot without limits and the check),
     `ANumberBeyondAnInt_Fails_EveryWay` (the seven, through the text with and without a name, a slot without limits,
     a slot with a least value of 0 and the check, each with its name, `WrongResult`, the number and why),
     `ALeastValue_IsCheckedBeforeTheNumberIsMadeWhole`, `AFormulaThatRolls_RollsOnce` and
     `TheRawNumber_AndTrueOrFalse_AreAsBefore`. `WholeNumberTests` is unchanged.
     `FormulaNumberRuleTests.OutsideScripting_NothingTakesAFormulasRawNumber` reads the game's source with the
     compiler: no code outside Scripting names `FormulaEvaluator.EvaluateNumber`, so no caller makes a formula's number
     whole itself; `TheRule_FindsTheCalls` shows that it finds a call, a method group and Scripting's own.
2. **Builders see all failures.** Break Cure Light's `effects[0].amount`,
   Kick's `damageFormula` and a level-up profile's `manaGain` in one copy.
   Run startup checks and `--validate`. Require the actual spell path and
   field, named skill and profile slots, the numeric reasons, nonzero
   validation exit and controlled startup refusal. Check a heal through
   the old `healingFormula` adapter too. Fix the data and verify clean startup.
   - Test: `NumericRangeInGameTests.EveryNumberThatIsNoWholeNumber_IsToldWhereItIs`: `rules/spells/cure-light.json,
     effects[0].amount (spell 16 'cure light')` came to NaN, `rules/spells/old-cure.json, mechanics.healingFormula
     (spell 994 'old cure')` to 2147483647.5, `kick.damageFormula` to 1000000000000 and `level-up/mage.manaGain` to
     −Infinity, each with why; startup stops on the four, `--validate` counts 4 errors, and once mended the same copy
     starts and validates with none.
3. **A cure fails only in play.** Use
   `if level == 20 then return 0/0 end return 7`. Pass the level-1 sample.
   At level 20, after successful concentration, show the broken-spell
   message and keep the cast wait. No mana, HP or proficiency change.
   The next command works. Compare a legal negative heal and a valid
   fractional heal. Preserve excess HP above the maximum.
   - Tests: `ACureThatIsNoNumberAtTheCast_CostsOnlyTheWait` (the copy passes startup; at level 20 concentration is
     rolled once and holds, then the broken-spell line and the wait, and no mana, proficiency, gain time or hit points
     change; the log names `cure light.effects[0].amount` and `WrongResult`; a magic missile after the wait works) and
     `ACureThatIsAWholeNumber_HealsAsBefore` (−5 heals 0, 7.9 heals 7, a friend at 150 of 100 keeps 150; each is paid).
4. **Active and passive skills.** Reach Kick's damage formula after its
   hit check succeeds. Return a fraction beyond the maximum only on the
   runtime branch. For Dodge, pass activation before an invalid effect
   result. Assert the formula failure reaches the appropriate recovery
   boundary. Verify messages or logs, costs, HP, proficiency, connection
   and the next combat round against the merged execution-limit behavior.
   No invalid result may become a hit, a defense or a zero-valued success.
   - Tests: `AKickWhoseDamageIsNoWholeNumber_ChangesNothing` (the roll to hit comes up 1, so it hits; the damage is
     2147483647.5 at level 20 only: `InputPulse.BrokenFormula`, no wait, no skill change, no damage, no fight, the
     session goes on, and `kill` then fights) and `ADodgeWhoseEffectIsNoNumber_EndsThatSwing` (0/0 at level 20 after
     the dodge comes off: that swing ends, logged, no hit points or skill lost, and the next round's swing lands).
     Both are the merged execution-limit tests with a number in place of a loop.
5. **No partial gain.** Exercise the XP cap for player and mob awards.
   Since #187, `PlayerProgression.GainExperience` calculates all level-up
   gains before committing XP when an award crosses a level threshold.
   Test that ordering with a real player award that crosses the threshold.
   Let HP gain succeed and mana gain return infinity only at the actual
   level. Assert that XP, level, maxima, stats and title remain unchanged
   both immediately and after saving and reloading. Fix the formula and
   verify that the same award advances the player exactly once.
   - Tests: `ACapThatIsNoNumber_GivesNoKillerAnything` (a cap of 1/0 at level 10: a player's and a mob's kill give
     nothing, two errors logged by `progression/rules.maxGainFormula`) and
     `ALevelUpThatIsNoNumber_GivesNothing_UntilMended` (the hit's own experience brings the hero to the threshold, and
     the kill's award crosses it: hit points work out, mana comes to Infinity at level 10; level, experience, maxima,
     stats and title are as before, also once saved through the save queue into SQLite and loaded from it as at
     login; with the formula mended, the same award gives level 11 once, experience 0 and 10 more mana).
6. **Existing constraints survive.** Exercise damage, duration, negative
   affect modifiers and saved-affect restoration with valid and invalid
   values. Keep a failed restore recoverable through save and reconnect.
   Run the formula, spell, skill, progression and session tests, then the
   full suite. Start the server and run `--validate` on shipped content.
   Compare failures with the job base, including the known object importer test.
   - Tests: `SavedAffectsTests.ABonusThatIsNoWholeNumberAtItsSavedLevel_IsKept_AndComesBackWhenMended` (1/0 and
     −2147483648.5 at the saved level: kept through two logins and saves, the other affect works, and it comes back
     when mended), which shares its body with the loop's test. Damage, duration and negative modifiers keep their
     tests, unchanged: `FormulaConstraintTests`, `DamageSpellTests`, `BuffFailureTests`, `EffectFieldsTests`. The full
     suite fails only `LegacyImporterTests.ImportAsync_WritesObjectData`, as on the base. `--validate` on the shipped
     content exits 0, and the server starts.

## Not this time

- No execution budget changes, new formula language, new balance limits,
  changes to dice endpoints or conversion of raw Lua intermediates.
- No changes to how valid healing updates position, class training, or
  general arithmetic overflow after a valid integer has been returned.
- No redesign of combat, persistence or the world scripting engine.

## What changed

**One conversion.** `FormulaEvaluator` has one private step that turns the number a formula returned into the int the
game uses, and both `EvaluateInt` calls go through it: the one that takes a formula's text, which skills and level
gains use, and the one that takes a slot, which effects and the check at startup use. It checks the number against
`WholeNumber` (#186's rule) and only then makes it whole, toward 0, as before. A number is refused when it is NaN,
either infinity, below −2147483648 or above 2147483647, fraction included, or below the slot's least value if it has
one. The refusal is a `FormulaEvaluationException` with `Reason` `WrongResult`, the `FormulaName` the caller gave, and
a message with the formula, the number as Lua had it and why: `Formula kick.damageFormula (return 1e12) came to
1000000000000, beyond the whole numbers the game can count.` (a formula given no name is `Formula (return 1e12) ...`).
The formula is evaluated once; a refused number is never clamped, wrapped, rolled again or worked out again.
`EvaluateNumber` and `EvaluateBool` are as they were, and so are the limits, the environment and the dice.

**Who owns what.** The evaluator owns whether a number can be a whole number. A field owns only its least value:
`FormulaSlot` now takes `int? AtLeast` instead of a `WholeNumber?` that could be left out, so leaving out a limit no
longer turns the check off. `NumberField.Whole`, which `apply_affect`'s `modifier` set to opt in, is gone, as every
formula is now checked. Damage and duration keep `AtLeast = 0`; the modifier and the heal's amount have none, so −3.7
is −3 and a heal below 0 still restores nothing, which `HealHandler` decides. Skills, `ExperienceService`,
`FormulaChecker`, `BoundNumber` and the adapters for old spell fields call the evaluator as before and have no range
code; the next formula that comes to a whole number needs none either. `FormulaNumberRuleTests` keeps it so: outside
Scripting nothing names `EvaluateNumber`.

**Where a failure goes.** Nowhere new: the number fails as a formula that doesn't finish does (intent 29), through the
callers' recovery points that #187 set up, which catch `FormulaEvaluationException` whatever its reason. Startup and
`--validate` list it as a broken formula; a cast pays only its wait; a typed command tells the player
`Something is wrong with that, and it stops here.`; a swing in a fight ends, logged; a kill's experience is withheld,
logged; a saved affect is kept as it was. Each works its numbers out before it changes anything, so a kick that hits
has dealt nothing, and a level-up has given nothing, when its number fails.

## Different on purpose

- A skill, level gain or heal formula that comes to no whole number now fails. Before, .NET's conversion saturated it:
  a cure of 0/0 healed 0 and cost its mana, a kick of 2147483647.5 hit as hard as the game lets one, a cap of 1/0 let
  every gain through uncapped, and a level-up's mana of 1/0 added 2147483647 to a short maximum, which wrapped.
- `FormulaSlot`'s last parameter is the least value (`AtLeast`), not a `WholeNumber`; `NumberField.Whole` is retired.
- Legacy has no counterpart: its formulas are C integer arithmetic, which can't come to NaN or a fraction beyond an int.

## Left for later

- A refused number shares `WrongResult` with a formula that returns the wrong type; the message tells them apart.
- `PlayerProgression` adds each gain to a short maximum (`(short)(player.MaxHitPoints + gain)`), so a valid but large
  gain, such as 40000, still wraps. Arithmetic after a valid int was out of scope.
