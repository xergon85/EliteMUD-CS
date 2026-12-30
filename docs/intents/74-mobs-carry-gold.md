# Mobs carry gold, and it ends up in your purse

## Why

Thor kills the halfling and finds a helmet, but no gold. The halfling has 55 coins in its file, and so have about 1,720 of our
2,536 mobs. We read none of it, and the corpse was made without.

Gold on mobs alone would only give him coins that disappear. `get` left coins in the inventory as a thing, and the next time he
logged in they were gone (#114). It already happened with the gold from a player's corpse. So both parts are one job.

## Shape

```
  zone file            the mob                the corpse                     Thor
  "Gold": 55   ─────►  Gold 55    ─ dies ─►   a small pile     ─ get ─►      Gold +55
  nothing      ─────►  level²                 of gold coins                  and no coins in his inventory
```

Two places, each with one thing to know:

| | Knows |
|---|---|
| `MobByLevel` | What a mob has when its file says nothing, as for its hit points and experience |
| `Coins` | What a pile of coins is: how it looks from its amount, and how many there are in a thing |

```csharp
corpse.AddItem(PileOfCoins(mob.Gold));       // Coins.Pile, the same for a player's corpse and a mob's

if (Coins.In(thing) is { } amount)           // in get, wherever the thing was
{
    player.GainGold(amount);                 // and the thing is nowhere
}
```

`GoldBinder` reads the field, for both loaders. The amount of a thing is in `Details.Money`, or in `Values[0]` without it, and
only `Coins` reads it.

### What a pile looks like (create_money, handler.c:1670)

| Coins | In a corpse | On the floor |
|---|---|---|
| 1 | a gold coin | One miserable gold coin is lying here. |
| 2-100 | a small pile of gold coins | A small pile of gold coins is lying here. |
| 101-1,000 | a pile of gold coins | A pile of gold coins is lying here. |
| 1,001-25,000 | a large heap of gold coins | A large heap of gold coins is lying here. |
| 25,001-500,000 | a huge mound of gold coins | A huge mound of gold coins is lying here. |
| More | an enormous mountain of gold coins | An enormous mountain of gold coins is lying here. |

`look coins` guesses how many there are, also as in legacy:

| Coins | |
|---|---|
| 1 | It's just one miserable little gold coin. |
| 2-9 | There are 7 coins. |
| 10-99 | There are about 50 coins. |
| 100-999 | It looks to be about 300 coins. |
| 1,000-99,999 | You guess there are, maybe, 4000 coins. The guess is between the number of thousands and twice that, and is made once for a pile |
| More | There are a LOT of coins. |

The keywords are "coins" and "gold", or "coin" and "gold" for a single one. Coins weigh nothing.

## What players notice

| | Before | After |
|---|---|---|
| `look in corpse` after the halfling | corpse (here) : a bronze helmet | corpse (here) : a small pile of gold coins, a bronze helmet |
| `get all corpse` | You get a bronze helmet from the corpse of the halfling. | The same, and "You get 55 gold coins from the corpse of the halfling." |
| The room | Thor gets a bronze helmet from the corpse of the halfling. | The same, and "Thor gets 55 gold coins from the corpse of the halfling." |
| `get coins`, from the floor | You get 55 gold coins. They are a thing he carries | You get 55 gold coins. They are his gold |
| `score` | You have scored 67 exp, and have 0 gold coins. | You have scored 67 exp, and have 55 gold coins. |
| After logging out and in | The coins are gone | He still has them |
| The gold in a player's corpse | 500 gold coins | a pile of gold coins |

## Choices

- **What the file says goes first, a 0 too.** Only a mob whose file says nothing about gold, 392 of them, gets level × level
  (db.c:1345): the Janitor at level 1 has 1, and a level 10 mob has 100.
- **A number that is no amount is an error at its field,** and the mob gets its level's gold, as with hit dice.
- **You see how many there are when you take them.** Until then it is "a pile", as in legacy, for you and for the room.
- **A line for each thing, coins too,** as `get` does for the rest. Legacy puts it all in one line.
- **What is money in the zone files counts too.** "a huge treasure" with 14,503 coins becomes gold when you take it, as in
  legacy. A thing of that type without an amount stays a thing.
- **A mob that picks up coins keeps them as a thing,** as in legacy, and it is in its corpse with the rest.
- **What a mob has can't change yet.** Nothing gives to a mob or steals from it. The one who builds that makes it changeable.
- **Gold stops at the most a number can hold,** 2,147,483,647. Whoever takes a pile gets what there is room
  for, and the rest is left where it was as a smaller pile. The owner chose this.

## Scenarios

1. The halfling dies: 55 coins in the corpse, with what it wore. `get all corpse` gives Thor 55 gold, and nothing named coins in
   his inventory.
2. `get coins corpse` and `get gold corpse` take only the coins. `get all.coins all.corpse` takes from each corpse, with a line
   for each.
3. The Janitor, whose file says nothing of gold, has 1: "a gold coin", and "You get 1 gold coin from the corpse of the Janitor."
4. A mob with 0 in its file leaves no coins.
5. Thor dies with 500 gold: a pile of gold coins in his corpse, and he has 0. He gets it back and has 500.
6. Thor takes coins, logs out and in: the gold is there.
7. Coins from a zone file, on the floor and in a chest, give what their file says.
8. The room sees how much Thor takes. A blind Runa reads nothing.
9. Each row in the two tables of piles, at both its ends.
10. Someone who already has the most gold a number can hold takes as
    many as there is room for, and leaves the rest. With no room at all the pile isn't touched.
11. Every mob in the zone files that says how much it has, has that when it is made. A number that is no amount, such as -5, is
    reported by `--validate`.

## Tests

- `CoinsTests`: scenario 9, and what counts as coins.
- `GetCoinsTests`: scenarios 1 to 5, 7, 8 and 10, typed by a player, with another in the room.
- `CharacterIdTests`: scenario 6, with a database. Its test of a death expected "500 gold coins" in the corpse, and now a pile
  with 500 in it.
- `MobByLevelContentTests`: scenario 11, the gold of a level, and the mistakes through both loaders.
- `ThingRuleTests`: only `Coins` reads the amount in a thing's details.

## Not this time

- `drop 100 coins` and `give 100 coins`, and coins that are donated or sacrificed.
- Coins that are still inside something you carry, such as a corpse, when you log out. They vanish with the corpse itself. Legacy
  doesn't save such things either (objsave.c:706). It is the rest of #114.
- Stealing, shops, banks and what gold is used for.
- Sharing gold in a group.
