# Several commands on one line, with `;`, and in an alias, with `&`, as in legacy

## Why

> I want to chain commands like in legacy

> "`;` for several commands on one line and `&` in an alias. Right after typed-during-wait" (parked 2026-12-11)

Today a line is one command. `;` is taken as part of the command's text, and an alias with `&` or `;` is refused with "An
alias can only hold one command for now." (#164). Personal aliases (#164) and the queue for what is typed during a
wait (#168) both left this for this job.

## Shape

How legacy does it (`interpreter.c:767` `process_multi_commands`, `comm.c:405`, `modify.c:782` `process_alias_replace`):

- The alias is expanded first, then the line is cut at the first `;` (several `;` in a row count as one). The first part runs
  now; the rest goes into one slot on the connection (`mult_input`).
- The rest runs on the next pulse after a typed line, and 3 pulses after a part of a chain (the wait is set to 1 after a
  typed line and to 3 after a part, comm.c:411, 416), and waits for lag as anything does. It goes through the interpreter again, so its first
  word can be an alias and it is cut again.
- A newly typed line runs before the rest and throws it away (`command_interpreter` clears `mult_input` each time).
- Rest over 79 characters: "***Multi-command-line too long or too complex."; the first part still runs, the rest is dropped.
- `&` in an alias becomes `;` when the alias is set, and is shown as `;`. `alias x a;b` sets `x = a` and runs `b`, since the
  alias line is cut too.

```
CommandRouter.HandleLineAsync(line):
    line = aliases.Expand(line)
    (now, rest) = cut at the first ';'
    connection.Rest = rest                   // over 79 characters: the legacy message, the rest dropped
    run(now)

InputPulse, a player who can act:
    a typed line?  -> run it; the rest of a chain is thrown away
    else a rest?   -> run it, 1 pulse after a typed line, 3 after a part of a chain
```

`AliasList.Set` turns `&` into `;` and no longer refuses either.

## Choices

- **A new typed line cancels the rest of a chain, as in legacy.** Options were: A, as legacy, a new line runs first and the
  rest is thrown away, so typing anything (flee) stops a chain; B, the rest goes ahead of the queue and always all runs, but
  can't be stopped; C, the rest goes to the end of the queue, which mixes the order. The owner: "A, as legacy".
- Lines that run during a wait ahead of the queue (look, say..., #168) don't cancel the chain: in legacy they would have
  waited, and only a line that runs in the chain's place takes it.
- **An alias that calls itself is refused**, unlike legacy. Options were: A, as legacy, `alias x say hi&x` repeats every
  0.3 s until the player types anything; B, refuse an alias one of whose parts starts with its own name. A lets a player spam
  a room while away. The owner chose B. It catches only the direct case: `x` calling `y` calling `x` still loops until the
  player types, as in legacy. The message is legacy's own for a recursive alias: "Recursive aliases are not allowed!"
- **The same pulses as legacy.** Legacy sets the wait to 1 pulse after a typed line and to 3 after a part of a chain
  (comm.c:411, 416), so the second command runs on the next pulse and only the later ones are 3 apart. The shape first said
  3 for all; the owner: "same pulses as legacy".

## Scenarios

The tests are in `ChainedCommandsTests` unless another class is named. They drive the pulse with `TestGame.Queue` and
`TestGame.Pulse`, as `TypedDuringWaitTests` does, and a round of a wait passes with `PlayerState.DecrementWaitState`.

1. **Several commands on one line.** `north;look;score` moves you, looks at the next pulse, and shows the score 3 pulses
   after that. `;;` counts as one, and a `;` at the
   end adds nothing.
   - Tests: `SeveralCommands_OnOneLine_TheSecondAtTheNextPulse_TheOthers3PulsesApart`,
     `SemicolonsInARow_CountAsOne_AndOneAtTheEnd_AddsNothing`
2. **`&` in an alias.** `alias kb kick guard&bash guard` answers "Ok - kb = kick guard;bash guard", and `alias` lists it with
   `;`. `kb` kicks, and the bash runs when the kick's wait is over. `%` still works: with `alias kb kick %&bash %`, `kb guard`
   does the same. "An alias can only hold one command for now." is gone.
   - Tests: `AnAlias_HoldsSeveralCommands_WithAmpersand_ShownAsSemicolon`,
     `AnAliasWithSeveralCommands_TakesWhatFollows_AtEachPercent`,
     `AliasCommandTests.WhatWeCantDo_IsRefused` (no longer refuses `&` and `;`)
3. **The rest waits like anything else.** In `bash guard;kick guard` the kick runs only when the bash's wait is over. The rest
   of a chain never runs during a wait, not even a `say` in it.
   - Tests: `TheRest_WaitsUntilTheWaitIsOver`,
     `TheRest_NeverRunsDuringAWait_NotEvenASay`
4. **Typing stops a chain, as in legacy.** After `kick guard;kick guard;kick guard`, a typed `flee` runs next and the kicks left
   are gone. A `say` typed during the wait runs at once (#168) and doesn't stop the chain.
   - Tests: `ATypedLine_RunsNext_AndThrowsTheRestAway`,
     `ASayTypedDuringTheWait_RunsAtOnce_AndDoesntStopTheChain`,
     `SeveralCommandsTypedDuringTheWait_WaitToo_AndThenTakeTheChainsPlace`
5. **Each part can be an alias.** With `alias mm cast 'magic missile'`, `mm guard;mm guard` casts twice. `alias x look;score`
   sets `x = look` and then runs `score`, as in legacy, since the alias line is cut too.
   - Tests: `EachPart_CanBeAnAlias`,
     `AnAliasLine_IsCutToo_SoTheAliasGetsTheFirstPart_AndTheRestRuns`
6. **Limits.** A rest over 79 characters: "***Multi-command-line too long or too complex."; the first part runs, the rest is dropped.
   An alias one of whose parts starts with its own name (`alias x say hi&x`) is refused: "Recursive aliases are not
   allowed!", and nothing is set.
   - Tests: `ARestOver79Characters_IsDropped_AndTheFirstPartRuns`,
     `ARestOf79Characters_Runs`,
     `AnAliasThatCallsItself_IsRefused`,
     `AnAliasThatDoesntCallItself_IsNotRefused`
7. **Leaving.** `quit` in a chain ends the session and nothing after it runs. A player who disconnects leaves the rest of
   their chain behind.
   - Tests: `QuitInAChain_EndsTheSession_AndNothingAfterItRuns`,
     `APlayerWhoDisconnects_LeavesTheRestOfTheirChainBehind`

What must stay the same: a line without `;` works as today; the 50-line queue, `DuringWait` and alias expansion as in #164 and
#168. Their tests keep what they expect, except `AliasCommandTests.WhatWeCantDo_IsRefused` for `&` and `;`.

- Tests: `ALineWithoutSemicolon_RunsAsToday`, and every test in `TypedDuringWaitTests` and `AliasCommandTests`, unchanged
  but for the two rows of `WhatWeCantDo_IsRefused`.

What players notice: they can chain commands on a line and put several in an alias, as in legacy.

## What changed

- `CommandRouter.HandleLineAsync` translates the alias, then cuts the line at the first `;`, skipping any more `;` right
  after it. The first part runs; the rest goes to the connection's `CommandChain`, in place of any rest there was, or, over
  79 characters, is dropped with legacy's message, sent before the first part runs. A rest of only spaces is no rest.
- `CommandRouter.Waits`: a line of several commands waits, even when it starts with a `say`, so it runs when the wait is
  over and its rest takes the chain's place, as a typed line does. Run at once, its rest would have thrown the chain away
  during the wait.
- `CommandChain` (new, on `ConnectionContext.Chain`) holds the rest (legacy `mult_input`) and counts the pulses from the
  line that ran last: 1 after a typed line, 3 after a part of the chain.
- `InputPulse`: a player who can act gets a newly typed line, which throws the rest of the chain away; else the rest, once
  its pulses have passed. It goes through `HandleLineAsync` again, so it can be an alias and is cut again. During a wait
  nothing of the chain runs, and the lines that run during a wait leave it alone. The pulse counts on during the wait, so
  the rest runs at the first pulse the player can act.
- `AliasList.Set` turns `&` into `;`, and refuses an alias that calls itself; `AliasList.Find` is new, so `alias` answers
  with the text as stored ("Ok - kb = kick guard;bash guard").
- `docs/roadmap.md` and `docs/plans/command-architecture.md` say `;` is done.

## Different on purpose

- **An alias that calls itself is refused** (the owner's choice above). Only a part after the first counts: the first part is
  translated once and never again, so it can't loop, and `alias say say %` (#164) still works. A part counts also when it
  is the name once `%` is gone (`alias x say hi&x%`, `alias x say hi&% x`), since `x` alone would loop.
- **A line of several commands typed during a wait waits as a whole**, even when its first command is a `say`. Legacy has
  nothing that runs during a wait; #168 lets single lines through, and a chain from one would have replaced the one waiting.
- **The pulses between parts and a wait don't add up.** Legacy has one counter for both, so the rest ran 1 or 3 pulses
  after a wait was over; here a wait is counted in combat rounds, and the rest runs at the first pulse after it, once its
  pulses have passed.

## Left for later

- Speedwalk (`3n2e`, legacy `process_speedwalk`, interpreter.c:700), repeating a command (`#3 kick`,
  `process_numeric_command`, interpreter.c:735) and the `verbatim` toggle that turns them and `;` off.
- `;` in mob scripts (mobact.c:35).
- Indirect alias loops (`x` → `y` → `x`).
- Pasting several lines keeps only the first (`TelnetSession.ReadLineAsync`), parked on its own.
- As in legacy, an alias is only found when a space or the end of the line follows its name: in `mm;mm guard` the first
  `mm` isn't translated, the second is.
