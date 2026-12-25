# Runa's cure gets Thor back on his feet

## Why

Thor lay incapacitated at -4 HP after a fight with a troll. Runa cast cure light and he had 5 HP, but he
couldn't get up: `stand` told him he couldn't in his current state, and he no longer recovered by
himself, because the game still saw him as dying. Only the next hit would get him up. Now a cure that is
enough has him standing at once. It comes before the job where dying becomes a countdown to death as in
legacy, since a cure that doesn't stop the countdown is no rescue.

## Shape

**Thor knows himself when he can get up.** Whoever restores hit points only says how many, with
`ICombatant.RestoreHitPoints(amount, maximum)`. It does two things:

1. Adds the hit points, up to the maximum. It never takes any away, so 110 of 100 stays 110.
2. If a player is stunned or worse, their position follows the hit points they have now. It never gets
   worse.

| Hit points after | A player who was stunned or worse |
|---|---|
| 1 or more | Standing |
| 0 to -2 | Stunned |
| -3 to -5 | Incapacitated |
| -6 to -10 | Mortally wounded |

Anyone sleeping, resting, sitting, fighting or standing keeps their position. A mob gets the hit points
and keeps its position, since mobs are alive or dead and never dying.

- `HealHandler` and `RegenerationService` use it, and neither mentions position when it restores.
- Damage keeps its own path, `CombatCalculator.UpdatePosition`. The limits are written once, in
  `HitPointRules`, which both use.
- It knows nothing about spells, combat rules or messages. It answers how much was restored and whether
  they got up, and the one who called it tells them.

**Whoever gets up is told,** the same way after a cure and after a game hour. The words are in
`RegainConsciousness`:

| Who | Reads |
|---|---|
| Thor | "You regain consciousness." |
| Everyone else in the room, Runa too | "Thor regains consciousness." |

After a cure it comes after the cure's own messages. It is only shown when someone goes from stunned or
worse to standing, never on the way from dying to stunned.

## Choices

- **The character keeps hit points and position in step.** The other way was legacy's, where everyone
  who heals also remembers to call `update_pos` (`magic.c:464`, `act.other.c:283`). The owner chose this
  one. First aid and potions then get it right without knowing about it.
- **Not `UpdatePosition` as it is.** It stands up anyone sitting or sleeping, which is meant for someone
  being hit. A cure would wake a sleeping Thor. Legacy's own `update_pos` leaves them alone
  (`fight.c:159`).
- **Only restoring, not every change of hit points.** Dying, levelling up, loading a character and the
  damage from bashing a door stay as they are, which keeps the job small.
- **On the character, not on hit points alone.** The sketch in #81 has hit points in `Vitals` and
  position in `CombatState`. This rule needs both, so it belongs to the character that owns them.
- **Thor and the room are told when he gets up.** Legacy says nothing. After a cure its own message would
  do, but someone who comes round by himself would get no sign of it. The owner chose "You regain
  consciousness.", which fits what a stunned player has already read: "You're stunned, but will probably
  regain consciousness again." The room's line was suggested to match, and the owner sent the job with it.

## Tests

`RegainConsciousnessTests`: the rescue (1), a cure that isn't enough (2), coming round by himself, or not
(3), asleep and seated (4), in a real combat round (5), and what stays the same (6), with the table at its
limits.

## Not this time

The countdown to death, and dying when you type `quit` (the next job). Logging in with 0 HP or less, and
`recall` while dying (also there). First aid. Which commands a dying player can use (#124). Moving fight
state out of `CombatCalculator` (#95).
