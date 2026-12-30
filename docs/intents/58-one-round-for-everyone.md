# The round is the same for everyone, and mobs attack several times in it

## Why

Thor is level 50 and gives up to five blows in a round. The orc he fought was also level 50, knew second, third and fourth
attack from its class, and gave one. In legacy they follow the same rule, and a level 50 mob attacks 2.8 times a round on
average (#72). Thor also gave all his blows before the orc gave any.

Now a round is five passes. In each, everyone in a fight gets a chance at one attack, by the same rule for players and mobs.

## Shape

```
waiting counts down, for everyone
          whoever joined the fight last goes first
pass 1    the orc, Thor                       everyone gets this attack
pass 2    the orc, Thor                       by chance: second attack
pass 3    ...                                 by chance: third attack
pass 4    ...                                 by chance: fourth attack
pass 5    ...                                 by chance: dual wield, with a weapon in the off hand
```

**Whoever strikes first gives up going first.** Thor types `kill orc` and gets a blow at once. He joined the fight first and
the orc after him, so in every pass the orc comes before Thor.

**One turn, the same for every body** (`CombatRound`):

1. **No opponent here any more:** the fight is over for them.
2. **Knocked senseless by someone:** the pass is lost, silently, and one is taken off the count.
3. **Not in the fighting position:** they get into it, and it costs them this pass, whether or not it would have given them
   an attack. If they were down, everyone reads that they scramble up. The stunned, and worse, stay down.
4. **The pass gives an attack** (`AttackPass`) if a roll of 1 to its difficulty (120, 140, 160, 160) is below their skill.
   The first is always given.
5. **An attack is what it was** (`AttackTurn`): too winded, a trigger, or a blow.

Each body has an `InFight`: its opponent, when it joined, and the passes it has yet to lose. There is no list of fighters.

Legacy's rules are in `perform_violence` (fight.c:1665-1728), `set_fighting` (fight.c:222), `damage` (fight.c:802-823), `hit`
for the off hand (fight.c:1242) and `WAIT_STATE` (utils.h:396).

## Choices

- **As in legacy, unless it would cost a lot in architecture or comes from a side effect there,** said the owner.
- **The blows are interleaved,** chosen by the owner, as in `perform_violence`.
- **Whoever is bashed loses two passes, players and mobs alike,** chosen by the owner. In the first they are senseless, and
  in the second they get up. In legacy that is what a bash cost a mob, and it is what made bash worth using: a level 50 mob
  goes from 2.8 attacks in the round to 1.0. A legacy player lost only the second. One rule for everyone was worth more
  than that difference, and few mobs bash.

  | The bash | The passes Runa loses |
  |---|---|
  | Typed by Thor between two rounds | 1 and 2 |
  | By the guard in pass 1, before her turn | 1 and 2 |
  | By the guard in pass 1, after her turn | 2 and 3 |
  | By the guard in pass 5, before her turn | 5, and 1 in the next round |

- **Whoever falls by their own failed bash loses one pass:** they only have to get up.
- **Mobs get their attacks from the skills they already know.** Nothing new in the zone files.
- **The fifth attack takes a weapon in the off hand,** as in legacy. Before, anything held would do, such as a torch, and
  then the wielded weapon struck again.
- **Whoever joined the fight last goes first in each pass,** chosen by the owner, as in legacy: "you give up going first, by
  doing the first attack". Changing opponent keeps your place, and leaving the fight loses it. Whoever joins during a pass
  has their first turn in the next.
- **A body knows when it joined, and there is no list of fighters.** A list would have to be kept right by everything that
  starts or stops a fight, while the moment someone goes from no opponent to one is in one place, the `Fighting` property.
- **Two kinds of waiting, kept apart.** What you did yourself costs waiting, in rounds, and holds back skills but never a
  blow (`Waiting`). What someone did to you costs passes (`LosePasses`). Bash gives one. Tail lash and pounce can use it
  later. A bashed player's commands are still held back for a round. The passes are gone when the fight ends.
- **Anyone conscious gets up, whatever they were doing.** Legacy lets a player get up from sitting only, and a mob from
  anything. A player can't rest or sleep in a fight (#57), so one rule says the same, and the round never asks who is a mob.
- **Someone standing in a fight gets into position first, a player too.** It happens to a player who was stunned and is
  cured. Before, he hit at once.
- **Mob against mob is no exception any more.** Whoever has an opponent attacks it.
- **A mob gains experience from another mob as from a player,** confirmed by the owner while this was built: for the damage
  it deals and for the kill, silently, as in legacy (fight.c:894 and 1039-1045). An early draft said that nobody gets
  experience for it. What it means is that no player does. The experience code is unchanged.
  **No longer so (2026-12-30):** mobs gain no experience, since it made a mob that hurt you worth more when you killed it.

## Scenarios

1. **Interleaved.** Thor and an orc have all their attacks, and Thor started the fight. In the second round the room reads
   orc, Thor, orc, Thor, five times. In the first the orc has no attack in pass 1: it was standing, and uses it to get into
   the fighting position, silently. If the orc started it, Thor comes first in each pass.
2. **The same rule.** With the same skill and the same rolls, both get an extra attack or neither does.
3. **Dead before its next blow.** Thor kills the orc in pass 2. It gives no more, and nobody attacks a corpse. The other way
   round the same goes for Thor.
4. **Someone else's turn.** Thor kills the orc in pass 2 and a troll is still fighting him. The troll attacks on in the same
   round, and its hit makes it Thor's opponent.
5. **The off hand.** With a sword there, both can get a fifth attack, and it is that sword that strikes. With a torch, or
   nothing, neither gets it, and nothing is rolled.
6. **Bashed between rounds.** Pass 1 goes by, in pass 2 they scramble up, and from pass 3 they attack as usual, by chance.
   Bashed again before they are up, they lose one pass more.
7. **Bashed in a pass:** the table above.
8. **A guard that fails its bash** in pass 1 sits. In pass 2 it scrambles up, and in pass 3 it can attack.
   **The fight ends.** When someone attacks a bashed orc later, it loses no pass for the old bash.
9. **Triggers at each attack.** With `"kick": 100` and all its attacks, a mob kicks in pass 1 and gives blows in the rest,
   since it waits. A skill that costs nothing is used in every pass. With `"bash": 50` and rolls that fail and then succeed,
   it bashes in pass 2.
10. **Waiting is counted once a round:** a bash in round 1 allows the next in round 3.
11. **Wimpy in the middle.** Runa flees in pass 2. She gives no more blows, gets none, and isn't followed.
12. **The order.** Thor attacks the orc, and then Runa does: Runa, the orc, Thor. Thor changes opponent and keeps his place.
    He leaves the fight and attacks again: now he is the newest. A rescue is a new fight for the rescuer and the mob.
13. **Mob against mob.** Both attack. One that dies leaves its corpse. The mob that killed it gains experience, silently, and
    no player gets any for it.
14. **One turn that fails** with an exception is logged, and everyone else's goes on.
15. **The real classes.** At level 50 each knows its attacks as legacy's table says, and attacks as often as they say.

## Tests

- `CombatRoundPassTests`: scenarios 1 to 13 and 15.
- `FightingTests`: when a body joined, and the passes it loses, for a player and a mob.
- `CombatTickTests`: a player killed before their turn, and scenario 14.
- `BashKeepsYouDownTests`: a bash as Runa reads it, in a round and between two.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `CombatTickTests`, `CombatRoundRuleTests` | The order of the lines, or of who joins: players no longer always come first |
| `BashKeepsYouDownTests`, `MobTriggerTests` | Runa gets up in the round she is bashed in. Bashed between rounds she also loses the pass of her second attack |
| `RegainConsciousnessTests` | A cured player spends a pass getting into position |
| `MobDefenseTests` | A level 100 warrior gives up to four blows, and one only when its rolls fail |
| `MobFight` and what uses it | Players in those tests rested so as not to hit back. Resting players get up now, so they are winded instead |

## Not this time

Which skills change the blow (pugilism, martial arts, critical hit). Disarm and circle. The extra attacks' chances from
their files (#33). Helpers that join in each round (#77). Changing target (#74). The first blow of an aggressive mob. Mobs
casting.
