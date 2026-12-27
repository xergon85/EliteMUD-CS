# A mob attacks the way its file says

> Later changed by [a skill can trigger instead of a blow](55-triggers.md): skills are no longer lines in the attack list,
> and mobs wait as players do.

## Why

The wolf should bite, with its file's dice and aim. The zone files say how each mob attacks, but the server threw it away
when it loaded them (#34). Every mob did its level + 1d4 and never used its to-hit bonus. A level 100 mob without attacks
of its own did 101-104 before strength, where legacy's does 51-100. Now a mob attacks with what its file says, and with
what is normal for its level and race when the file says nothing.

Some lines are skills and spells: soulhunter circles 20 times of 100. Mobs know no skills yet (#72), so nobody sees that
now, but the mob's turn is built so that it works the day they do, without changing the fight again.

## Shape

**Each line in a mob's list is what it really is** (`MobAttack`):

```csharp
Blow(chance, DamageType, dice)         // bite, 6d20+30
UseSkill(chance, SkillId)              // Attack_372, circle around
CastSpell(chance, SpellId, numbers)    // Attack_28, kept as legacy wrote it
```

**When a mob attacks, one line is drawn,** in `AttackTurn`, for the first attack of a fight and for every round. It is our
first real trigger: the code owns the moment and what may happen, the zone file chooses what and how often. No skill is
named there.

**A skill usable as an attack says so itself** (`IAttackSkill`: its number, `WhyNot` and `Use`). Kick and bash do. Such a
class is found by itself, and a player's command can use the same one.

**A drawn blow is the one given,** its dice and its word. When the mob can't use what was drawn, it gives the first blow in
its list. So does anything that needs a mob's blow without a draw. The dice and the word always come from the same blow.

**When nothing is written, level and race decide,** in `MobByLevel`, with the rest of what is normal for a level:

| Value | From the level (legacy) | Level 1 | 10 | 30 | 100 |
|---|---|---|---|---|---|
| Dice | `1d6` to level 12, then `1d<level / 2>`; plus level / 2 | 1-6 | 6-11 | 16-30 | 51-100 |
| To-hit bonus | level / 1.9, decimals cut off | 0 | 5 | 15 | 52 |

| Race | Word |
|---|---|
| Catbeast, Hound, Bird, Mount, MountFly, Flybeast | bite |
| Bearbeast | claw |
| Giant | crush |
| Dragon | whip |
| Insect | sting |
| all others | hit |

**A blow in a zone file reads like a weapon does:** `{ "Type": "bite", "Chance": 100, "DamageDice": "6d20+30" }`.

**A mistake is one error at its field,** such as `Attacks[1].Type`, through both loaders (`MobAttackBinder`). The line is
left out, and the mob and its zone load.

**A mob has no wait.** One that kicks can attack again in the next round. One that Thor bashes spends its next turn
scrambling to its feet, and attacks in the round after that. So if Thor bashes as often as his own wait allows, the mob
still attacks in every other round.

Legacy's rules are in `hit` (fight.c:1300-1345 and 1420-1465), `character_with_EEMMS` (db.c:1276), `load_mobiles`
(db.c:1480) and `mob_do_action` (interpreter.c:1216).

## Choices

- **The mob's turn is a trigger, and only that one,** chosen by the owner. Dodge, parry and extra attacks are other
  moments, on the design card *Can we add Tumble without changing combat code?*
- **No skills yet.** Every mob has 0 in every skill until #72. Circle in this job would have delayed the fix.
- **The drawn blow, not always the first,** chosen by the owner. Legacy draws a line and then takes dice and word from the
  first line anyway, so three mobs with a skill or spell first (24006, 24023, 25004) get its empty dice. It matters for 174
  mobs: the average damage stays within a tenth for 140, goes up for 24 and down for 10.
- **A skill the mob can't use right now becomes a blow.** Legacy does so when the mob doesn't know the skill, or circles
  without a dagger, but a bash without a shield loses the attack there. One rule for all is easier to know.
- **The turn asks whether the mob knows the skill,** before the skill's own `WhyNot`: bash lets a player without the skill
  try.
- **The same names as weapons,** chosen by the owner. Legacy's `Pierce` is our `stab`, and its `NoBsPierce` our `pierce`.
- **A blow has no `DamageType` number.** It was 500 in nearly all, and legacy's fight never reads it. Skills and spells
  keep theirs, since spells use it.
- **No waiting for mobs,** corrected by the owner. The brief first said that a mob waits after a skill as a player does, and
  that a bashed mob loses a round before it scrambles up (scenario 8). Legacy goes through everyone in a fight five times
  each round, once for each possible attack, and a mob's wait goes down by one each time (`perform_violence`,
  fight.c:1665). The wait is over within the same round, and only costs the mob the rest of its attacks in it. Our mobs
  have one attack a round, so `MobInstance.Wait` does nothing until they get several (#72). With the waiting, Thor could
  bash an orc every other round and never be hit.
- **Dice of any size that can be read are safe.** A hit is still capped at 500, also when the dice come to more than an int
  can hold with the strength bonus and the doubling against someone asleep.
- **A legacy number that is no attack is imported as `hit`,** with a warning in the import's log.

## Tests

- `MobAttackTurnTests`: the wolf, with a sword too, the drawn blow, the real soulhunter, a test skill found and used,
  what becomes a blow, kick and bash by a mob, the round after a kick, 20 rounds of Thor bashing, the largest dice and the
  first attack.
- `MobAttackTests`: which line a roll draws, and the first blow.
- `MobAttackContentTests`: the tables, the mistakes through both loaders, the real content and the import.
- `MeleeRollTests` (the Janitor and the cityguard), `CombatTickTests` and `LegacyImporterTests`.

## Not this time

Mobs' skills by class (#72), circle and disarm, and mobs casting spells. More than one attack a round for mobs. Dodge,
parry and extra attacks as triggers. Resistances to a kind of blow. Mobs' gold. Names instead of numbers for skills and
spells in zone files. The old fallback `content/mobs/mobs.json`, with its misread mobs and old names.
