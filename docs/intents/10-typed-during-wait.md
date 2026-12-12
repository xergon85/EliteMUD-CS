# What is typed during a wait runs when the wait is over, as in legacy

## Why

> "Legacy queues input and runs it when the lag ends, so today the player has to retype it." (#153)

> "Nothing is refused: what you type during the lag runs when the lag is over, in order." (#117)

While a character waits (after bash, say), the router answers "You must wait before you can do that." and drops the line. A
hidden list of commands (score, tell…) skips the wait, as a workaround.

## Shape

```
session loop:  read line → the connection's input queue          (never runs a command itself)
input pulse:   every 100 ms, under the gate, for each connection:
                 a line whose command doesn't wait → runs now, ahead of the queue
                 else, if the wait is over → run the next queued line, one per pulse
                 (quit ends the session; the unknown-command reply is sent from here)
```

A command says on its own definition that it doesn't wait: `[Command("say", DuringWait = true)]`, later a flag on its row in
the command table (#102). The router's hidden list and "You must wait before you can do that." go.

## Choices

- **Some commands don't wait, unlike legacy.** The hidden list was meant for this; the way it was done is the problem. The owner:
  "i want to allow users do do informational/chat things even if they are stun-locked or something. The way it was implemented
  is obviously bad, but that was the intention." So a command says it on its own definition, not in a list in the router.
- **Where queued lines run:** A, a small input pulse (100 ms) that takes one line per connection, as #119 step 4 and
  `command-architecture.md:290` already say. Not B, a queue run by each session loop, which #119 would rewrite; not C, #119's game
  loop first, which is two jobs before players notice anything. The owner chose A.
- **At most 50 queued lines.** Lines past that are dropped and the player is told. Legacy has no limit on queued lines, only
  512 bytes of raw input, so one flooding client could fill the memory; closing the connection on overflow is harsh on a player
  who pastes too much. The owner chose the limit with a message.
- **Waits add up, as in legacy** (`WAIT_STATE` does `wait +=`, utils.h:396). Ours replaced the wait (`WorldModels.cs:421`), so
  a bash could shorten the wait from a kick. Fixed here because the queue is what makes the length of a wait matter. The owner
  chose to fix it in this job.
- `;` on one line and `&` in an alias are the next job, not this one. The owner: "the alias part can be next job."

## Scenarios

The tests are in `TypedDuringWaitTests` unless another class is named. They drive the pulse directly: `TestGame.Queue` types a
line, `TestGame.Pulse` runs one pulse, and a round of the wait passes with `PlayerState.DecrementWaitState`, as the combat round
does.

1. **What is typed during a wait runs when it is over, in order.** After `bash`, the player types `north` and `south`. Nothing
   happens during the wait and "You must wait" is never sent; when the wait runs out, `north` runs, and `south` at the next
   pulse.
   - Tests: `WhatIsTypedDuringAWait_RunsWhenItIsOver_InOrder`,
     `AliasCommandTests.AnAlias_WaitsAsTheCommandDoes`
2. **One line per pulse, and a new wait holds the rest.** Queued `kick` and `north`: the kick runs when the wait is over, gives a
   new wait, and `north` waits for that one to run out too.
   - Tests: `OneLinePerPulse_AndANewWaitHoldsTheRest`
3. **Looking and talking don't wait, and go ahead of the queue.** After `bash`, with `kick` queued, `say help!` and `score` run at
   the next pulse; `kick` still runs after the wait. An alias for `say` doesn't wait either.
   - Tests: `LookingAndTalking_DontWait_AndGoAheadOfTheQueue`,
     `AnAliasForSay_DoesntWaitEither`,
     `InformationCommandTests.TheyWorkDuringWaitState`,
     `SpellsAndSkillsCommandTests.ItWorks_InAFight_Asleep_AndDuringAWait`
4. **The command says it, not a list.** The commands that don't wait are look, examine, consider, score, stat, inventory,
   equipment, affects, skills, spells, who, say, tell, reply, gossip, shout and emote, each marked `DuringWait = true` on its
   `[Command]`. A test lists them, so adding one shows in a pull request; a new command waits unless it says otherwise. The list
   in `CommandRouter` is gone.
   - Tests: `ExactlyTheseCommands_DontWait`
5. **At most 50 lines wait.** The 51st line typed during a wait is dropped, and the player is told: "You have typed too much;
   that line was dropped." The first 50 still run.
   - Tests: `AtMost50Lines_Wait_AndThe51stIsDropped`
6. **quit and leaving.** A queued `quit` runs when the wait is over and ends the session as today. A player who disconnects
   with lines queued just leaves: the lines are gone, nothing runs for a character no longer in the game.
   - Tests: `AQueuedQuit_RunsWhenTheWaitIsOver_AndEndsTheSession`,
     `APlayerWhoLeaves_LeavesTheirLinesBehind`,
     `ADisconnectedPlayer_RunsNothingTheyQueued_WhileTheyLeave`
7. **Waits add up.** Kicked into a 3-round wait and then given 1 more: the wait is 4 rounds.
   - Tests: `Waits_AddUp`

What must stay the same: without a wait every command works as today, at most 100 ms later; pressing Enter still gives what it
gives today; the `look` on entering the game still runs at once; aliases are translated as today (#164); the combat tick, saves
and entering and leaving still take `GameStateGate`, and so does the pulse.

- Tests: `WithoutAWait_ALineRunsAtTheNextPulse`, and every test that types through `TestGame.Type`, which now queues the line
  and runs the player's part of a pulse.

What players notice: nothing they type is lost or refused any more; during a wait, look and talk work at once and the rest runs
when it is over.

## What changed

- The session loop in `TelnetServer` only reads: each line goes to `ConnectionContext.Typed`, which queues it in the
  connection's `TypedLines`, or drops it with the message when 50 already wait.
- `InputPulse` runs every 100 ms under `GameStateGate`, next to the game tick, started from `Program` like it. For each
  connection: while the player waits, every queued line whose command doesn't wait runs, in the order typed, and the rest stays;
  otherwise the first queued line runs. It sends the unknown-command reply, and on `quit` it ends the connection
  (`ConnectionContext.End`), which stops the session's reading and keeps anything still queued from running. A session
  that stops reading for any other reason (disconnect, error, shutdown) ends the connection too, before it waits for the gate
  to leave, so a pulse in between runs nothing; the pulse checks before each line. A command that
  throws ends the session, as it did when the session ran it.
- `CommandRouter.Waits` says whether a typed line waits: it translates the player's aliases and looks at the command's
  `DuringWait`. The router no longer knows about waits otherwise.
- `CommandAttribute.DuringWait`, set on the 17 commands of scenario 4.
- `PlayerState.Wait` adds to the wait.
- `TestGame.Type` queues the line and runs the player's part of a pulse; `TestGame.Queue`, `TestGame.Pulse` and
  `TestGame.Leave` are new. `AnAlias_WaitsAsTheCommandDoes` now shows the alias running when the wait is over.
- `docs/plans/command-architecture.md`: `DuringWait` among the planned `CommandFlags`, and the wait state paragraph describes
  the input pulse. The roadmap's polish note on the wait-state message is gone.

## Different on purpose

- **Commands marked `DuringWait` run during a wait**, ahead of what waits. In legacy everything typed waits. Only while the
  player waits: without a wait, lines run one per pulse in the order typed, so a `say` typed after `north` is still heard in the
  new room.
- **At most 50 lines wait**; the 51st is dropped with "You have typed too much; that line was dropped." Legacy has no limit on
  lines.
- `time`, `weather` and `help` were on the old list, but none of them exists yet; when they come, they say for themselves.

## Left for later

- `;` for several commands on a line and `&` in an alias: the next job.
- The game loop on a pulse clock (#119 steps 1 to 3); `InputPulse` is the first piece it can absorb.
- A wait counted in pulses instead of 2-second rounds.
- Mobs waiting before they act (`MobAiService.cs:140`).
- Removing `GameStateGate` (#143).
- `rescue` and `track` set the wait instead of adding to it (`RescueSkillExecutor.cs:102`, `TrackSkillExecutor.cs:85`); legacy
  adds for them too.
