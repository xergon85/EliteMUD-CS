# An administrator can set an online character's proficiency in a spell or skill

## Why

An administrator could cast Magic Missile by number, yet `setskill` couldn't grant
Track, an active skill. Both `setskill` and `setspell` changed only the administrator's
own character. An administrator should be able to give Thor 75% in Second Attack or
Tumble with one command, and trust that he keeps it after reconnecting.

## Shape

`skillset <online-player|me> <ability> <proficiency>` replaces both commands.

```
> skillset Thor "second attack" 75
You set Thor's second attack to 75% (was 0%).
> skillset thor tumble 75
You set Thor's tumble to 75% (was 0%).
Warning: tumble is planned, so nobody can use it for now.
```

- `AbilityLookup` finds one entry in the skill and spell catalogues by number, slug or
  full name, in any case. The entry has an `AbilityId`, so the command never asks for
  the kind. Another ability in the content needs no change here.
- `WorldPopulation.FindPlayer` finds a player in the game by full name, in any room.
- `ProficiencyGrants` sets the proficiency, asks for a save and logs who changed what,
  from which value to which.
- `ContentLoader.AbilityClashes` finds abilities that share a number, name or slug. The
  server doesn't start with one, and `--validate` names every file.

## Choices

- **The account decides, not the level.** A level 5 administrator can change a level 30
  character. The check stays in `CommandRouter`, for all admin commands.
- **Only `me` means the caller.** Names have at least three letters, so nobody can be
  called that. `self` is an ordinary name.
- **Only players in the game.** One who has left and is still being saved isn't found,
  since the change could miss that last save.
- **Saved at once, as in legacy** (`modify.c`, `save_char`). The command sets
  `SaveRequested`, and the next tick saves and retries. It can't wait for the save: it
  holds `GameStateGate`, which the save needs.
- **A grant ignores class limits.** Learning and using an ability keep their own rules.
- **A quote inside a quoted name is written twice,** so any name can be typed:
  `skillset thor "Dragon's ""Breath""" 75`. A space must follow the closing quote.
- **Planned and disabled abilities can be set,** with a warning that goes by the status.
  An active spell whose effects don't bind gives no warning here; `--validate` reports it.
- **Clashes stop the server.** Files that clashed within a kind used to be left out, and
  clashes between a skill and a spell weren't checked. The shipped files have none.
- **The clash check and the lookup use the same texts** (`AbilityLookup.Texts`), so they
  can't disagree about what is the same name.
- **The player is told nothing.** The confirmation and warning go to the administrator.
- **`ProficiencyGrants` is in `Progression`,** since commands may not depend on
  `PlayerState`.

## Different on purpose

- Legacy clamps the number and can read a typo as 0. Here anything but a whole number
  from 0 to 100 is refused.
- Legacy refuses targets of a higher level, edits offline characters and accepts the
  start of an ability's name. Here the level doesn't matter, the player must be online
  and the name must be complete.

## Tests

- `SkillsetCommandTests`: targets, access, lookup, refusals, warnings and the log.
- `SkillsetPersistenceTests`: saved by the next tick and kept after reconnecting.
- `OneSessionTests.ASkillsetGrant_...`: the same on the real server, with its own tick loop
  running and a login over a socket.
- `SkillsetAbilityClashTests`: clashes within and across kinds, and startup.

## Not this time

Naming rules, telling the player, a silent form, roles and permissions, offline editing,
bulk grants, `skillclear`, removing aliases from skill files, player command aliases, the
save format, combat triggers and new ability behaviour.
