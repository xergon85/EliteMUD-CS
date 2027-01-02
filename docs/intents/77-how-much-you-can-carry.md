# You can only carry so much

## Why

Thor could walk off with everything in a room: fifty swords, a chest of 200 pounds, and a statue. Nothing asked how much he can
carry, or if a thing can be taken at all. `score` said "with the total weight of 0 pounds", whatever he had.

`give sword runa` comes next, and it has to ask whether Runa has room for it. So the limits come first (#92).

## Shape

One place knows how much someone can carry. Each command asks it, and answers in its own words.

```
  get ──────┐                            ┌──► strength, dexterity and level, gear and affects included
  remove ───┤                            │
  a mob ────┼──► CarryLimits: is there ──┤
  (give) ───┘    room for it?            └──► thing.Weight, with what is in it
                                                   ▲
  score, put ──────────────────────────────────────┘
```

```csharp
public sealed class CarryLimits(EffectiveStats stats)
{
    public bool HandsAreFull(ICombatant who);                       // as many things as they can carry
    public bool IsTooHeavy(ICombatant who, ObjectInstance thing);   // with what they carry already
    public int WeightCarried(ICombatant who);                       // for score
}

// ObjectInstance
public int Weight { get; }        // its own, and all that is in it

// ObjectDefinition
public bool CanBeTaken { get; }

// the next job, give sword runa
if (limits.HandsAreFull(runa)) return "$N seems to have $S hands full.";
```

### The limits (`CAN_CARRY_N` and `CAN_CARRY_W`, utils.h:377)

| | Comes from | Level 1, strength and dexterity 16 | Level 50, strength 18, dexterity 16 |
|---|---|---|---|
| How many things | 5 + dexterity / 2 + level / 2, each rounded down | 13 | 38 |
| How heavy | The third column of `str_app`, constants.c | 195 pounds | 255 pounds |

- Only what is carried counts, and not what is worn or wielded.
- A bag is one thing, however much is in it. What is in it counts towards the weight.
- Gold in the purse is neither a thing nor a weight. A pile that someone dropped or left weighs nothing. Money in the zone files weighs what its file says.
- Mobs have the same limits.

| Strength | 0 | 1-2 | 3 | 4 | 5 | 6 | 7 | 8-9 | 10-11 | 12-13 | 14-15 | 16 | 17 | 18 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Pounds | 0 | 3 | 10 | 25 | 55 | 80 | 90 | 100 | 115 | 140 | 170 | 195 | 220 | 255 |

| Strength | 18/01-50 | 18/51-75 | 18/76-90 | 18/91-99 | 18/00 | 19 | 20 | 21 | 22 | 23 | 24 | 25 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Pounds | 280 | 305 | 330 | 380 | 480 | 640 | 700 | 810 | 970 | 1130 | 1440 | 1750 |

## What players notice

| Thor | He reads |
|---|---|
| `get` anything, or only `get`, with full hands | Your arms are already full! |
| `get all`, with room for two more | He gets two. Then a line for each of the rest: "A dagger: You can't carry that many items." |
| `get chest`, which is too heavy | An iron bound chest: You can't carry that much weight. |
| `get statue`, which can't be taken | A statue: You can't take that! |
| `get all bag`, a bag he carries, with room for one more | He gets one. Then for each of the rest: "A dagger: You can't carry anymore items in your hands." |
| `remove helmet`, with full hands | A bronze helmet: you can't carry that many items! |
| `score` | You are carrying 2 items with the total weight of 11 pounds. |

They are asked in this order: how many, how heavy, and if it can be taken. The room reads nothing of what is refused.

### When `get all` gets nothing

| | After the lines of what was refused |
|---|---|
| `get all`, from the floor | There doesn't seem to be anything you can get here. |
| `get all corpse` | The corpse of the halfling doesn't contain anything you can get. |
| `get all.sword`, from either | Nothing more |

Legacy: `can_take_obj` act.obj1.c:598, `do_get` :761, the line for a bag you carry :173, `perform_remove` act.obj2.c:928,
`MOB_CAN_GET_OBJ` utils.h:387, collecting mobact.c:145, `score` act.informative.c:1138.

## Choices

- **Two questions, and no reason handed back.** `get`, `remove` and `give` each have their own words for the same thing in
  legacy. So the limits answer yes or no, and the command has the text.
- **What is in a bag you carry is no heavier in your hands.** Taking it out only asks how many things you have, as in legacy.
- **Coins count as a thing until you have them.** With full hands you can't pick up coins either, as in legacy.
- **Someone who has too much already keeps it.** That can happen when a spell ends, when a ring comes off or to those who have it
  in their save. They just can't take more, not even coins.
- **A thing's weight is asked for in one place.** A full bag that was put in another weighed as if it were empty, and a corpse's
  weight already had what was in it. So a corpse's own weight is the body, 100, and what is in it is added as for any other thing.
- **Whether a thing can be taken is in this job,** since legacy asks it in the same breath. 231 things can't, most of them
  statues and bulletin boards.
- **After `get all.sword` nothing more is said.** Legacy adds "You can't find any swords in a bag.", right after it has said that
  a sword is too heavy. It counts what was taken and forgets what was refused, which is a side effect.

## Scenarios

1. Each row in the tables above, and the limit at both its sides: the 13th thing is taken and the 14th isn't, 195 pounds are
   carried and 196 aren't.
2. Thor wears ten things and carries 12. He can take one more.
3. Thor has a bag with 20 potions. It is one thing, and weighs as the bag and the potions together.
4. A bag in a bag counts with all that is in both.
5. A ring that gives strength lets him carry more. When it comes off he keeps what he has, and can't take more.
6. `get potion bag`, from a bag he carries while he is at his limit of weight: he gets it. From a bag on the floor he doesn't.
7. `remove all` with room for one: one comes off, and there is a line for each of the others, which he still wears.
8. `put bag chest`: it only fits if there is room for the bag with what is in it.
9. A corpse weighs 100 and what is in it. When all is taken it weighs 100.
10. A mob that collects things leaves what it can't carry, and what can't be taken. It takes the most valuable of the rest.
11. When a mob collects something, the room reads "A goblin gets a dagger." A blind Runa reads "Someone gets something."
12. With full hands, `get coins` is refused and the coins stay. They are as heavy as any other thing, which for most is nothing.
13. `get all corpse` that is refused in part is still logged as looting when it is another player's. Thorin's corpse isn't Thor's.
14. Logging in with more than the limit gives back everything that was saved.

## Tests

- `CarryLimitsTests`: the tables of the limits, at both sides, and what a thing weighs.
- `CarryingTests`: scenarios 1 to 9, 12 and 13 with real commands.
- `CollectingTests`: scenarios 10 and 11.
- `CharacterMapperPersistenceTests`: scenario 14.

## Not this time

- `give sword runa`. It is the next job.
- "This item surpasses your might." and things that belong to a clan. The first is a job of its own, for every command that asks for the level.
- Things too heavy to wield, which is the next column in legacy's table.
- Shops, stealing and quests, which ask the same in legacy. We don't have them.
- `load`, which staff can use whatever they carry, as before.
- That the weight makes you slower. Legacy doesn't have it.
