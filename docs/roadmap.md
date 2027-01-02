# EliteMUD roadmap

**Goal** — A player can start at level 1, explore, fight, learn and keep advancing
in a world that feels like the original EliteMUD.

## Current focus

Give builders more ways to create spells by editing content. A builder can already
copy Cure Light, give it a new number, name and healing formula, and cast the new
spell without recompiling. [Meadow Mend](intents/20-meadow-mend.md) demonstrates
this with a disposable copy of the spell file.

[Armor and Bless](intents/25-armor-and-bless.md) extend that approach to timed bonuses.
The Meadow Ward test copies Bless, changes the bonus and exercises renewal, expiry
and restoration from a save before the first cast after startup.

[Spell content validation](intents/26-spell-content-validation.md) makes rejected
spells visible at startup and in `--validate`. [Individual spell files](intents/27-individual-spell-files.md)
give each spell a file of its own under `content/rules/spells/`, so a builder copies or
moves one spell without touching the others.

A builder can also write a [damage spell](intents/28-content-driven-damage.md) and choose its saving
throw, or none. Mind Jab and Gravity Focus came back from the original game this way, with
no code of their own. The [next spell mechanic](vision/content-driven-spells.md#pick-up-here) is open.

The [next proposed class job](plans/spell-jobs.md) applies the same discovery
rules to class files.

## Where we are

Based on work through [damage in spell content](intents/28-content-driven-damage.md).

| Area | What works | What's missing |
| --- | --- | --- |
| Getting started | Connect over Telnet, create a character, use aliases and chain commands. Input waits while a character recovers. | In-game `help` and `commands` so a new player can find their way. |
| Characters | Earn XP, gain levels, improve abilities and receive titles. | Class training at guildmasters, starting equipment and more race-specific choices. |
| Exploration | Travel between rooms, use doors and portals, fight mobs and recover gear from corpses. | Zone resets that give mobs their loot and fill containers. |
| Equipment | Wear gear, use nested containers and inspect the bonuses contributing to a stat. Strength, dexterity and level [limit what you can carry](intents/77-how-much-you-can-carry.md). | Item restrictions and consumables. |
| Combat | Fight over multiple rounds, use skills, flee, die and return to play. | More legacy skills, group combat and shared rewards. |
| Magic | Cast attacks, cures and timed buffs. Characters can resist magic, hear magic words and lose buffs as time passes. | More ways to combine effects, harmful spells that last, area spells and utility magic. |
| Mobs | Wander, pursue enemies, help allies and scavenge. Shared character actions work for mobs. | AI that chooses and uses learned skills and spells. |
| Other players | Talk in a room, send private messages and use public channels. | Groups, socials, clans, boards and mail. |
| Accounts and saves | Select characters, save progress and return with equipment, proficiencies and active affects. A second login takes over the live character, and one who loses the connection stays in the world. Idle characters go to safety and then leave the game. Quitting and [dying](intents/49-death-leads-to-the-main-menu.md) lead to the [main menu](intents/48-back-to-the-main-menu.md), to play again or as someone else. | Legacy's limits on quitting, and the main menu's planned choices: a description and a plan. |
| Building and running | Import the legacy world, validate content, reset zones manually and use admin commands for testing. | Immortal permissions, in-game building tools and live reload. |

### What builders can change today

- Define a healing spell using [numbers or Lua formulas](vision/content-driven-spells.md#numbers-and-formulas).
  The loader checks the fields each effect declares.
- Make a [spell that hurts one enemy](content-schema.md#spells), with its own damage formula and saving throw.
- Give equipment a [bonus to a modifiable stat](vision/content-driven-spells.md#replacing-affectlocation).
  Developers can [add a stat](vision/content-driven-spells.md#registration-options) without assigning a legacy location code.
- Copy a spell's file into any folder under `content/rules/spells/`, give it a fresh number and name,
  and cast it. Moving or renaming a file keeps learned spells and active buffs; a broken file leaves
  only that spell out, and `--validate` names the file and field.
- Adjust Armor or Bless and have returning characters use the current
  definition for the time they had left. [Active affects](vision/content-driven-spells.md#source-and-origin)
  keep the source and origin together. Both Bless bonuses share one timer.

## What comes next?

The [formula jobs](plans/spell-jobs.md#formula-safety) stop runaway formulas
and reject invalid numbers before integer conversion. Legacy skill IDs now match the content and saves, and skills
are split into individual files ([#31](intents/31-legacy-skill-ids.md), [#32](intents/32-individual-skill-files.md)).
The [complete ability catalog](intents/35-complete-ability-catalog.md) covers every named legacy spell and skill.
Each class file lists what the class teaches, by slug ([#67](intents/67-class-says-what-it-teaches.md)); the rest of the
[class migration](plans/spell-jobs.md#class-migration-and-training) is still to come.
[Training rules](plans/class-training.md) explain what a guildmaster charges
and why a character can know a spell they cannot currently practice.

The order after the next content jobs is open. Two questions matter for a
playable game from level 1.

**Can I trust the game to keep my character?** The [session and saving review](reports/architecture-review-2026-11-15.md#f2-one-live-character-per-login-and-saving-behind-a-port)
identified risks around concurrent logins and queued saves. A second login now takes
over the live character, and quitting and immediately reconnecting brings back the same
one ([one session](intents/38-one-session.md)). A character stays in the world after a lost
connection ([linkless](intents/44-linkless.md)), leaves it when idle for long, and only goes offline
once saved ([idle and leaving](intents/45-idle-and-leaving.md)). Legacy's limits on quitting remain
([#69](https://github.com/xergon85/EliteMUD-CS/issues/69)).

**Is there a reason to keep exploring?** A player should be able to defeat a mob,
find its intended loot, open a stocked chest and return after the area resets.
Door resets work. Giving items to mobs, putting them in containers and removing
objects during a reset remain unfinished. A malformed zone file can also leave
rooms accessible without a zone to reset.

## Longer-term goals

- **Learn a class.** Discover available skills and spells, practise them and see
  new options open up with each level.
- **Adventure together.** Follow a leader, assist in combat, talk to the group
  and share experience.
- **Live off the world.** Buy and sell goods, use potions and scrolls, find food
  and drink, and take on quests.
- **Build and operate a live world.** Give builders tools to check and publish
  changes safely, manage permissions and diagnose problems during play.

Work on the web account page is paused. Login and password recovery on the web
remain separate from the playable Telnet experience.

## Further reading

- [How the game fits together](architecture.md#how-the-game-fits-together) and [how to run it](../README.md)
- [Content formats](content-schema.md) and [design ideas](vision/)
- [Implementation plans](plans/) and [decisions behind past work](intents/)
- [GitHub Issues](https://github.com/xergon85/EliteMUD-CS/issues) for individual tasks and bugs

<!-- Update the current focus and affected rows when capabilities change. Keep history in Git. -->
