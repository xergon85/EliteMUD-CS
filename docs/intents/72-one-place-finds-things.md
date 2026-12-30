# One place finds the things you name

## Why

Thor stands on two swords and types `get 2.sword`. He is told "You don't see a 2.sword here.", though `drop 2.sword` works with
two swords in his bag. Every command that takes a thing looked for it in its own way: "in the bag, then on the floor" was written
seven times, and the copies had drifted apart.

The next job makes things invisible to someone who is blind. With seven copies, that rule would have to be written seven times,
and the next new command could forget it. So first there is one place that finds things. In that job it gets one more part, and
no command has to know why something can't be seen.

## Shape

Two small parts. One knows **where** things are, the other **what was typed**. The first is for things what `Visible` is for
characters ([who a blind character can see](71-who-a-blind-character-can-see.md)): a command takes it, asks who or what is there,
and chooses by its own rules.

```
  Thor types:   open  2.bag
                 │      │
                 │      └──────────────► ThingName      "the second one called bag"
                 │                           │
                 ▼                           │ looks through the places it is
           OpenCommand ── which places? ─┐   │ given, in that order
           says what is                  ▼   ▼
           refused                  ┌──────────────────────┐
                                    │ ThingsAround (Thor)  │
                                    │   Carried            │
                                    │   Worn               │
                                    │   OnTheFloor         │
                                    └──────────────────────┘
```

```csharp
public sealed class Things(IWorldState world)      // among the services, as Visible is for characters
{
    public ThingsAround Around(ICombatant who);
}

public sealed class ThingsAround                   // of one character, looked up when asked for and never kept
{
    public IReadOnlyList<ObjectInstance> Carried { get; }
    public IReadOnlyList<ObjectInstance> Worn { get; }
    public IReadOnlyList<ObjectInstance> OnTheFloor { get; }
}

public sealed record ThingName      // what someone typed, understood once
{
    public static ThingName? Parse(string typed);                        // null for "x.sword"
    public string Keyword { get; }                                       // for what a command answers
    public int Number { get; }
    public bool Several { get; }                                         // "all" and "all.sword"
    public bool Everything { get; }                                      // "all"
    public IReadOnlyList<ObjectInstance> In(params IReadOnlyList<ObjectInstance>[] places);
    public ObjectInstance? OneIn(params IReadOnlyList<ObjectInstance>[] places);
}
```

`Around` takes any character, and not only a player, since `CharacterRuleTests` asks that of whatever commands share.

### What a typed name means

A thing is found by its keywords, which its file has in `Name`, and never by the text players see, `ShortDescription`. All 2,464
things have keywords.

| Players see | Keywords | Finds it | Doesn't |
|---|---|---|---|
| a long sword | `sword long` | `sword`, `long` | `swo` |
| a scroll of invisibility | `scroll` | `scroll` | `invisibility` |
| a wet towel (dripping) | `towel wet` | `towel`, `wet` | `dripping` |
| a glass | `Beer` | `beer` | `glass` |

The first is the first in the list he reads. He got a short sword, a bag and a long sword, in that order, so `inventory` shows
the long sword first. A dagger lies on the floor, and a sword.

| Typed | Means | In what he carries | On the floor |
|---|---|---|---|
| `sword` | the first with that keyword | the long sword | the sword |
| `2.sword` | the second one | the short sword | nothing |
| `all.sword` | every one | both swords | the sword |
| `all` | everything | all three | the dagger and the sword |
| `x.sword`, `0.sword` | nothing | nothing | nothing |
| `swo` | nothing: whole words only | nothing | nothing |

With more than one place, the first that has a match answers, and each place counts from 1. With one bag in his hands and two on
the floor, `2.bag` is the second on the floor, as in legacy (`generic_find`, handler.c:1758).

### Where each command looks

