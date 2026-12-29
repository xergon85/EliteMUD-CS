# Someone hits you: who a blind character can see

## Why

Runa has been clawed and is blind. `look` shows her nothing, but every line still tells her who is there: "An orc hits you
hard." She can `kill orc`, and a blind mob attacks whoever walks in. In legacy she reads "Someone hits you hard.", finds nobody
by name, and a blind mob notices nobody.

Legacy: `CAN_SEE` and `PERS` in utils.h, and `act()` with its `hide_invisible` in comm.c, which leaves a line out for whoever
can't see the one it is about.

## Shape

```csharp
public sealed class Sight(IReadOnlyList<ISightRule> inOrder)
{
    public Eyes Of(ICombatant reader)
}

public sealed class NotBlind : ISightRule   // the only reason so far

var eyes = sight.Of(runa);
eyes.See(orc)     // yes or no; always yes for herself
eyes.Name(orc)    // "an orc", "someone" if she can't see it, "you" for herself
```

`Sight` keeps the reasons, as `AttackRules` keeps its own: a new one is one class and one line in the list. `Eyes` belong to one
reader, a player or a mob, and only they have the word "someone". Whoever asks gets yes or no, never why.

Two helpers ask them, and nobody else has to remember to:

```csharp
act.RoomSees(thor, "$n rests.");             // left out for whoever can't see him
act.RoomIsTold(thor, "$n sits down.");       // "Someone sits down."

visible.InRoom(runa).Mobs                    // only those she can see
visible.InGame(runa).Players
```

- **`ActMessenger` sends every line.** It hands the reader's eyes to what fills in the text, which asks them only for names.
- **`Visible` says who is there,** for a player or a mob, in a room or in the whole game. How a name is matched, in which order,
  who is preferred and what is answered stays with each that looks. Things can come the same way later.

`Attack`, `AttackStarter` and `CombatRound` keep a `Sight` until a later job: an attack remembers whether the victim saw the
attacker when it began. An architecture test has the list of who may.

| What | When she can't see them |
|---|---|
| `$n` and `$N` in a line | "someone" |
| A line about something that is only seen | She doesn't read it |
| `TargetFinder`, for `kill`, `bash`, `cast` and every skill's word, and `rescue` | They aren't found |
| `consider` and `track`, among mobs | They are passed over in the search |
| `who` and `tell`, wherever the others are | They aren't listed, and aren't found |
| A mob that attacks on sight, or remembers someone | It doesn't notice them |

A line says itself whether it is only seen, where it is written. In a command the method says it, and a `SkillMessage` has a yes
or no, `OnlySeen`. In a skill's file: `"room": { "onlySeen": "$n easily circles around $N." }`, alone or in a list, and in an
`afflict`'s `messages` too, where each line of a list is sent by itself. A line that says nothing there is told, with
"someone". One that is only seen is about the first it names, `$n` or `$N`, or the one who acts if it names neither.

**Only seen:** standing up, resting, going to sleep and waking up; panicking and fleeing, scrambling to one's feet, panting for
breath; getting and dropping things; wearing, wielding, holding and taking off; activating a portal, going into one and coming
out of one; someone stunned, incapacitated, mortally wounded or dead, and coming round; losing one's link, reconnecting, a
connection that takes over another, going into the void and coming back; both of circle's lines for the room, disarm's, the
first of bash's, and claw's "$N flails around blindly!"; "$n's spell fails to affect $N."

**Told, with "someone":** every blow and every other line of a skill or a spell; `say`, `emote`, `recall`, `gossip` and `shout`;
sitting down, bashing a door, being rescued, hitting oneself; the death cry; a dying character's hour; and "'Hey!  You're the
fiend that attacked me!!!', exclaims $n."

## Choices

- **Characters first, things later.** She still reads what a thing is called, and finds things by name.
- **Being blind is the only reason yet.** Invisible, hidden and dark come with their own jobs, one class each.
- **As in legacy in every line,** also where it is odd: resting is only seen, and sitting down is told.
- **The one a line is about always reads it.** Whoever hits, or heals, someone they can't see reads the lines of their own blow
  and the experience, but not that the other is dead, stunned, flees or comes round.
- **"Someone" is still he or she.** "$s", "$m" and "$e" are as before.
- **`reply` never asks,** and whoever is told something reads the teller's name. `tell` finds nobody.
- **A fight goes on.** The opponent isn't looked for, so `kick` without a name still works.
- **A mob that is already on someone's track walks it to the end.** It sets out on none while it is blind.
- **Two pairs of methods.** `RoomSees` and `RoomIsTold` begin every line with a capital. `OthersSee` and `OthersAreTold` keep the
  small letter of a name such as "thor", as those lines always have. Nothing stops a player from having such a name, so one pair
  would change what is read: "thor sits down.", but "Thor drops a sword."
