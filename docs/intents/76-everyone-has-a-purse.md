# Everyone has a purse, and coins can be dropped and given

## Why

Thor has 55 gold from the halfling and wants to give Runa half. He couldn't: there was no `give`, and `drop 20 coins` said "You
don't have that." Gold could only come in, from a corpse or the floor.

It was also time to decide who knows how gold moves. The number could be set by anyone, and `get`, the corpse and the player
each knew a piece of the rules. Two more commands would each have had to know them too.

## Shape

Everyone in the world has a purse, a player and a mob alike. It is the only one that changes how many coins they have.

```
  before                                     after

  get ────► player.GainGold                  get ────► thor.Purse.Add
  corpse ─► player.Gold = 0                  drop ───► thor.Purse.TryTake
  corpse ─► mob.Gold, can't change           give ───► thor.Purse.TryTake, runa.Purse.Add
  drop, give ─► nothing                      corpse ─► anyone.Purse.Empty
```

```csharp
public sealed class Purse(int coins)
{
    public int Coins { get; }
    public bool IsFull { get; }        // at the most a number can hold
    public int Add(int coins);         // how many there was room for
    public bool TryTake(long coins);   // false if there aren't that many, and then nothing is taken
    public int Empty();                // all of them, and then there are none
}

// ICombatant
Purse Purse { get; }
```

`TryTake` takes a `long`, so that a number too large for any purse is asked about like any other, and refused.

| | Knows |
|---|---|
| `Purse`, new | How many coins someone has, how many there is room for, and that it is never less than 0 |
| `Coins` | What a pile looks like, and how many coins a thing is. As before |
| `WorldState.LeaveCoins` | Puts a pile on the floor or in something. As before |
| `ArgumentReader` | What a typed number is, and which words mean coins |

## What players notice

Thor and Runa stand beside an orc and another player. Runa and the other player can see.

| Thor types | Thor reads | Runa reads | The other player reads |
|---|---|---|---|
| `drop 100 coins` | You drop some gold. | Thor drops some gold. | Thor drops some gold. |
| `give 100 coins runa` | Ok. | Thor gives you 100 gold coins. | Thor gives some gold to Runa. |
| `give 100 coins orc` | Ok. | Thor gives some gold to the orc. | Thor gives some gold to the orc. |

`gold`, `coins` and `coin` all work. Runa picks up what he dropped with `get coins`, and reads how many they were.

### What is refused, in legacy's order

| Typed | Answer |
|---|---|
| `drop 0 coins` | Heh heh heh.. we are jolly funny today, eh? |
| `drop 100 coins`, with 55 | You don't have that many coins! |
| `give`, `give 100` | Give what to who? |
| `give 100 coins`, `give 100 runa`, `give sword` | To who? |
| `give 100 coins bob`, and nobody is called that, or Thor is blind | No-one by that name here. |
| `give 100 coins thor` | What's the point of that? |
| `give 0 coins runa` | Heh heh heh ... we are jolly funny today, eh? |
| `give 100 coins runa`, with 55 | You haven't got that many coins! |
| `give sword runa`, `give 2 sword runa` | You can only give gold coins so far. |

Who it is for is asked before what and how much, so `give 0 coins bob` and `give sword bob` say "No-one by that name here."

Legacy: `perform_drop_gold` act.obj1.c:845, `give_find_vict` :997, `perform_give_gold` :1021, `do_give` :1047.

## Choices

- **A mob has a purse too,** and not only a number from its file. It starts with what its file or level says, a new one for
  each mob, so what one is given is not in the next one. What it has is in its corpse.
- **No middle part that moves gold.** The design card had one between the commands and the purse. With the purse there is
  nothing left in it: each command is a line or two.
- **Dropping coins makes you wait a round,** as in legacy, which does it "to prevent coin-bombing". Giving doesn't.
- **Someone whose purse is nearly full takes what fits, and the giver keeps the rest.** It is the owner's rule for piles
  ([mobs carry gold](74-mobs-carry-gold.md)). Legacy's number overflows.
- **`give` takes only coins in this job.** Things have rules of their own, for what can be carried, is cursed or is too mighty
  for someone. That is the next job.
- **The bank isn't touched.** Nothing uses `BankGold` yet.

## Scenarios

1. Each row in the tables above.
2. Thor with 155 drops 100: he has 55, and a pile of gold coins lies there. Runa takes it and has 100 more.
3. What Thor types in the round after `drop 100 coins` waits until it is over. After `give` it doesn't.
4. Thor gives the orc 100 and kills it. Its corpse has its own gold and the 100, in one pile. The next orc has only what its
   file says.
5. Runa has room for 40, and Thor gives her 100. He reads "Ok." and "Runa can't carry any more gold.", has 60 left, and she
   reads "Thor gives you 40 gold coins."
6. Runa's purse is full: Thor only reads "Runa can't carry any more gold.", and nobody else reads anything.
7. A refused `drop` or `give` changes no purse, leaves no pile and costs no waiting.
8. `drop 99999999999 coins`: "You don't have that many coins!" The same for `give`, with its own words.
9. Runa is blind. Given coins, she reads "Someone gives you 100 gold coins." Coins dropped beside her: "Someone drops some
   gold." When Thor gives some to the orc, she reads nothing.
10. `give 1 coin runa`: "Thor gives you 1 gold coin."
11. `give 100 coins to runa` and `give 5 gold 2.guard` work. If there are two guards, the second gets them.
12. `drop sword`, `drop all` and `drop all.sword` are as before. `drop all` drops no gold.
13. `get`, `score`, both kinds of corpses, and logging out and in give the same as before. So does a pile there isn't room for.

## Tests

- `PurseTests`: what a purse starts with, its limits at both ends, and that it takes all or nothing.
- `DropAndGiveCoinsTests`: scenarios 1 to 12 with real commands, and a mob that gives.
- `GetCoinsTests`, `ThingOrderTests`, `InformationCommandTests`, `MobByLevelContentTests`, `CharacterIdTests`,
  `IdleCharactersTests` and `OneSessionTests`: scenario 13. They read and fill a purse instead of `Gold`; what they expect is
  the same.

## Not this time

- `give sword runa`, and everything else about giving things.
- `drop 3 sword`, which drops three in legacy. It is answered as before.
- In legacy, staff from level 114 give coins without paying. Here everyone pays.
- Mobs that do something when they are bribed.
- `donate` and `sacrifice`, sharing gold in a group, shops, stealing and banks.
- A check that you are awake. `drop` has none, and it comes for all commands at once (#124).
