# Intent 4: bash is one command

## Why

> the intent is for it to behave as legacy

## What

`bash` is declared twice. `BashCommandHandler` in Server handles doors only, and wins; `BashSkillExecutor` in
Application is never reached, so `bash <mob>` never works. It becomes one command:

- A command is what someone typed and meant. An action is something a character does in the world. A skill is how good
  a character is at something.
- `BashCommand` is one file in Application, in the new style. It finds the target.
- The attack is a separate action that doesn't know about commands or typed text: `BashSkillExecutor`, without its
  `[Command]` attribute. Checks every attacker must pass (such as having a shield) belong to the action, so a future mob
  attacker can't skip them. "Who do you mean?" belongs to the command.
- Breaking a door stays inside `BashCommand`, without a class of its own.
- No bash rules are left in Server.
- Actions and commands take an `ICombatant`. Nothing is added to `player-only-types.json`; it shrinks.

The legacy reference is `do_bash` (act.offensive.c:484) and `find_door` (act.movement.c:372).

## Not this time

- Mobs bashing. They have no skills yet (#72), so a mob that tries gets a short refusal, not a crash.
- `kick` and the other attacks.
- A rule that a skill can't be a command. Christoffer decides that after seeing this PR.

## Scenarios (agreed with Christoffer)

1. **Character first.** I have a shield and type `bash guard`. Either the guard is knocked down, or I am. If both a
   character and a door match the name, the character is chosen. Without a shield, I'm told I need one.
2. **Then a door.** Nobody in the room matches, and I'm not fighting. `bash gate` (or `bash gate north`) breaks the
   door, or I bounce off and get hurt, with legacy's rules and messages, and the room sees the door break. `bash north`
   alone doesn't find a door, as in legacy, unless the door is named that.
3. **Fighting wins.** I'm fighting the guard and type `bash north`. I bash the guard, not the door.

## Decisions

- Dec 11, 2026: `bash` finds a door strictly as legacy does, by its name, instead of a direction being enough.
  Christoffer chose this when scenario 2 and legacy turned out to disagree. `open`, `close`, `lock` and `unlock` still
  accept a direction alone.