- **What was seen when it happened counts.** The claw that blinds her has its name, and the blow that kills her while she is
  blind hasn't, though the lines are sent when the blindness has come or gone.

## Scenarios

1. An orc hits blind Runa: "Someone hits you hard." Her own blow reads "You hit someone hard." Freya, who sees, reads both names.
2. Two others fight: "Someone hits someone hard."
3. Blind, she types `kill orc`, `kick orc`, `cast 'magic missile' orc` and `rescue thor`, and each says what it says for a name
   that isn't there. So do `consider orc`, "Consider killing who?", and `track orc`, "You can't find a trail to 'orc'." `kick`
   without a name kicks the one she fights.
4. She can name herself: `cast 'cure light' runa` works.
5. Thor stands up, drops a sword or leaves through a portal, and she reads nothing. When he sits: "Someone sits down."
6. Thor says "hello", and she reads "Someone says, 'hello'." `emote waves` reads "Someone waves". What he typed is shown as he
   typed it, also with `$n`, `$t`, `{a^b}` or a colour.
7. The orc dies. Runa, who killed it blind, reads her own lines and "Your blood freezes as you hear someone's death cry.", but
   not that it is dead.
8. An aggressive mob that is blind attacks nobody, and attacks when it sees again. So does one that remembers Thor, and it
   doesn't look for him in other rooms either. One that is blinded while it is on a trail walks it to the end, as in legacy
   (mobact.c:166), and attacks nobody there.
9. A blind mob in a fight fights on, and others help it as before.
10. When sight comes back, everything reads as before from the next line.
11. Thor gossips "hi", and blind Runa in another room reads "Someone gossips, 'hi'"; so with `shout`. He tells her something, and
    she reads his name. She can `reply`, but `tell thor hi` says "No such player around." `who` lists only her, and counts 1.
12. Everyone who can see reads exactly what they read before, in every line of the game.
13. Circle, disarm and bash: a blind watcher doesn't read the lines that are only seen, and reads the rest of bash with
    "someone". The one who does it and the victim read all of theirs.
14. `onlySeen` for the attacker or the victim, without text, or with another field beside it is reported at its place, also in an
    `afflict`'s `messages`, and the skill is left out. So is an empty list for the `room`, and a wrong line in one.
15. A made-up second reason is added to the list: names, finding, `who` and mobs follow it with no other change.

## Tests

- `EyesTests`: the two questions by themselves, for a player and a mob, with a second reason, and with what was seen earlier.
- `VisibleTests`: a player and a mob who look, blind and seeing, in the room and in the whole game.
- `SightRuleTests`: only the two helpers, and the three that begin an attack, use `Sight`.
- `SightTests`: scenarios 1 to 11 and 13 to 15.
- Scenario 12: the tests there were of what is read, unchanged but for how the messages are built.
- `ActMessengerTests`: what the room sees and what it is told, and whom a line that is only seen is about.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `ActMessengerTests` | `BroadcastToRoom` with a finished text is gone: it couldn't leave out the name. `OthersAreTold` takes `$n` and what was typed apart. `ToNotChar` is `RoomSees` or `RoomIsTold` |
| `DamageTypeMessageTests` | The formatter gives a line with `$n` and `$N`, since the name depends on who reads it |
| `ChannelCommandTests`, `CharacterIdTests`, `SexTests`, `TellReplyCommandTests` | Say, emote, gossip, shout and tell are given what the messages go through |
| `AttackTests`, `CastDamageTests`, `CombatTickTests`, `ConsiderCommandTests`, `TrackSkillExecutorTests`, `DamagePathTests`, `DamageUseTests`, `DeathAndMissTests`, `IdleCharactersTests`, `KillExperienceIntegrationTests`, `LinklessTests`, `SkillTargetingTests`, `TargetFinderTests`, `WorldPopulationTests` | What they build is given a `Sight` or a `Visible`; what they expect is the same |
| `player-only-types.json` | Say, emote, gossip and what fills in a text don't need a player any more |

## Not this time

- Things: "something" instead of a sword, and getting, dropping or wearing what one can't see.
- Blindfight, which helps a blind fighter.
- Being invisible or hidden, and dark rooms. The job that adds invisible has one line to look at: claw's "$N flails around
  blindly!" is about the victim here, the first it names, and legacy asks about the attacker (fight.c:1207). While being blind
  is the only reason, the same people read it.
- Mobs that are blind by their file.
- Walking in and out, which nobody is told of yet.