# A bag is "a bag", and not "the a bag"

## Why

Thor takes a coin from a corpse and reads "You get a coin from the the corpse of Runa." From his bag it is "You get a potion
from the a bag." What players see of a thing, its short description, brings its own "a" or "the", and about twenty of our
sentences put one more in front. We made those sentences up. Legacy has its own, and most of them read well.

It is also time to do it now. The next job calls a thing "something" for someone who is blind. That works where a sentence says
`$p`, and not where a command has put the thing's name into the text by itself.

## Shape

A command says which sentence, and which things it is about. Only `ActMessenger` puts the name in:

```
  before                                         after

  handler:  $"The {bag.ShortDescription}         handler:  "$p is closed.", bag
              is closed."                                        │
                    │                                            ▼
                    ▼                            ActMessenger ─► ActMessageService
  "The a bag is closed."                         "A bag is closed."
                                                 (the next job: "Something is closed.")
```

```csharp
public sealed record Answer(
    string Text, ObjectDefinition? Thing = null, ObjectDefinition? Other = null,   // $p and $P
    string? Typed = null,                                                          // $t, shown as it is
    string? RoomSees = null);                                                      // the same things, for the room

public sealed record MovedThings(bool Success, IReadOnlyList<Answer> Answers);     // what get and put come to

act.Reply(thor, new Answer("You get $p from $P.", sword, bag, RoomSees: "$n gets $p from $P."));
act.ToChar(thor, "You activate $p.", portal);
act.RoomIsTold(thor, "$n opens $p.", bag);
act.EveryoneIsTold(room, "$p closes mysteriously.", portal);                       // nobody did it
```

`$P` was there already, for the victim's weapon. Here it is the other thing in the sentence, as in legacy's `act`. What a
player typed goes in as `$t`, never into the text itself. `ActMessageService` fills in all codes in one pass, so a "$n" in a
thing's name stays as it is.

### The texts of a thing

| Text | Read when | A bag |
|---|---|---|
| Keywords, `Name` | Typed, never read | `bag` |
| `ShortDescription` | Carried, worn, or named in a sentence | "a bag" |
| `Description` | It lies on the floor | A whole sentence, as "A dagger with a long thin blade is here." |

## The sentences

For a bag and a sword.

### get and put

| Before | After | Legacy, act.obj1.c |
|---|---|---|
| You get a sword from the a bag. | You get a sword from a bag. | :364 |
| Thor gets a sword from the a bag. | Thor gets a sword from a bag. | :365 |
| The a sword is not a container. | A sword is not a container. | :522 (`do_put`) and `do_get` |
| The a bag is closed. (`get`) | A bag is closed. | :659, without its "The" |
| The a bag is closed. (`put`) | You'd better open it first! | `do_put` |
| The a bag is empty. | A bag doesn't contain anything you can get. | `get_from_container` |
| There doesn't seem to be any sword in the a bag. | You can't find any swords in a bag. | `get_from_container` |
| There doesn't seem to be a 1.sword in the a bag. | There doesn't seem to be a sword in a bag. For `2.sword`: "a 2.sword" | :706 |
| The a bag is full. | A sword won't fit in a bag. | :159 |
| You can't put something inside of itself. | You attempt to fold it into itself, but fail. | `do_put` |
| You aren't carrying anything. (`put all bag`) | You don't seem to have anything to put in it. | `do_put` |
| You don't have any sword. (`put all.sword bag`) | You don't seem to have any swords. | `do_put` |
| You don't have a sword. (`put sword bag`) | You aren't carrying a sword. | `do_put` |
| You don't see an all.sword here. (`get all.sword`) | You don't see any swords here. | `get_from_room` |
| The room reads nothing of `put` | Thor puts a sword in a bag. Only seen | `perform_object_handling` |

`get all.sword all.bag` answers bag by bag, as in legacy: what was taken, "A bag is closed.", or "You can't find any swords in a
bag."

`put all bag` answers thing by thing. So "You can't put anything in there." and "You can't put any sword in there." are gone:
each thing that doesn't fit has its own line, and with only the bag itself to put, there is nothing to put in it.

### open, close, lock and unlock

| | Before | After, as in legacy (act.movement.c:421-690) |
|---|---|---|
| `open bag` | You open the a bag. | Ok. |
| `close bag` | You close the a bag. | Ok. |
| Already open, already closed | It's already open. It's already closed. | But it's already open! But it's already closed! |
| It has no lid | You can't open that. You can't close that. | You can't do that. That's impossible. |
| `unlock`, not closed | Not asked | Silly - it ain't even closed! |
| `unlock`, no keyhole | That thing can't be unlocked. | Odd - you can't seem to find a keyhole. |
| `unlock`, not locked | It is unlocked already. | Oh.. it wasn't locked, after all. |
| What the room reads | Nothing | Thor opens a bag. Thor closes a bag. Thor locks a bag - 'cluck', it says. Thor unlocks a bag. All told, so a blind Runa reads "Someone opens a bag." |

