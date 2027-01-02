# You can give things away, but not a cursed one

## Why

Thor has two swords and wants to give Runa one. `give sword runa` answered "You can only give gold coins so far." So he dropped
it, and hoped nobody else was faster.

Cursed things are the other half. 116 of the things that can be picked up have the flag `NoDrop`, such as "a devilish talisman".
In legacy you can't get rid of them so easily. Here nothing asked, and Thor just dropped it.

## Shape

`give` finds who and then what, and asks the same for each thing, in legacy's order:

```
  give sword runa
        │
        ▼
  who?   TargetFinder ──► Runa, or the orc
        │
        ▼
  what?  ThingName, in Thor's hands ──► one thing, or several
        │
        ▼
  each:  is it cursed? ─► are her hands full? ─► is it too heavy for her? ─► it is hers
         the thing        CarryLimits            CarryLimits
```

```csharp
// give
if (thing.Definition.IsCursed)      return "You can't let go of $p!!  Yeech!";
if (limits.HandsAreFull(runa))      return "$N seems to have $S hands full.";
if (limits.IsTooHeavy(runa, thing)) return "$E can't carry that much weight.";

thor.RemoveFromInventory(thing);
runa.AddToInventory(thing);

// drop
if (thing.Definition.IsCursed)      return "You cannot drop $p, it must be CURSED!";
```

- `RemoveFromInventory` and `AddToInventory` were on both players and mobs. They are on `ICombatant` now, which the two share, so
  `give` never asks who is a mob.
- `ObjectDefinition.IsCursed` is the one place that reads `NoDrop` on a thing, beside `CanBeTaken`.

## What players notice

| Thor types | Thor reads | Runa reads | The other player reads |
|---|---|---|---|
| `give sword runa` | You give a long sword to Runa. | Thor gives a long sword to you. | Thor gives a long sword to Runa. |
| `give sword orc` | You give a long sword to the orc. | Thor gives a long sword to the orc. | Thor gives a long sword to the orc. |
| `give all runa` | A line for each thing | A line for each | A line for each |

### What is refused

Who it is for is asked first, as before. Then:

| | Thor reads |
|---|---|
| `give sword runa`, and he has none | You don't seem to have a sword. |
| `give 2.sword runa`, and he has one | You don't seem to have a 2.sword. |
| `give all.sword runa`, and he has none | You don't seem to have any swords. |
| `give all runa`, with empty hands | You don't seem to be holding anything. |
| `give all. runa` | All of what? |
| It is cursed | You can't let go of a devilish talisman!!  Yeech! |
| Runa has as many things as she can carry | Runa seems to have her hands full. |
| It is too heavy for her | She can't carry that much weight. |
| `drop talisman`, which is cursed | You cannot drop a devilish talisman, it must be CURSED! |

Nobody else reads anything of what is refused.

### What `drop` says, which wasn't legacy's

| | Before | After, act.obj1.c:920-977 |
|---|---|---|
| `drop` | Drop what? | What do you want to drop? |
| `drop sword`, and he has none | You don't have that. | You don't seem to have a sword. |
| `drop all.sword`, and he has none | You don't have any sword. | You don't seem to have any swords. |
| `drop all`, with empty hands | You aren't carrying anything. | You don't seem to be carrying anything. |
| `drop all.` | Invalid target: all. | What do you want to drop all of? |

A name that can't be one gives the same as one he has nothing of: `drop 0.sword` says "You don't seem to have a 0.sword."

Legacy: `do_give` act.obj1.c:1047, `give_find_vict` :997, the questions for each thing :222, its texts :385, `do_drop` :876 and
the curse :206.

## Choices

- **A line for each thing,** as `get` and `drop` do here. Legacy puts them in one line.
- **The orc keeps what it is given,** and it is in its corpse. It doesn't wear or wield it, as in legacy.
- **Only what Thor has in his hands can be given.** Not what he wears, nor what is in his bag, as in legacy.
- **A curse holds for `give` and `drop`.** He can still wear it, take it off, and put it in a bag. Legacy doesn't ask in `put`,
  nor about what is in a bag that is dropped or given.
- **Whoever takes up a cursed thing isn't warned,** as in legacy.
- **Too mighty isn't asked.** We don't read the level of things at all. It is the next job, in every command that asks for it:
  `get`, `give`, `wear`, `wield` and `hold`.

## Scenarios

1. Each row in the tables above.
2. Thor gives Runa the sword: it is gone from his inventory and in hers, and she can wield it. It is still hers after she logs
   out and in.
3. Thor gives the orc a sword and kills it. The sword is in its corpse, with what it had before.
4. Two swords, and `give 2.sword runa`: the second in his inventory.
5. `give all runa` with a sword, a talisman that is cursed and a dagger: she gets the sword and the dagger, and he reads one
   line of each of the three.
6. Runa has room for one, and Thor types `give all.sword runa` with three: she gets one, and he reads "Runa seems to have her
   hands full." twice.
7. Something too heavy for Runa is refused, and something lighter in the same `give all` isn't.
8. Thor gives a bag with things in it: she has the bag with the same things, and its weight with them is what is asked.
9. `drop all` with the cursed talisman among others drops the others, and he keeps the talisman. `drop all.talisman` with only
   that one gives the line of the curse, and nothing more.
10. Thor dies with a cursed thing: it is in his corpse, as before.
11. `give sword to runa` works. So does `give sword 2.guard`.
12. A mob that is as full as it can be refuses as Runa does: "The orc seems to have its hands full."
13. `give 100 coins runa` and everything about coins is as before. `give coins runa`, without a number, looks for a thing called
    that.
14. `give sword thor`: "What's the point of that?" Blind, he finds nobody to give to.
15. A test fails if a command reads `NoDrop` on a thing by itself.

## Tests

- `GiveThingsTests`: scenarios 1 to 12 and 14 with real commands, except that the corpse of scenario 10 is made directly.
- `DropAndGiveCoinsTests`: scenario 13.
- `ThingRuleTests`: scenario 15, and that `give` is among those that look through what isn't seen.
- `FindingThingsTests` and `BlindAndThingsTests`: the new words of `drop`.

## Not this time

- "It's too mighty for her.", "This item surpasses your might." and "You can't use this item yet." The next job.
- `give 2 sword runa`, which gives two in legacy. It answers "You can't give a number of things yet.", and nothing is given. To
  be done for `get`, `drop`, `give` and `put` together.
- Rooms where nothing can be dropped, and the jail, where nothing can be given.
- Things that belong to a clan.
- Mobs that do something when they are given a thing.
- Staff who can let go of cursed things.
