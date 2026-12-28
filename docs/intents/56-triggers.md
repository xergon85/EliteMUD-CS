# A skill can trigger instead of a blow, and waiting is the same for everyone

> Later changed by [skills that trigger by themselves](61-skills-that-trigger-by-themselves.md): a skill's file can have a
> chance too, for whoever knows it, and the mob's own number replaces it.

## Why

An elite guard has bash among its blows, and since #214 it uses it. But only Thor has to wait after a bash. The guard can do
it every round, and that gets worse when mobs attack several times a round (#72). The list in its zone file also mixes two
things: which blow it gives, and which skill it uses instead.

More of the same kind is coming. In legacy a dragon lashes with its tail, a feline claws and pounces, and Thor's bare hands
become pugilism, all without anyone typing a thing. After this job there is one place for that: an attack is due, something
may trigger, and it takes the place of the blow.

## Shape

```
an attack is due, for anyone
        │
        v
the body's triggers, in order ── one succeeds ──> the skill, instead of the blow
        │
        └── none ──> the ordinary blow: a sword, a bite, a sting

Thor types "bash" ──> BashCommand finds who ──> the same skill
```

Typed and triggered meet at the skill (`IAttackSkill`): the same rules, damage, messages and waiting.

**A mob's triggers are a list of their own in its zone file.** `Attacks` has only blows and spells:

```json
"Attacks":  [ { "Type": "slash", "Chance": 100, "DamageDice": "5d10+20" } ],
"Triggers": { "bash": 12 }
```

A trigger is a skill's name and its chance, 0 to 100, at each attack the mob has.

**The rules, the same for every body:**
1. The triggers are tried in order, and each rolls for itself. The first that succeeds takes the attack. A mob's order is the
   one in its file.
2. A trigger counts only if the one attacking knows the skill, something handles it, and it can be used right now. Otherwise
   it is passed over, without a roll, and nobody is told.
3. **A skill that costs waiting can't trigger while its user waits. One that costs nothing can always trigger.** Bash costs
   two rounds and kick three, for whoever uses them. The skill itself says what it costs, in one place.
4. Waiting is counted in rounds, for mobs as for players, by the same code. It never stops a blow.

Legacy's rules are in `hit` (fight.c:1171-1240 and 1300-1352), `mob_do_action` (interpreter.c:1216), `perform_violence`
(fight.c:1665) and `WAIT_STATE` (utils.h:396).

## Choices

- **At each attack, and instead of the blow,** chosen by the owner, as in legacy ("Skills that replace attacks",
  fight.c:1171). An earlier draft rolled once before the round and sent a command. That gave another pace than legacy, and
  tail lash isn't a command that anyone can type.
- **The round asks no driver.** A trigger belongs to the body, so the round does the same for everyone.
- **First one wins, in order,** chosen by the owner. The first has a small advantage: kick 5 and bash 5 gives kick 5% and
  bash 4.75%.
- **Waiting is on the body and not on each trigger,** as in legacy. A cooldown for one trigger can be added to that trigger
  if one ever needs it.
- **A mob waits for rounds, as a player does,** chosen by the owner. In legacy it waits for attacks, and gives no blows
  meanwhile.
- **Skills leave the attack list,** chosen by the owner. `Chance` is a share of the blows there, and a trigger's chance is its
  own.
- **Bite and sting are no triggers.** They are what the body has when nothing else happens, as Thor has his sword.
- **Skills that legacy doesn't let a mob use this way are left out.** 63 lines have critical hit, pugilism and others, which
  do nothing there either.
- **Disarm and circle are written as triggers now** and do nothing until something handles them.
- **Only the core.** Mobs are the only ones with triggers for now. Racial skills, pugilism and martial arts come later, with
  their own jobs.
- **What kick and bash cost is in their skill files** (`waitStateRounds`, 3 and 2). The numbers were there already, and in
  the code too; the ones in the code are gone.

## Scenarios

1. **Instead of the blow.** An elite guard with a shield and `"bash": 100` bashes Runa, and gives no blow with that attack.
   She, the room and the hit points see exactly what they do when Thor bashes her with the same dice.
2. **Waiting.** With `"bash": 100` the guard bashes in rounds 1, 3 and 5, and gives its blow in 2 and 4. With `"kick": 100` it
   kicks in rounds 1, 4 and 7. While it waits, its trigger isn't rolled.
3. **A bashed player waits.** After the guard's bash, Runa's typed `kick` stays queued until the next round, as today.
4. **A bashed mob.** Thor bashes the guard. It scrambles up instead of its attack, as today, and no trigger is rolled.
5. **In order.** A cityguard with `"kick": 100, "bash": 100` kicks. If the kick's roll fails, bash is rolled. When both fail
   it gives its blow. After the kick, neither is rolled until it has waited.
6. **It can't.** A guard without a shield, one that doesn't know bash, and one whose skill isn't available give their blow,
   roll nothing for it and don't wait.
7. **One that costs nothing.** A test skill without waiting triggers while its user waits after a kick. One that costs waiting
   doesn't.
8. **A player's body too.** In a test, a dragon called Smaug gets a tail lash as a trigger: a skill of the test's own, without
   waiting. It takes the place of one of his blows in a round, and his other attacks go on. Nothing in the round, the attack
   or the shared step is changed for it, and nothing there asks who is a mob.
9. **The first attack.** The first attack of a fight can trigger a skill, as the later ones can.
10. **A new skill is one class.** In a test, a class for skill 372 is added. The real soulhunter (24006) uses it without
    another change. Without it, its circle does nothing and gives no finding.
11. **Mistakes.** In `Triggers`: `"bahs"`, `"Skill_324"`, a chance of `101`, `-1`, `"12"`, `null` or `5.5`, and a list instead
    of an object. In `Attacks`: `"Skill": "bash"`, which says to use `Triggers`. Each is one error that names the file, the mob
    and the field, with the closest name when one is near. The rest of the mob and its zone load.
12. **The real content.** Every mob loads without a new finding. No zone file has a `Skill` in its `Attacks`. Each mob
    draws its blows with the same chances as before. What a skill's line had goes to the first blow, so among the blows they
    give, three mobs give their first somewhat more often: the elite guard (13160) 52% instead of 45%, and 13106 and 6505 two
    to three points more. Kept, so that the files have legacy's numbers.
13. **The import.** Legacy's 324 with 12 in the attack list becomes `"Triggers": { "bash": 12 }`. Kick, bash, disarm and circle
    do, and another skill is left out with a line in the log. The file loads again.

## Tests

- `MobTriggerTests`: scenarios 1 to 10, someone too winded, and every real mob with bash among its triggers.
- `WaitTests`: the same count for a player and a mob.
- `MobTriggerContentTests`: the order, the mistakes through both loaders, and the zone files.
- `MobAttackTurnTests`, `MobAttackTests` and `MobAttackContentTests`: the blows without skills among them, and the import.
- `MobSkillContentTests`: every real mob with kick or bash among its triggers knows it.
- `LegacyMobSkillTests`: which skills the import makes triggers.

## Not this time

Several attacks a round for mobs, the next job. **A player who is bashed gets up at once instead of losing their next
attack.** That is a real bug, kept exactly as it is: it is a small job of its own, right after this one. Tail lash, claw and
pounce, and where a player's triggers come from. Pugilism and martial arts, which change the blow instead of replacing it.
Disarm and circle. Mobs casting spells. Mobs fighting mobs. Cooldowns for a single trigger.