They are refused in legacy's order, which decides what is read when two are true:

| Command | Asked in this order |
|---|---|
| `open` | Already open, no lid, locked |
| `close` | Already closed, no lid |
| `lock` | Not closed, no keyhole, no key, already locked (as before) |
| `unlock` | Not closed, no keyhole, no key, not locked |

Doors say "Ok." already and are left as they are.

### look and portals

| Before | After |
|---|---|
| The a bag contains: (`look bag`) | `look` only describes the bag. `examine` also looks inside, as in legacy (act.informative.c:984) |
| `look in bag`: "A bag (carried):", "  a sword", "  (empty)" | "bag (carried) :", "     a sword", "      Nothing.", with things that are alike on one line |
| `examine corpse` shows nothing of what is in it | "When you look inside, you see:", and then the same as `look in corpse` |
| `look in bag` shows what is in a closed bag | It is closed. (act.informative.c:783) |
| The the arena entrance closes mysteriously. | The arena entrance closes mysteriously. |
| You activate the the arena entrance. | You activate the arena entrance. |
| The same in "appears to be closed", "appears to be locked", "You are too weak to enter", "You are too powerful to enter" and "repels your entry" | Without the extra "the" |

## Choices

- **Legacy's sentence, without its own slip.** Legacy says "The $p is closed." and "The $p closes mysteriously." too, which reads
  "The a bag is closed." That is a mistake there, and isn't copied.
- **No rule that looks for an article.** The thing's text is used as it is. A few have none: eight containers, such as "treasure
  chest", and about ten portals, such as "small alcove". They read "You get a coin from treasure chest.", as in legacy. The place
  to change that is the thing's file.
- **"Ok." for a bag,** as legacy says and as our doors do.
- **A sentence and its things, and not a finished text.** Then the next job can say "something" without going through the
  commands again.
- **"swords" is what was typed and an "s",** as in legacy, also for "torchs".

## Scenarios

1. `get sword bag`: "You get a sword from a bag.", and the room reads "Thor gets a sword from a bag."
2. `get coin corpse`: "You get a coin from the corpse of Runa."
3. Every line in the tables, typed by a player who reads the answer.
4. `get 2.sword bag` with one sword in it: "There doesn't seem to be a 2.sword in a bag."
5. `get all.potion all.bag` with one open bag that has a potion, one closed and one without: three answers, carried bags first.
   Only what was taken is moved, and another player's corpse that is looted is still in the log.
6. `put all bag` with something that doesn't fit says so for that one, "A sword won't fit in a bag.", and goes on with the rest,
   as in legacy.
7. `look in bag` with a closed bag says "It is closed.", and shows nothing of what is in it.
8. Opening, closing, locking and unlocking a bag is told to the room. A blind Runa reads "Someone opens a bag." When Thor puts
   something in a bag she reads nothing.
9. A thing whose name has "$n", "{a^b}" or a colour code in it is shown as it is.
10. `get $n` and `get sword $p` show what was typed.
11. No command puts a thing's short description into a sentence by itself. A test fails if one does, and has the list of those
    who may read it: lists of things, staff commands and the log.

## Tests

- `ThingSentenceTests`: scenarios 1 and 3 to 8, and 10, typed by a player, with another in the room.
- `FindingThingsTests`: scenario 2, the log, and `get` from every bag.
- `ContentInActMessagesTests`: scenario 9. `ActMessengerTests`: who reads an `Answer`.
- `ThingRuleTests`: scenario 11, method by method, since a class that lists things has sentences too.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `ContentInActMessagesTests`, `FindingThingsTests` | They expected "from the a bag", and that a closed bag among several is passed over in silence |
| `ContainerSystemTests`, `GetHandlerIndexedTargetingTests` | `get` and `put` give a list of `Answer`s. The sentences are those above |
| `CastDamageTests`, `CombatTickTests`, `PortalCommandTests`, `RecallCommandTests`, `SkillTargetingTests`, `SkillMessageSenderTests` | What they build is given an `ActMessenger`; what they expect is the same |

## Not this time

- What a blind character reads and finds of things: "something". That is the next job.
- What `drop`, `wear`, `wield`, `hold` and `remove` say of what isn't found.
- Several things in one line, as legacy's "You get a sword, (2) a dagger from a bag."
- What the room and the other side read when a door is opened, closed, locked or unlocked.
- Things looked into while worn, and the longer texts that things have for those who look at them.
- The names in the content files.
