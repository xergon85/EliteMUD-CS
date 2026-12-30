# Something in your hands: a blind character and things

## Why

Runa is blind. She finds nobody by name and reads "Someone hits you hard.", but `get sword` still finds the sword on the floor,
`inventory` lists all she has, and she reads "You drop a long sword." In legacy a blind character finds no thing by name, and
what is in their hands is "something".

## Shape

```
  Runa types:  get sword
                    │
                    ▼
     things.SeenBy(runa).OnTheFloor ──► Eyes: does she see it? ──► Sight: the reasons (blind)
                    │                        ▲
                    ▼                        │ what does she call it?
          nothing to find                    │
                                       ActMessenger ◄── "You drop $p."
                                             │
                                             ▼
                                   "You drop something."
```

```csharp
eyes.See(sword)                    // the same two questions as for characters
eyes.Name(sword)                   // "a long sword", or "something"

things.Around(runa).Carried        // all there is
things.SeenBy(runa).Carried        // only what she can see: the same three places, in the same order
```

- **`Eyes` answer for things too,** and only they have the word "something".
- **`ISightRule` has a second `CanSee`,** about a thing. A reason can be the viewer's, as being blind is, or the thing's own.
- **`ThingsAround` stays one class.** It is given the eyes, or none for all there is.
- **`ActMessageService` asks the reader's `Eyes`** for `$p`, `$P` and `$o`.

No command asks whether anyone is blind. It says which of the two it looks through:

| She types | Looks through | She reads |
|---|---|---|
| `get`, `put`, `open`, `close`, `lock`, `unlock`, `enter`, `activate`, and `drop`, `wear` and `remove` with a name | What she sees | What each says today for a name that isn't there |
| `get all` | What she sees | There doesn't seem to be anything you can get here. |
| `drop all`, `wear all`, `remove all` | All there is | You drop something. |
| `wield sword`, `hold torch` | All there is | You wield something. |
| Having the key, for a lock or a portal | All there is | What it says today |

`all.sword` is a name too. `drop`, `wear` and `remove` take both, and share the choice in one place, `Things.Meant`.

**Disarm.** Its file is unchanged. Whoever asks a skill `WhyNotOn` hands it what the user sees the victim wield, which `Things`
finds. Neither the skill nor what it requires asks about sight, and it holds for the command and for a mob's trigger.

**Doors** are found by their direction or name, as before.

## Choices

- **As in legacy in every command,** also where it is odd: `wield sword` works blind and `wear helmet` doesn't. The owner decided
  it for `wield` and `hold`.
- **Being blind is the only reason yet.** An invisible thing will be one more, the thing's own, so things are asked about apart
  from characters.
- **The refusals keep their texts.**
- **An empty `inventory` or `equipment` says what legacy says,** to someone who sees too. Otherwise a blind Runa's full bag and an
  empty one would read differently.
- **`equipment` says that something is there, slot by slot.** `inventory` says "Nothing." also when she carries a lot.
- **A mob that collects things picks up only what it sees** (`MOB_CAN_GET_OBJ`, utils.h:387).
- **What someone else wears is left out when she can't see it,** in `look thor` and `examine thor`, where her own `equipment` says
  "Something." As in legacy (act.informative.c:518-541). The rows go slot by slot, for a mob too.
- **`activate` notices the name first,** as in legacy (act.movement.c:791), so it can tell a name that is there from one that
  isn't.

## What players notice

Someone who sees reads these two differently, and nothing else:

| | Now reads |
|---|---|
| `inventory` with nothing | "You are carrying:", and "Nothing." on a line of its own |
| `equipment` with nothing | "You are using:", and "Nothing." on a line of its own |

## Scenarios

Runa is blind. She carries a long sword and a helmet, and wears a ring. Another sword lies on the floor.

1. `inventory` reads "You are carrying:" and "Nothing."
2. `equipment` reads "You are using:" and "Something." at the finger, with a row for each slot she uses.
3. `get sword`, `drop sword`, `wear helmet`, `remove ring`, `put sword bag`, `open bag`, `drop all.sword` and `drop 2.sword` each
   say what they say for a name that isn't there, and nothing moves.
4. `get all` finds nothing. `drop all` reads "You drop something." once for each thing, and `wear all` and `remove all` work the
   same way.
5. `wield sword` reads "You wield something.", and the second time "You're already wielding something." `hold` works too.
6. By a portal, `enter circus` reads "There is no circus here that you can enter.", and `activate circus` "You can't seem to
   activate the circus..."
7. With the key she can `open`, `lock` and `unlock` a door by its direction as before.
8. Thor opens a chest: "Someone opens something." He drops a sword, and she reads nothing. A portal closes: "Something closes
   mysteriously."
9. She types `disarm`: "Someone isn't wielding anything." The orc keeps its weapon, and she pays nothing. It works when she sees
   again.
10. A blind orc disarms nobody, and a blind mob that collects things leaves what is on the floor. Both do it again when they see.
11. Thor, who sees, reads exactly what he read before, but for the empty `inventory` and `equipment`. He reads what Runa drops by
    its name.
12. Her sight comes back between two commands, and the next one finds everything.
13. A made-up reason that hides one thing, a cloak, is added to the list. Thor finds his sword and not the cloak, and reads
    "something" for it, with no other change.

## Tests

- `EyesTests`: seeing and naming a thing, for a player and a mob, and a reason that hides only one.
- `ThingsTests`: `SeenBy` in the three places, for a player and a mob, blind and seeing; the order of what is left; what a victim
  wields.
- `BlindAndThingsTests`: scenarios 1 to 8 and 11 to 13 with real commands, a row for each command that takes a name.
- `BlindAndThingsTests` also has what is read of what someone else wears.
- `DisarmCommandTests` and `MobAiServiceTests`: scenarios 9 and 10.
- `ActMessengerTests`: `$p`, `$P` and `$o` for a reader who is blind and one who sees.
- `SightRuleTests`: `Things` is on the list of who uses `Sight`.
- `ThingRuleTests`: who looks through `Around`, with the reason for each. A new command that isn't on the list fails it.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `InformationCommandTests`, `MobCommandTests` | The words for an empty `inventory` and `equipment` are legacy's |
| `ThingSentenceTests` | A blind Runa read the names of a bag that is opened and a portal that closes. Now it is "something" |
| `ThingRuleTests` | `inventory` gets its list from `Things`. `Eyes` read a thing's name, instead of `equipment` and what fills in a text |
| `SightRuleTests` | Three helpers use `Sight`, not two |
| `CarriedItemsTests`, `ContainerSystemTests`, `GetHandlerIndexedTargetingTests`, `PortalCommandTests`, `RecallCommandTests`, `SkillTargetingTests`, `LevelDisplayTests`, `LinklessTests`, `SkillMessageSenderTests`, `CastDamageTests`, `CombatTickTests`, `DamagePathTests`, `KillExperienceIntegrationTests` | What they build is given a `Sight` or `Things`; what they expect is the same |
| `ActMessengerTests`, `VisibleTests`, `SightTests`, `EyesTests` | Their made-up reasons answer for things too |

## Not this time

- Invisible things, dark rooms and hidden ones. What is inside a bag isn't asked about yet: someone blind can't find the bag, but
  a thing with a reason of its own would still show in one.
- Whether a mob can carry what it takes, and telling the room of it.
- `give`, `eat`, `drink`, `quaff`, shops, and spells on things.
- Refusals that differ from legacy's words, such as "You don't have that."
- Blindfight.