| Command | Places, in order |
|---|---|
| `drop`, `wear`, `wield`, `hold`, the thing in `put` | Carried |
| `remove` | Worn |
| `get sword`, `enter`, `activate` | On the floor |
| `open`, `close`, `lock`, `unlock`, `look in`, the bag in `get` and `put` | Carried, then on the floor |
| `look sword`, `examine sword` | Carried, then on the floor. Players before and mobs after, as before |
| `get sword bag` | The bag as above, and then what is in the bag |

### Before and after

`open` before, and the same again in `close`, `lock`, `unlock` and `look`, with a variant in `get` and in `put`:

```csharp
private ObjectInstance? FindContainer(PlayerState player, string containerName)
{
    var (index, name) = TargetParser.ParseTarget(containerName);
    if (index == 0)
        return null;

    var inventoryMatch = TargetParser.FindNthMatch(player.Inventory, name, index);
    if (inventoryMatch != null)
        return inventoryMatch;

    var room = _worldState.World.GetRoom(player.RoomId);
    var roomObjects = _worldState.GetObjectsInRoom(room.Id);
    return TargetParser.FindNthMatch(roomObjects, name, index);
}
```

After, in all of them:

```csharp
var around = things.Around(thor);
var bag = ThingName.Parse("2.bag")?.OneIn(around.Carried, around.OnTheFloor);
```

`drop` had three ways through it: for `all`, for `all.sword` and for `2.sword`. They became one, since `ThingName` gives a list
either way, and so did those of `remove`:

```
  before                                      after

  "all"        ─► loop, drop, collect ─┐      "all"       ─┐
  "all.sword"  ─► loop, drop, collect ─┼─►    "all.sword" ─┼─► In(Carried) ─► loop, drop ─►
  "2.sword"    ─► find one, drop ──────┘      "2.sword"   ─┘
```

### One command, step by step

`get all.potion 2.bag`:

```
  Thor            get                  ThingName            ThingsAround
   │ get all.potion 2.bag               │                       │
   ├───────────────►│ "2.bag", where?   │                       │
   │                ├──────────────────►│ Carried: 1 bag, no    │
   │                │                   ├──────────────────────►│
   │                │                   │ floor: 2 bags, the    │
   │                │                   │ second is it          │
   │                │                   ├──────────────────────►│
   │                │◄──────────────────┤ the bag               │
   │                │ is it a container? is it open?            │
   │                │                   │                       │
   │                │ "all.potion", in the bag's contents       │
   │                ├──────────────────►│                       │
   │                │◄──────────────────┤ two potions           │
   │◄───────────────┤ "You get a potion from the bag." twice    │
```

### What the next job adds

Not built here, but it is why the parts are cut like this. Blindness becomes a wrapper around the places (a decorator), with the
same three lists. It asks her eyes (`Eyes`) about each thing. `Things` makes it, so a command says something like
`things.SeenBy(runa)` and never takes a `Sight`:

```
        this job                              the next job

   ┌──────────────┐                 ┌──────────────┐    ┌─────────────┐
   │ ThingsAround │ ──► ThingName   │ ThingsAround │ ─► │ SeenThings  │ ──► ThingName
   │  everything  │                 │  everything  │    │ asks eyes   │
   └──────────────┘                 └───────┬──────┘    └─────────────┘
                                            │
                                            └──► ThingName, for wield, hold and drop all,
                                                 which work blind in legacy
```

`ThingName` doesn't change then, and a command only picks which of the two it asks. The interface they share comes with the
second one: with one class it has nothing to do yet.

## Choices

- **A list of places, and not a kind of search for each command.** A new command names the places it looks in. A search with
  settings would have to know every command.
- **Where and what are apart.** `ThingName` can look in any list, also a bag's contents. `ThingsAround` knows no names. So the
  next job wraps the one without touching the other.
- **As in legacy where the copies differed.** See the table below.
- **A whole keyword, as in legacy,** decided by the owner. `get swo` stops working, and things are named as mobs already are.
- **The commands keep their own refusals.** `drop` says "You don't have that." and `open` says "You don't see that here." Only
  the finding is shared.
