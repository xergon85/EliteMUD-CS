# Every fight starts with a blow, and friends join from the round

## Why

Thor types `kill orc` and gives a blow. An aggressive orc that attacks him, or a wolf that comes to help it, gave none, and
Thor read nothing: he was suddenly in a fight. In legacy all three are the same blow (`hit()`).

Helpers also came only when a player typed `kill`, and not for `kick`, `bash`, `backstab` or a spell, or when the orc had
attacked Thor (#77).

## Shape

**One way to start a fight.** `kill`, an aggressive mob, a mob that remembers and a helper all make one attack
(`TriggerOrBlow`): a trigger if one succeeds, otherwise an ordinary blow. `AttackStarter` starts it if the rules allow it,
and shows what came of it. (They were called `AttackTurn` and `Attacks`, which were too alike.)

**Friends join from the round** (`CombatRound`):

```
pass 1    the orc gets into position          calls nobody
          Thor's turn                         a player has nobody yet
pass 2    the orc's turn, attack or not       after it the wolf joins, with a blow at Thor
pass 3    the wolf gets into position         calls nobody
pass 4    the wolf's turn, attack or not      after it, the wolf's own friends
```

`MeleeAttackExecutor` was a blow, a wait, a call for helpers and a line of text in one place. It is gone, and each has its own:

| What | Where |
|---|---|
| The blow | `TriggerOrBlow`, as in the round |
| The wait | `KillCommand` |
| Who helps whom | `Helpers` |
| "You attack an orc!" | nowhere |

Legacy's rules are in `do_hit` (act.offensive.c:125-177), `mobile_activity` (mobact.c:218-262), `autoassist`
(fight.c:1566-1600) and `perform_violence` (fight.c:1725).

## Choices

- **As in legacy, unless it would cost a lot in architecture or comes from a side effect there.**
- **Helpers join from the round,** so it doesn't matter how the fight started. `kill` calls nobody.
- **Who helps:** a mob with `Helper` in the same room that isn't fighting or waiting, and whose alignment is within 750 of its
  friend's. It attacks its friend's opponent, player or mob. It is asked anew before each helper. Someone asleep comes, as in
  legacy, and someone stunned doesn't.
- **Friends come when the fighter could have acted.** One who is senseless, gets up or gets into position calls nobody. One
  whose pass gave no attack does.
- **The round doesn't ask who is a mob.** It asks `Helpers` about every body.
- **The one attacked keeps their opponent.** Before, an aggressive mob became the opponent of someone in another fight.
- **A mob starts a fight standing,** and spends its first pass getting into position.
- **"You attack an orc!" goes away,** for all three who read it. The blow says it.
- **A mob that remembers says so before it hits:** "'Hey!  You're the fiend that attacked me!!!', exclaims an orc."
- **Only `kill` costs a wait.**
- **One attack a turn.** A mob that is aggressive and remembers Thor attacks him once, and says nothing.

## Scenarios

1. **`kill orc`:** a blow, or a trigger, and he waits a round. He reads nothing before the blow. "You do the best you can!",
   "You can't attack while sitting down!", the panting and the rules' refusals are as before.
2. **An aggressive orc sees Thor.** He gets a blow at once, and he and the room read it. In the next round he goes first and
   the orc gets into position. The orc doesn't wait.
3. **The first blow triggers.** With `"bash": 100` the orc bashes him instead, and he loses passes as after any bash.
4. **The first blow ends it.** A wimpy player flees and sees the new room. One who dies does so as in any fight. Nobody is left
   fighting someone who isn't there.
5. **Asleep:** the blow always hits and does double damage, and she is on her feet after it.
6. **Already fighting:** a troll attacks Thor, who fights an orc. It gives its blow, and he goes on fighting the orc. If he was
   knocked down he stays down.
7. **A mob that remembers Thor** says its line to the room and hits. In a lawful room it says and does nothing. If it is
   aggressive too, there is one fight and one blow.
8. **A helper joins:** the table above.
9. **The same** with `kick`, `bash`, `backstab` and a spell that does damage, and when the orc attacked Thor.
10. **Who doesn't join:** a mob without the flag, in a fight, waiting, more than 750 away in alignment or in another room, and
    anyone in a lawful room. Nobody reads anything.
11. **Several helpers** join one at a time. If the first one's blow kills Thor, the others stay out.
12. **Friends of friends:** a wolf that has joined calls its own friends after its turn, by its own alignment.
13. **Against a mob:** an orc fights a goblin, and the wolf helps the orc.
14. **Out of movement:** whoever is too winded to attack starts no fight. Mobs have no movement yet, so today it only happens to
    players. A mob goes through the same `TriggerOrBlow` and gets the rule when it gets movement.
15. **One that fails** with an exception is logged, and the others' turns go on. A helper that fails is logged by its own name,
    and the next helper is asked, if their friend still has an opponent.

## Tests

- `FirstAttackTests`: scenarios 2, 4, 6 and 7.
- `HelpersTests`: scenarios 8 to 13 and 15.
- `BashKeepsYouDownTests`: scenarios 3 and 5.
- `KillCommandTests`: scenario 1, and that `kill` calls nobody.
- `MobAiServiceTests`: whom a mob attacks.
- `MobTriggerOrBlowTests` is the former `MobAttackTurnTests`, renamed with the class. Its expectations are the same.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `KillCommandTests`, `DamagePathTests`, `DamageTypeMessageTests` | "You attack an orc!" and its two other forms are gone, so the blow is the first line |
| `KillCommandTests` | `Kill_AGuard_BringsInTheHelpers_UnlessItDied` is now `Kill_AGuard_BringsInNoHelperItself`: they come from the round |
| `SkillAvailabilityTests` | The line it looks for is the blow's, "hit a guard", and not "attack a guard" |
| `BashKeepsYouDownTests` | An aggressive mob's first blow lands in the tick it attacks: 12 hit points, 24 asleep. In the next round it gets into position. When the first blow is a bash, Runa is down before that round |
| `MobAiServiceTests`, `Aggressive_AttacksPlayerInRoom` | The mob is standing afterwards, not in the fighting position |
| `MobAiServiceTests`, `Aggressive_GetsAConsciousPlayerUp` | The rows for the stunned and the dying are gone. They had 100 hit points, and a blow now puts someone where their hit points say. `FightingTests` has the rule |
| `MobAiServiceTests`, `Aggressive_APlayerInAnotherFight_GetsNobodyUp` | The player keeps their opponent (scenario 6), and someone standing stays standing |
| `MobAiServiceTests`, `Helper_*` | Moved to `HelpersTests` with the rules |
| `IdleCharactersTests` | Thor keeps his first opponent when a second mob joins (scenario 6) |

## Not this time

Group help, and charmed followers. Changing target (#74). How often mobs act, and whom an aggressive mob chooses. Making kick,
bash and backstab from files.
