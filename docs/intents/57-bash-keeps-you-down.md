# Whoever is bashed is down until their next attack

> Later changed by [one round for everyone](58-one-round-for-everyone.md): whoever is bashed loses two passes of the round,
> one senseless and one getting up, and can be on their feet again in the same round.
>
> Later changed by [every fight starts with a blow](59-every-fight-starts-with-a-blow.md): an aggressive mob's first blow
> comes at once, so in scenario 7 Runa is on her feet after it, and down after a bash. A mob that attacks someone who already
> fights doesn't become their opponent.

## Why

An elite guard bashes Runa, and she reads that she was bashed. But she is on her feet again at once, and in the next round
she attacks as if nothing had happened. An orc that Thor bashes does stay down and loses its attack. So a bash costs a mob an
attack and a player nothing but a moment's wait for what they type (#49). It matters more now that mobs bash by themselves
(#216), and more still when they attack several times a round (#72).

The cause is one rule: a conscious player who is hurt gets up. The bash puts Runa on the ground, and its own 10 damage gets
her up.

## Shape

**Damage never gets a conscious player up.** It only moves someone whose hit points no longer let them be where they are, as
legacy's `update_pos` does:

| The player, after the damage | Before | Now |
|---|---|---|
| Fighting or standing | stays | stays |
| Sitting, resting or sleeping | **gets up** | **stays** |
| Stunned or worse, with hit points above 0 again | gets up | gets up |
| 0 hit points or below | stunned, or worse | stunned, or worse |

Two other rules get people up in a fight:
- **A fight starts:** a player who is attacked and wasn't fighting gets up, whether they sat, rested or slept
  (`CombatCalculator.SetFighting`). A mob that starts the fight by itself does it the same way now. The stunned and the dying
  stay down.
- **It is their turn:** as before. Someone who sits gets up instead of their first attack, and everyone reads it. Their extra
  attacks still roll.

**A bash keeps you down, also when it starts the fight:**

```
the fight starts, if there wasn't one     Runa gets up, if she sat or slept
the damage                                she stays as she is, or is stunned or worse
the bash puts her on the ground           unless the damage already has
wimpy                                     she can't flee from there
the next round                            "You regain your senses and scramble to your feet."
                                          instead of her first attack
```

The fall is a step of the damage (`Fall`), and the skill says which position its victim falls to. Nothing in it names bash.
It comes after the damage, so that a skill that stuns can use it too: the damage gets someone stunned with hit points left up
again.

**Whoever is down can't flee.** The `flee` command already refused. `wimpy` gets the same answer, from the same place
(`FleeCommand.WhyNot`).

Legacy's rules are in `update_pos` (fight.c:159-187), `set_fighting` (fight.c:222), `perform_violence` (fight.c:1701-1706),
`do_bash` (act.offensive.c:572-582), wimpy (fight.c:987-992) and `do_flee` (act.offensive.c:388).

## Choices

- **Change what damage does, and add no exception for bash.** The rule was added so that players wouldn't be stuck sitting in
  a fight. The two rules above take care of that.
- **A bash that starts the fight keeps a player down too,** chosen by the owner. In legacy it doesn't: the player falls, and
  `set_fighting` gets them up inside the same bash, although everyone reads that they were bashed. A mob stays down there. One
  rule for all is simpler. The cost is that opening with a bash is a little stronger between players than in legacy.
- **`wimpy` fails for someone on the ground, as in legacy.** Without it, Runa would flee from the ground by the damage of the
  very bash that put her there.
- **The extra attacks still roll in the round she gets up,** as before and as in legacy: only one pass of the round is lost.
- **A mob that attacks someone who already fights becomes their opponent, as before.** They keep their position, so someone
  knocked down in the other fight stays down.

## Scenarios

1. **The guard bashes Runa** in a fight. She is sitting afterwards. In the next round she reads "You regain your senses and
   scramble to your feet.", the room reads "Runa scrambles to her feet!", and she doesn't give her first attack. In the round
   after that she attacks as usual.
2. **The bash starts the fight.** Thor bashes Runa, who isn't fighting, where players may fight each other. The same happens
   to her. It is the same if she was sitting, resting or asleep before it.
3. **The extra attacks.** Runa has a second attack that succeeds. In the round she gets up, she gives that one and not the
   first.
4. **Hurt while she is down.** After the bash another mob hits her in the same round. She is still sitting, and gets up once,
   in the next round.
5. **Wimpy.** The bash takes Runa below her wimpy level. She reads "You wimp out, and attempt to flee!" and then "You are in
   pretty bad shape, unable to flee!", stays in the room and loses no experience. The room reads nothing of it. The same goes
   for a hit while she is down. On her feet again, she flees from the next hit as before.
6. **Attacked by an ordinary hit** while she sits, rests or sleeps and isn't fighting: she gets up at once and fights in the
   next round, as before. The same goes for a kick and for a spell that does damage.
7. **An aggressive mob** finds Runa asleep, resting or sitting, and starts a fight. She is on her feet before its first blow,
   also if that blow misses or is a bash, and fights back in the next round.
8. **Thor's failed bash.** He sits. A hit doesn't get him up. In the next round he scrambles up instead of his first attack.
9. **The bash that nearly kills.** With 5 hit points left, the bash stuns or worse, as before, and with fewer it can kill. She
   is not sitting then, and the messages are the same as before.
10. **The fight ends while she is down.** The guard dies or leaves. She stands up, as before.
11. **What she types.** `kick` typed right after the bash waits, and is done when she is on her feet: she is never told to get
    on her feet first.
12. **Mobs are as before.** An orc that Thor bashes stays down until its turn, whether the bash started the fight or not.

## Tests

- `BashKeepsYouDownTests`: scenarios 1 to 10.
- `MobTriggerTests`: scenario 11, and that a guard's bash and Thor's leave a player the same way, on the ground.
- `DamageStepTests`: the table above, the fall, and wimpy for someone off their feet.
- `DamagePathTests`: a bash that kills a player.
- `FightingTests` and `MobAiServiceTests`: who gets up when a fight starts, and who doesn't.
- `BashCommandTests` and `MobAttackTurnTests`: scenario 12, and wimpy after a typed bash.

## Not this time

Several attacks a round for mobs. Tail lash and pounce, which stun. What `stand` does in a fight. Mobs that flee when badly
hurt. Sleep spells.