- **Characters stay in `TargetFinder`.** They are found by other rules, such as the start of a player's name.

## What players notice

Where the copies differed, legacy decides:

| Typed | Before | After, as in legacy |
|---|---|---|
| `get 2.sword`, from the floor | "You don't see a 2.sword here." | He gets the second one |
| `get all.sword`, from the floor | "You don't see an all.sword here." | He gets them all |
| `get all.potion all.bag` | "You can't find any all.potion in the bags." | He gets the potions from every bag |
| `wear all.ring` | "You don't have that." | He wears those he can |
| `get sword pouch`, when the pouch is inside his bag | It works | He has to take the pouch out first. `open pouch` already said that it isn't here |
| `get swo` | He gets the sword | Not found: it takes a whole keyword (`isname`, handler.c:69), as it already was for characters |

`get all all.bag` also passes over a closed bag, which it used to empty. `wear all.ring` with rings that can't be worn says "You
can't wear any ring." A name that can't mean anything, such as `.sword` or `all.`, is refused as `x.sword` was.

## Scenarios

1. With two swords on the floor, `get 2.sword` takes the second, `get all.sword` both, and `get 3.sword` says that he doesn't see
   it.
2. The same words mean the same in `drop`, `put` and `remove`, and in what is taken from a bag.
3. A bag in Thor's hands is found before one on the floor. With one in his hands and two on the floor, `open 2.bag` opens the
   second on the floor.
4. `open`, `close`, `lock`, `unlock`, `look in`, `get` and `put` find the same bag for the same words.
5. A pouch inside a bag isn't found by any of them.
6. `get all.potion all.bag` and `get 2.potion all.bag` take from each open bag that has them, carried first. A closed one is
   passed over.
7. `get all all.corpse` works as before, and looting another player's corpse is still written to the log.
8. `wear all.ring` wears two and leaves the third. With no ring it is refused as `wear ring` is.
9. `wield all.sword`, `hold all.torch` and `open all.bag` find nothing, as in legacy.
10. `get swo` finds nothing, and `get SWORD` finds the sword. A long sword, with the keywords `sword long`, is found by either,
    and a scroll of invisibility not by `invisibility`.
11. `x.sword`, `0.sword`, `.sword`, `all.` and a number too large to hold are refused, and nothing is moved.
12. `enter` and `activate` find the same portals as before, but for the whole words.
13. Every text that a command said when it did find something is the same.
14. No command looks through a character's things or a room's floor for a name by itself. A test fails if one does.

## Tests

- `ThingNameTests`: what each typed name means in a list, and in several places.
- `FindingThingsTests`: scenarios 1 to 11, typed by a player who reads the answers.
- `PortalCommandTests`: scenario 12.
- `ThingRuleTests`: scenario 14. It has the list of who may read a thing's keywords, what is carried or worn, and the floor.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `TargetParserTests` | Finding things is gone from `TargetParser`, and is in `ThingNameTests`. The start of a keyword no longer matches |
| `CarriedItemsTests` | `InventoryWithContents` is gone: nothing is found inside a bag |
| `GetHandlerIndexedTargetingTests` | `GetResult` has one list of what was taken, each with what it was taken from. "2 items" was never shown |
| `ContainerSystemTests`, `CastDamageTests`, `CombatTickTests`, `RecallCommandTests`, `SkillTargetingTests`, `LevelDisplayTests`, `LinklessTests`, `SkillMessageSenderTests` | What they build is given `Things`; what they expect is the same |
| `player-only-types.json` | `PortalFinder` doesn't need a player any more |

## Not this time

- What a blind character can find, and "something". That is the next job.
- `get sword all`, which in legacy looks in every container there is.
- Legacy's words for what isn't found, such as "You don't seem to have any swords."
- Items on the ones who are looked at, and extra descriptions.
- How players and mobs are found.
