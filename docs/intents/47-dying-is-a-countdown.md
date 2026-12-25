# Dying is a countdown to death, and quitting is no way out

Part of #69, which stays open for `NO_QUIT` rooms and the item cap.

## Why

Thor was at -4 HP and the troll was still hitting him. He typed `quit`, read "Goodbye!", and logged in
again standing. `quit` was refused while he was healthy and fighting, but worked once he was nearly
dead, because someone that badly hurt has no opponent any more. If the troll walked away instead,
nothing happened at all: he lay there until someone healed or killed him, or the idle count took him out
of the game, and then too he logged in standing. Now dying means what the game tells him, "will slowly
die, if not aided": he has a few minutes, and only help gets him out of it.

## Shape

**A dying player loses hit points every game hour** (75 seconds), where a stunned one recovers:

| Position | Hit points | Each game hour |
|---|---|---|
| Stunned | 0 to -2 | Recovers |
| Incapacitated | -3 to -5 | Loses 1 |
| Mortally wounded | -6 to -10 | Loses 2 |
| Dead | -11 or less | |

From -3 that is six game hours, about 7 minutes. `GameTickService` deals it with `CombatDamage.HurtSelf`.

| | Thor reads | The room reads |
|---|---|---|
| Each hour | "You lie on the ground suffering from bleeding wounds..." | "Thor lies immobile on the ground, suffering..." |
| The hour he dies | "You can only lie still as the last heartbeat ebbs..." | "Thor suffers from blood lack, and the lack of a beating heart..." |

Then come the lines that follow any damage, or those of a death. The room is the one he lay in, though he
is in the temple by then.

**The ways out are closed:**

| Way out | Below stunned |
|---|---|
| `quit` | "You die before your time...", and he dies as by anything else: corpse, penalty, and awake in the temple, still playing |
| `recall`, `enter` | Refused with `PositionCheck`: "You are in a pretty bad shape, unable to do anything!" |
| The idle count | He may go to Limbo, bleeding, but doesn't leave the game until he is helped or dead |
| Logging in with 0 HP or less | He has 1 HP and stands |

**Whoever was fighting someone who dies stops,** however they died (`PlayerDeath`).

## Choices

- **A countdown to death, like legacy.** The other way was a safe wait for help. The owner chose the
  countdown.
- **`quit` kills, as in legacy, instead of being refused.** It is a way to end it when nobody comes. It
  takes just enough hit points, since a corpse looks worse the further below 0 they were.
- **`quit` asks whether he is dying before it asks about a fight.** A mob that attacks someone lying there
  is their opponent until its first hit. Legacy asks for the fighting position, so it has the same result.
- **He wakes up in the temple and is still playing,** as after any other death here. In legacy both `quit`
  and death lead to the main menu, so the question never comes up there. The owner chose what is simplest
  now, since the menu is to be added later and brings legacy's behaviour for every death.
- **`recall` and `enter` ask for standing, as in legacy.** This also stops someone who sleeps, rests or
  sits, and `enter` in the middle of a fight. `recall` keeps its own answer in a fight. The other commands
  wait for the command table (#124), since none of them gets anyone away.
- **The game hour decides, not the character or combat.** Restoring hit points and damage know nothing
  about the countdown.
- **The idle count leaves the dying in the game.** Bleeding nearly always ends first, but not after a long
  fight in a god room, which nobody is moved out of, or with cures that keep him just alive.

Legacy: the hour `limits.c:592-610`, the lines message 499 in `lib/misc/messages`, quitting `do_quit` in
`act.other.c`, logging in `reset_char` (`db.c:3082`), the positions `interpreter.c:213` and `:284`.

## Tests

- `DyingTests`: the countdown (scenario 1), bled to death (2), rescued (3), quitting (4), no other way
  out (5) and without a connection (6).
- `CharacterMapperPersistenceTests.Load_AfterBeingSavedDying_GivesOneHitPoint` (7).
- `QuitCommandTests`: the stunned, with and without an opponent (4).

### Changed

- `RegainConsciousnessTests.AGameHour_LeavesTheseAsTheyWere` said that -4 and -8 stay as they are. Only
  110 is left, as `AGameHour_LeavesSomeoneAboveTheirMaximumAsTheyWere`.

## Not this time

The main menu after `quit` and death, and coming back from a death with 1 HP (parked). `NO_QUIT` rooms and
the item cap (#69). First aid. Which other commands a dying player can use, and casting while standing in a
fight (#124, #134). Poison. Dying mobs, since ours are alive or dead.
