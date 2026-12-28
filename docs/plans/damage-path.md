# One damage path for all combat (#42)

Handover, updated Oct 14, 2026 after steps 0–7 and the two prerequisite cards (#61, #62). **#42 is complete** with
step 7's PR (which also closes #78). What's left is in "Left open" and the related cards; start a new card from there
rather than reopening this one.

## How we work (short version)

The details are in the project memory and AGENTS.md; the essentials:

- **Board:** every piece of work is a card (GitHub Projects). #42 is In progress. Side findings become new cards,
  not drive-by fixes.
- **Keep the user in the loop:** show the plan before coding, stop at real decision points (a question with a
  recommendation), short progress updates.
- **No Claude attribution** in commits, PRs, issues or replies (no `Co-Authored-By`, no "Generated with").
- **Never rewrite pushed history:** new commits, and merge `main` into a branch instead of rebasing.
- **Before opening a PR:** tests green, a mutation check on each new test (break the code, see the test fail),
  the server starts, and a `/code-review` run on the branch (findings fixed or explained in the PR).
- **Reviews:** Copilot is out of AI credits for the rest of October; CodeRabbit runs on a 14-day trial (ends about
  Oct 28; `.coderabbit.yaml` is on main) and re-reviews on every push; Codex (`chatgpt-codex-connector`) reviews when
  the user comments `@codex review` on a PR. When asked to check feedback, fetch every reviewer's *latest* round:
  review bodies (outside-diff findings), threads, and PR comments. For each finding, say
  whether it's valid and why, fix or explain, reply on GitHub, resolve the thread. The long-term choice is #68.
- **Legacy source:** `~/Dev/elitemud-index` (UTF-8 copy with cscope), e.g. `cd ~/Dev/elitemud-index && cscope -d -L -1 damage`.

## Why this card exists

Every damage source carried its own copy of legacy `damage()` (fight.c) and `die()`, and the copies had drifted:
players killed by skills or spells never died properly (#40), `kill`'s first hit had no death handling, dodge only
applied to player victims, and each source had its own alignment and death messages. Legacy shape: a source decides
hit or miss and how much, then calls `damage(ch, victim, dam, type)`, which owns everything after.

## Where it stands

`CombatDamage.Apply(attack, amount)` (Application/Combat) is the shared `damage()`; `HurtSelf` is for damage to
yourself. Kick, bash, backstab, damage spells, `kill`'s first hit and every hit of the combat tick use `Apply`; the
attacker can be a player or a mob.
It runs a fixed list of `IDamageStep`s (Combat/DamageSteps) over a `DamageContext`, in `CombatDamage.Steps`; a step
can stop the hit, and steps don't call each other. In order:

- `IgnoreCorpse`: a victim already dead is left alone (fight.c:787)
- `StartFighting` both ways (`CombatCalculator.SetFighting`; `ICombatant.Fighting` is a reference to the
  opponent, #62)
- `NotifyHurt`: `ICombatListener`s (`Hurt`, `Killed`); `MobMemory` (Application/Ai) remembers attackers and forgets
  the dead
- `CapDamage` (0–500), `LoseHitPoints` (with damage XP), `UpdatePosition`, `Fall` (a hit that knocks its victim down)
- `PositionMessages` (player victims: stunned, incapacitated, mortally wounded to them and the room; "That Really
  did HURT!" and BLEEDING each on its own), `Wimpy` (flees inside the hit; its lines, then a `VictimLooks` message),
  `StopFightingBelowStunned` (the stunned fight on)
- on death, `Kill` (fight ends, alignment silently, kill XP, death lines; nothing when you kill yourself), `DeathCry` (the
  room and next door hear it) then `PlayerDeath` (corpse, penalty, respawn at `CharacterStart.StartRoom`, saves on both sides) or `MobDeath` (corpse
  and removal, in the mob's own room)

Every combatant knows its room (`ICombatant.RoomId`; a mob's is kept by `WorldState`, `MobInstance.Nowhere` when out
of the world). Melee hits are rolled by `MeleeRoll` (Application/Combat; legacy `hit()` up to `damage()`): `Hits`
(to-hit, between players for now, #48) and `Damage` (strength from `StrengthApply`, legacy `str_app` with 18/xx,
plus damroll, weapon dice and effects, a mob's attack dice, or bare hands 0–2; then the position multiplier in the C
code's integer math, and at least 1), with every stat the effective one (base + spells + gear, #78). Backstab
multiplies that (the effect `weapon_damage`), after a roll of its own and then `Lands`, the roll of `Hits`; the tick
and `kill` go on to `CombatCalculator.DefendAgainstMelee` (dodge, parry; any victim). Then
`CombatDamage`. Messages are `SkillMessage`s (act templates), sent by `SkillMessageSender` from any actor,
player or mob, in its room.

The combat round (`CombatRound`, run by the tick): five passes, in which every fighter, player or mob, gets a chance at
one attack ([one round for everyone](../intents/58-one-round-for-everyone.md)); one `MeleeHit` for all of them, and for
the first hit of `kill`. Every swing
asks the attack rules, and a refusal ends the fight. An opponent who left ends it too. A fighter not in the fighting
position spends its turn getting there (a mob drawn into a fight, a bashed mob, a player sitting after a failed bash),
as legacy. `CombatTickTests` and `CombatRoundRuleTests` cover each path.

Around it: game state is changed one thing at a time under `GameStateGate` (#61, see AGENTS.md); output is queued
per session; fights end when a player flees, quits or disconnects; quit refuses during a fight; characters enter
the game standing.

## Left open

Not done in #42; the ones without a card are worth one each if wanted:
- **Mob wimpy** (legacy `MOB_WIMPY` flees when bleeding, fight.c:983): #76.
- **Autoassist in the tick:** done, helpers join from the round
  ([every fight starts with a blow](../intents/59-every-fight-starts-with-a-blow.md)): #77.
- **Sleep and berserk:** "You wake up a little groggy" and berserk's wimpy exemption need affects (#59).
- **Flee message order:** legacy shows the new room before "You flee head over heels." (do_simple_move looks
  first); the flee command and wimpy send the look last. #70 is about flee too.
- **Room of "Others" lines:** `SkillMessageSender` uses the actor's room when it sends, after the hit. Someone who
  kills themselves has already respawned at the temple, so the temple hears "is dead!  R.I.P.".
- **Rest of `hit()`:** the flame weapon's saving throw (always applies today), pugilism, ninjitsu and martial arts
  bare-handed, berserk, and the mob wait state. `BashCommandHandler` keeps its own copy of `str_app`'s bash column;
  it belongs in `StrengthApply`.
- **Duplication:** `SkillMessageSender` and the commands share `ActMessenger` since #79; shout and gossip still
  loop over the players themselves (#53). Players and mobs move through `WorldPopulation` since #79, so nothing
  takes the room's characters as a `Func` any more; the AI still passes a mob's room next to the mob
  (`ProcessMobTickAsync(mob, roomId, …)`), which `MobInstance.RoomId` makes unnecessary.

## Watch out for

- **Message wording and order** are legacy act messages; keep them. Kill XP lines come after "is dead!  R.I.P.",
  and the death cry after them.
- **Wimpy** happens inside the hit, so anything after `CombatDamage.Apply` must expect the victim gone.
- **`Killed` before `Died`:** the killer's share comes from the victim's XP before the penalty.
- **The gate:** the tick pass already holds `GameStateGate`; never wait for a save or the gate inside it.
- **`PlayerState.Id` is the saved character's ID** ([character ID](../intents/43-character-id.md)): what is stored by
  it, such as mob memory, still fits after a new login.
- **Helpers** join after a fighter's turn in the round (`Helpers`, legacy `autoassist` in `perform_violence`), and an
  aggressive mob's or a helper's first attack is a hit like any other: the victim can be dead or gone after it.
- **A victim's hit line** starts with a color code. act() gives the first letter after it a capital ("A rat hits you"),
  as in legacy (`perform_act`, comm.c:1719).

## Decisions

Oct 12:
1. **Dodge/parry: melee only, as in legacy** (fight.c:1523–1540, in `hit()` not `damage()`), and mobs with the
   skill dodge too. Skills and spells can't be dodged.
2. **No alignment message** (legacy `change_alignment` is silent). Rounding of the shift is #47.
3. **Legacy kill lines only:** room "$n is dead!  R.I.P.", victim "You are dead!  Sorry...". No "You have slain X!".

Oct 13–14:
4. **Mob memory is a listener**, not part of `CombatDamage`: `ICombatListener` / `MobMemory`.
5. **Serialize game state with one gate plus queued output** (#61, option C).
6. **The fight target is a direct reference** (#62).
7. **`StopFighting` stands up anyone conscious** (legacy `stop_fighting`), but never the stunned or dying.
8. **Quit refuses while you have an opponent**, also when knocked down (stricter than legacy's position check).

Oct 14 (step 6; options compared in the "Combat Tick Options" page, claude.ai/artifact/7E4SAZZ2r3vSz54eFhdqrq):
9. **Wimpy flees inside the hit.** The wimpy step flees right away through `FleeHandler` and adds its lines plus an
   ordered "show the room" marker to the outcome's messages; `SkillMessageSender` shows the look at the marker. Every
   source gets wimpy in the right order with no executor changes. Wimpy also gets legacy's "panics" room line.
10. **No mob counterattack.** The tick's counterattack after each player attack (level + 1d4) goes; a mob hits once a
    round on its own turn, as in legacy `perform_violence`. Mob multi-attack stays with #33.
11. **Every melee victim goes through `DefendAgainstMelee`; to-hit rolls stay with #48.** One call for players and mobs,
    as in legacy `hit()`, instead of a player-only branch that #48 would remove again. Step 7 rewrites the damage
    roll, not the defense, so this isn't redone. **Note:** in play this changes almost nothing yet. Mobs have no
    skills (`MobInstance.GetProficiency` returns 0 for every skill; #72), so no mob dodges or parries
    until that's done; the only visible change is the position multiplier on a mob that's sitting, sleeping or
    stunned. Players still never miss mobs and mobs never miss players until #48.
12. **At least two PRs:** 6a restructures with no behavior change (tick tests, `ICombatant` attacker, pipeline split);
    6b changes behavior (position messages, wimpy, stop fighting below stunned, the tick moved over, removals).
13. **Fighters get into position as legacy** (#75 review): a mob drawn into a fight, or knocked down, spends its turn
    getting into the fighting position; a player sitting in a fight gets up instead of their first attack.

Oct 14 (step 7, with #78):
14. **Legacy's integer multiplier:** `(3 + POS_FIGHTING - pos) / 3` as the C code computes it, so sitting and resting
    ×1, sleeping and below ×2 (its comments say ×1.33, ×1.66 and so on).
15. **A melee hit that lands does at least 1** (legacy `MAX(1, dam)`).
16. **Strength from legacy's `str_app`**, 18/xx included, for players and mobs alike.

## Done

- #50: steps 0–2 (characterization tests, `CombatDamage` with mob death, kick, bash, backstab).
- #52: step 3 (damage spells), `SkillMessageSender` on `ActMessageExtensions`, `TestConnection`.
- #54: step 4 (player death; closes #40), `CharacterStart.StartRoom`.
- #60: step 5 (`kill`'s first hit), `ResolveAttack`, `ICombatListener` / `MobMemory`, dead-victim guard.
- #63: game state gate and queued telnet output (closes #61).
- #65: fight target as a reference (closes #62), fights end on leaving, quit refuses mid-fight, enter standing.
- #73: step 6a (tick characterization tests, mob attackers, `CombatDamage` as damage steps).
- #75: step 6b (mobs know their room, the sender for any actor, position/wimpy/stop steps, mob melee defense, the
  tick on the shared path, getting into position).
- Step 7 (this branch, closes #78): `MeleeRoll` with effective stats, `StrengthApply`, the integer multiplier.

## Related cards

- Combat behavior: #47 alignment rounding, #48 no to-hit roll between players and mobs, #72 mobs have no skills,
  #74 mob switching, #76 mob wimpy, #77 autoassist, #51 player victims miss
  skill victim lines, #55 player killing rules, #70 flee escape skill and death traps.
- Architecture: #59 affects design, #31 spells as composed effects, #71 skills as composed building blocks (design
  #31 and #71 together, after this card), #53 one broadcast helper; from an outside review: #79
  players' rooms in the world, #80 one place for effective stats, #81 shared character parts, #82 split
  `WorldState`, #83 commands decide in Application.
- Server: #64 shutdown notices, #69 quit and link loss as legacy.
- Tooling: #68 how PRs get reviewed after the CodeRabbit trial.
- Earlier: #25 race starting points, #27 practices, #46 case-insensitive names, #33/#34 multi-attack and zone mob
  stats, #35 rules reload, #37 value types, #28 content editor, #30 live world reload.
- Admin commands need `elitemud.config.json` (gitignored) listing the account names exactly.
