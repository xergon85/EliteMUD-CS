# Spell and skill implementation status

The [shipped catalog](../intents/35-complete-ability-catalog.md) defines all 199
named legacy abilities. Nine spells and seventeen skills are playable. The other
102 spells and 71 skills have planned identities, including Tumble.

The tables cover the 111 named spells and 88 named skills in the legacy catalogs.
Legacy IDs and names come from `spellconst.c`, `constants.c` and `spells.h`.
See the [legacy source index](legacy-skills-and-spells.md) for rule locations.
A legacy catalog entry can represent unfinished or immortal-only content.

- **Playable** means the spell can be cast or the skill has an active gameplay path in the shipped game. Legacy parity is assessed separately.
- **Planned** means the file defines the identity only. Builders can reference it. The game shows a star for proficiency it already restores, such as Tumble.

## Spells

Spell files use legacy spell IDs. The snapshot predates the move to individual files in [#185](https://github.com/xergon85/EliteMUD-CS/pull/185).
The [spell registry](../../src/EliteMud.Application/Spells/SpellRegistry.cs) exposes castable entries
to `cast`. The admin command `skillset` also finds planned and disabled entries. For proposed jobs, see [mechanic coverage](../plans/spell-jobs.md#which-mechanics-cover-the-most-spells).

For planned spells the last column describes **legacy behavior or a porting question**.
Implementation stays empty until the port exists. Check registrations in
`spell_parser.c:998–1207`, amounts and affects in `magic.c:125–877`, and the
[defense audit](legacy-spell-defenses.md) for exceptions. A damage save halves
the amount. “No save” still allows magic resistance. All divisions below use
legacy integer arithmetic. An all-XX row in `spellconst.c:173–304` gives no
class a mortal minimum level.

Durations give the **initial counter** in game hours. A tick at zero removes
the affect (`spell_parser.c:43–67`). Armor starts at 24 and expires on the
25th update. See the [parity check](#spell-parity-check) before copying a spell.

| Legacy ID | Spell | Status | Implementation | Behavior or follow-up |
| ---: | --- | --- | --- | --- |
| 1 | Armor | Playable | Content · `apply_affect` | Timed affect. −20 armor class for 24 in-game hours. |
| 2 | Teleport | Planned | — | Self teleport to a random eligible room. Check origin and destination restrictions. |
| 3 | Bless | Playable | Content · `apply_affect` | Timed affect. +2 hitroll and +5 magic save for 6 in-game hours, with one timer. |
| 4 | Blindness | Planned | — | Already blind → resistance → level → magic save. Blind, −4 hitroll and +40 AC for 2 game hours. |
| 5 | Burning Hands | Playable | C# handler + Lua damage formula | Single enemy. 3d8 + 3 damage. Physical save for half. |
| 6 | Call Lightning | Planned | — | Single-target damage, physical save. |
| 7 | Charm Person | Planned | — | Follower eligibility and Charm-specific save. No general resistance roll. |
| 8 | Chill Touch | Planned | — | Physical save for half damage. Separate magic save shortens the accumulating Strength penalty. |
| 9 | Clone | Planned | — | Named in the catalog without an active spell registration. |
| 10 | Color Spray | Planned | — | Single-target damage, magic save. |
| 11 | Control Weather | Planned | — | Weather change without a character target. See `magic.c:1183`. |
| 12 | Create Food | Planned | — | Create object 7090. Handle a missing prototype. |
| 13 | Create Water | Planned | — | Targets a carried or equipped object. See `magic.c:1225`. |
| 14 | Cure Blind | Planned | — | Remove Blindness by spell ID. Tell the caster if nothing changed. |
| 15 | Cure Critic | Playable | Content · `heal` | Restores 3d8 + 3 HP. |
| 16 | Cure Light | Playable | Content · `heal` | Restores 1d8 + 1 + floor(level / 16) HP. |
| 17 | Curse | Planned | — | Resistance → magic save → level. Check the duplicate −1 hitroll application before porting. |
| 18 | Detect Alignment | Planned | — | Self only. Detect alignment for 12 + level game hours. |
| 19 | Detect Invisibility | Planned | — | Self only. Detect invisible characters for 12 + level game hours. |
| 20 | Detect Magic | Planned | — | Self only. Detect magic for 12 + level game hours. |
| 21 | Detect Poison | Planned | — | Report current poison status immediately. No timed detection buff. All-XX row. |
| 22 | Dispel Evil | Planned | — | Alignment can redirect damage to the caster or protect the target. No save. |
| 23 | Earthquake | Planned | — | Area damage. 2d8 + min(level / 4, 30), no save. |
| 24 | Enchant Weapon | Planned | — | Targets a carried or equipped weapon. See `magic.c:1265`. |
| 25 | Energy Drain | Planned | — | Falls through to Earthquake damage but keeps the magic save. Decide whether to reproduce it. All-XX row. |
| 26 | Fireball | Planned | — | Single-target damage, physical save. |
| 27 | Harm | Planned | — | Single-target damage, magic save. |
| 28 | Heal | Planned | — | Remove blindness silently, then heal 100 + 3d8 HP even if already sighted. |
| 29 | Invisibility | Planned | — | Character path grants invisibility and −40 AC. Check object targeting separately. |
| 30 | Lightning Bolt | Playable | C# handler + Lua damage formula | Single enemy. (2d8 + 4) × floor(min(level, 60) / 4) damage. Physical save for half. |
| 31 | Locate Object | Planned | — | Object lookup by search text. See `magic.c:1301`. |
| 32 | Magic Missile | Playable | C# handler + Lua damage formula | Single enemy. 4d6 + 2 × min(level, 15) damage. Magic save for half. |
| 33 | Poison | Planned | — | Resistance and poison save can negate. Character path applies poison and −2 Strength. |
| 34 | Protection From Evil | Planned | — | Self only. Protection from evil for 24 game hours. Verify which rules consume the flag. |
| 35 | Remove Curse | Planned | — | Remove Curse by source on characters. Check object handling separately. |
| 36 | Sanctuary | Planned | — | White aura for 4 game hours. Combat halves incoming damage before the cap. |
| 37 | Shocking Grasp | Planned | — | Single-target damage, physical save. |
| 38 | Sleep | Planned | — | Level, magic save, Sleep-specific save and resistance. Applies sleep and changes position. |
| 39 | Strength | Planned | — | Add +1 Strength through level 18, +2 above. Recasts add bonuses and average remaining and fresh time. |
| 40 | Summon | Planned | — | World target with eligibility checks and an NPC-only Summon save. Check the mana refund. |
| 41 | Ventriloquate | Planned | — | Named in the catalog without an active spell registration. |
| 42 | Word Of Recall | Planned | — | Self recall. Group Recall reuses the destination behavior. |
| 43 | Remove Poison | Planned | — | Remove Poison by source on characters. Check object handling separately. |
| 44 | Sense Life | Planned | — | Self only. Sense life with duration equal to caster level. |
| 45 | Fly | Planned | — | Flight for 6 game hours. Distinct from hovering. |
| 46 | Infravision | Planned | — | Infrared vision for 12 + level game hours. Compare timed and equipment sources. |
| 47 | Cat Eyes | Planned | — | Self only. Grants the light flag for 15 ticks, distinct from infrared. |
| 48 | Arc Fire | Planned | — | Single-target damage, physical save. Legacy wait is 6 beats. Decide how to round it. |
| 49 | Freeze Foes | Planned | — | Named in the catalog without an active spell registration. |
| 50 | Word Of Healing | Planned | — | Heal 2d8 HP. Legacy allows sitting, which the current spell schema cannot express. |
| 51 | Levitation | Planned | — | Hover for 20 game hours. Distinct from flight. |
| 52 | Warstrike | Planned | — | Single-target damage, magic save. |
| 53 | Identify | Planned | — | Identify a character or an inventory or equipped item. See `magic.c:1617`. |
| 54 | Animate Dead | Planned | — | Validate a corpse before summoning mob 3703. See `magic.c:946`. |
| 55 | Fear | Planned | — | Named in the catalog without an active spell registration. |
| 56 | Fire Breath | Planned | — | Area damage from 0 to max(10, caster HP / 4), magic save. |
| 57 | Gas Breath | Planned | — | Area damage from 0 to max(10, caster HP / 4), poison save. |
| 58 | Frost Breath | Planned | — | Area damage from 0 to max(10, caster HP / 4), magic save. |
| 59 | Acid Breath | Planned | — | Area damage from 0 to max(10, caster HP / 4), poison save. |
| 60 | Lightning Breath | Planned | — | Area damage from 0 to max(10, caster HP / 4), magic save. |
| 61 | Regeneration | Planned | — | Regeneration for 6 game hours. Trace the recovery rule before porting. |
| 62 | Flesh Restore | Planned | — | Heal 2d8 + 1 + level / 16 HP. Uses Cure Light messages. |
| 63 | Shocking Sphere | Planned | — | Single-target damage, magic save. |
| 64 | Flesh Anew | Planned | — | Heal 4d8 + 1 + level / 16 HP. Uses Heal messages. |
| 65 | Instant Wolf | Planned | — | Summon level / 12 + 1 wolves from mob 3094. |
| 66 | Instant Slayer | Planned | — | Summon mob 17010. Reuses Instant Wolf messages. |
| 67 | Vorpal Plating | Planned | — | Ally buff. −30 AC for 12 game hours. |
| 68 | Quick Fix | Planned | — | Heal 1d6 HP. Uses Cure Light messages. |
| 69 | Holy Water | Planned | — | Named in the catalog without an active spell registration. |
| 70 | Mage Gauntlets | Planned | — | Ally buff. +2 hitroll for 6 game hours. |
| 71 | Mystic Shield | Planned | — | Self only. −40 AC for 24 game hours. |
| 72 | Star Flare | Planned | — | Area damage. 5d8 + 2 × min(level, 50), magic save. |
| 73 | Spectre Touch | Planned | — | Physical damage save and separate Strength penalty like Chill Touch. Later registration sets mana to 30. |
| 74 | Phase Door | Planned | — | Named in the catalog without an active spell registration. |
| 75 | Mystical Coat | Planned | — | Self only. −50 AC for 48 game hours. |
| 76 | Death Strike | Planned | — | Level contest chooses target HP + 11 or zero. Magic save still applies. |
| 77 | Ice Storm | Planned | — | Area damage. 6d10 + 10, physical save. |
| 78 | Stone To Flesh | Planned | — | Named in the catalog without an active spell registration. |
| 79 | Mind Jab | Playable | damage effect | In the content-driven damage job. 3d6 + min(level, 20), mental save. |
| 80 | Phase Blur | Planned | — | Self only. −40 AC for 3 game hours. Castable in combat. |
| 81 | True Sight | Planned | — | Named in the catalog without an active spell registration. |
| 82 | Wind Warrior | Planned | — | Named in the catalog without an active spell registration. |
| 83 | Wind Ogre | Planned | — | Named in the catalog without an active spell registration. |
| 84 | Wind Dragon | Planned | — | Named in the catalog without an active spell registration. |
| 85 | Disrupt Illusion | Planned | — | Named in the catalog without an active spell registration. |
| 86 | Mind Blade | Planned | — | Single-target damage, mental save. All-XX row. |
| 87 | Rimefang | Planned | — | Single-target damage, magic save. |
| 88 | Maelstrom | Planned | — | Area damage. 5d20, magic save. |
| 89 | Elemental Summoning | Planned | — | Named in the catalog without an active spell registration. |
| 90 | Gravity Focus | Playable | damage effect | In the content-driven damage job. 1d100 + 100, no save. Standing, explicit target. |
| 91 | Group Heal | Planned | — | Heal before clearing blindness. Costs 40 extra mana per recipient. All-XX row. |
| 92 | Group Recall | Planned | — | Recall with 10 extra mana per recipient. All-XX row. |
| 93 | Improved Bless | Planned | — | Registered but the affect handler is commented out. All-XX row. |
| 94 | Phase Knife | Planned | — | Single-target damage, mental save. |
| 95 | Flame Ray | Planned | — | Single-target damage, physical save. |
| 96 | Psychic Scream | Planned | — | Single-target damage, mental save. |
| 97 | Project Force | Planned | — | Single-target damage, physical save. |
| 98 | Detonate | Planned | — | Single-target damage, physical save. |
| 99 | Phasefire | Planned | — | Single-target damage, mental save. |
| 100 | Drain Life | Planned | — | Heal caster by a quarter of raw damage, capped at 75, before the victim’s magic save. |
| 101 | Shadow Knife | Planned | — | Single-target damage, mental save. |
| 102 | Disintegrate | Planned | — | Damage code exists but registration is commented out in `spell_parser.c:1056`. |
| 103 | Dragon Breath | Planned | — | Area damage. (1d20 + 10) × (min(level, 109) / 5), magic save. |
| 104 | Terrorweave | Planned | — | Single-target damage, mental save. |
| 105 | Elemental Cannon | Planned | — | Single-target damage, magic save. |
| 106 | Unleash Mind | Planned | — | Single-target damage, mental save. |
| 107 | Phantasmal Killer | Planned | — | Single-target damage, mental save. |
| 108 | Water Breathing | Planned | — | Water breathing for 10 + level / 10 game hours. |
| 109 | Clan Recall | Planned | — | Self recall with clan-specific destination rules. All-XX row. |
| 110 | Holy Wrath | Planned | — | Self only. Hitroll scales with caster level for 4 game hours. Check averaging on unequal recasts. |
| 111 | Locate Person | Planned | — | Character lookup by search text. All-XX row. See `magic.c:1338`. |

[Meadow Mend](../vision/content-driven-spells.md#first-job--a-builder-can-cast-meadow-mend)
and [Meadow Ward](../intents/25-armor-and-bless.md) are test fixtures for adding heals and timed
buffs through content. They are outside the shipped catalog.

## Spell parity check

Static comparison on 17 December 2026 of the seven spells at `2dde7cc` and
the damage branch at `ff8334c` against the frozen C source. The branch adds
Mind Jab and Gravity Focus, both shipped in intent 28.
The nine base amounts, save choices where applicable, mana costs and minimum
positions agree with `magic.c:125–339,415–459,526–544` and
`spell_parser.c:998–1084`. Matching the amount alone does not establish parity.

### Healing and recovery

**Fixed since the comparison.** Cure Light and Cure Critic restored HP without
updating position, where legacy calls `update_pos` after healing (`magic.c:461–464`,
`fight.c:159–190`). The character now keeps the two in step whenever HP is
restored, so a new healing spell needs no special case
([regain consciousness](../intents/46-regain-consciousness.md)).

### Class data and improvement

All seven original files differ from the legacy class tables. Examples below
use minimum level / proficiency cap / difficulty. The last column lists classes
with a mortal minimum in C and no eligible row in the port. Armor also adds
magic-user at level 1 where legacy has no mortal minimum.

| Spell | Example class | Port | Legacy | Missing classes |
| --- | --- | --- | --- | --- |
| Armor | Wizard | 1/95/5 | 80/5/1 | Monk, Bard, Druid, Ranger, Paladin |
| Bless | Cleric | 3/95/6 | 10/95/5 | Monk, Knight, Ranger, Paladin |
| Burning Hands | Wizard | 5/95/8 | 4/95/6 | Psionicist, Bard, Illusionist |
| Cure Critic | Cleric | 8/95/8 | 15/95/4 | Monk, Bard, Knight, Wizard, Paladin |
| Cure Light | Cleric | 1/95/5 | 2/95/6 | Monk, Knight, Ranger, Paladin |
| Lightning Bolt | Magic-user | 10/95/10 | 40/85/5 | Bard |
| Magic Missile | Wizard | 1/95/5 | 1/95/8 | Bard |

Read the three arrays in `spellconst.c:177,306,435` at spell ID minus one.
Mind Jab and Gravity Focus match all eligible class rows on the damage branch.
Check each new spell independently before copying a class list.

Changing JSON alone won't change proficiency gains. `SpellCasting.WhyNot`
checks position, known proficiency and mana. `AbilityStore.TryImprove`
uses a cooldown per spell or skill and a roll against proficiency. It never consults
the class cap. Legacy checks eligibility, cap and a shared gain roll
(`act.other.c:52–74`, `spec_procs.c:120–150,202–226`). For example, a
single-class magic-user with Lightning Bolt at 85% can improve in the port.
Keep class data repair separate from deciding how existing characters learn.

### Known differences and boundaries

- [Casting](../intents/06-casting-as-legacy.md#different-on-purpose) deliberately
  defaults friendly spells to self and removes the wait for refused attacks
  and missing targets. Legacy Bless also accepts item targets, but the object
  dispatch is commented out (`spell_parser.c:455–463,1084`).
- [Healing](../intents/20-meadow-mend.md) deliberately preserves excess HP
  after gear changes. Legacy distinguishes partial and full healing in messages.
  The port reports the restored amount. Quick Fix would inherit that difference.
- [Armor and Bless](../intents/25-armor-and-bless.md) renew one timer and
  use fresh bonuses. Legacy joins by location. Equal bonuses agree, but
  recasting Bless with a counter of 2 mutates the shared C duration from
  6 to 4 for hitroll and then to 3 for the magic save. The port gives both 4
  (`magic.c:534–544`, `handler.c:421–449`).
- Damage formulas are prepared before payment and resistance in the port.
  Legacy rolls resistance before damage dice. The port rounds waits to combat
  rounds. Check [spell-specific damage adjustments](legacy-spell-defenses.md#three-different-meanings-of-resistance)
  separately before claiming parity for a spell such as Fireball.

## Skills

The [shipped skill files](../../content/rules/skills/) and character saves
use the legacy skill IDs. Files can move within that directory while
retaining their identity. A character keeps any skill saved under its number,
including planned Hunt 334. [Availability](../intents/36-learned-skills-by-number.md)
is decided separately.

| Legacy ID | Skill | Status | Gameplay path or gap |
| ---: | --- | --- | --- |
| 300 | Stab | Planned | — |
| 301 | Bludgeon | Planned | — |
| 302 | Slash | Planned | — |
| 303 | Chop | Planned | — |
| 304 | Second Attack | Playable | Second attack in a combat round, for players and mobs. |
| 305 | Cook | Planned | — |
| 306 | Spellcraft | Planned | — |
| 307 | Flay | Planned | — |
| 308 | Swim | Planned | — |
| 309 | Dive | Planned | — |
| 310 | Climb | Planned | — |
| 311 | First Aid | Planned | — |
| 312 | Sneak | Planned | — |
| 313 | Hide | Planned | — |
| 314 | Steal | Planned | — |
| 315 | Backstab | Playable | `backstab` command, made by its file: its own roll, then armor, then the weapon's damage times 1 to 5 by level. |
| 316 | Pick Lock | Planned | — |
| 317 | Dual Wield | Playable | Off-hand attack in a combat round, for players and mobs. Requires a held weapon. |
| 318 | Dodge | Playable | Automatic melee defense. |
| 319 | Throw | Planned | — |
| 320 | Disarm Traps | Planned | — |
| 321 | Martial Arts | Planned | — |
| 322 | Critical Hit | Planned | — |
| 323 | Kick | Playable | `kick` command. |
| 324 | Bash | Playable | `bash` command. |
| 325 | Rescue | Playable | `rescue` command. |
| 326 | Third Attack | Playable | Third attack in a combat round, for players and mobs. |
| 327 | Fourth Attack | Playable | Fourth attack in a combat round, for players and mobs. |
| 328 | Parry | Playable | Automatic melee defense. |
| 329 | Berzerk | Planned | — |
| 330 | Two-Handed Weapon | Planned | — |
| 331 | Poison Blade | Planned | — |
| 332 | Battle Tactics | Planned | — |
| 333 | Track | Playable | `track` command finds the next direction toward a named target. |
| 334 | Hunt | Planned | — |
| 335 | Archery | Planned | — |
| 336 | Sail | Planned | — |
| 337 | Appraise | Planned | — |
| 338 | Tumble | Planned | Preserves saved proficiency. Automatic defence and new admin grants are unavailable. |
| 339 | Blindfight | Planned | — |
| 340 | Disbelieve Illusion | Planned | — |
| 341 | Joust | Planned | — |
| 342 | Feign Death | Planned | — |
| 343 | Riding Landbased | Planned | — |
| 344 | Riding Airborne | Planned | — |
| 345 | Disarm Foe | Playable | `disarm` command, made by its file, and 26 mobs' trigger: what the opponent wields ends up on the floor. No class learns it yet. |
| 346 | Fish | Planned | — |
| 347 | Forgery | Planned | — |
| 348 | Stonemasonry | Planned | — |
| 349 | Herbalism | Planned | — |
| 350 | Disquise | Planned | — |
| 351 | Jump | Planned | — |
| 352 | Ventriloquism | Planned | — |
| 353 | Intimidate | Planned | — |
| 354 | Animal Handling | Planned | — |
| 355 | Set Snare | Planned | — |
| 356 | Heroic Rescue | Planned | — |
| 357 | Taunt | Planned | — |
| 358 | Escape | Planned | — |
| 359 | Scout | Planned | — |
| 360 | Spy | Planned | — |
| 361 | Search | Planned | — |
| 362 | Trip | Planned | — |
| 363 | Unfair Fight | Playable | Happens by itself instead of a blow, for players and mobs. No class can learn it. |
| 364 | Headbang | Planned | — |
| 365 | Extra Damage | Planned | — |
| 366 | Vitalize Mana | Planned | — |
| 367 | Meditate | Planned | — |
| 368 | Trade | Planned | — |
| 369 | Mounted Battle | Planned | — |
| 370 | Find Path | Planned | — |
| 371 | Navigate | Planned | — |
| 372 | Circle Around | Playable | `circle` command, made by its file, and nine mobs' trigger: its own roll, then a whole backstab, also in a fight. No class learns it yet. |
| 373 | Pugilism | Planned | — |
| 374 | Vitalize Stamina | Planned | — |
| 375 | Pierce | Planned | — |
| 376 | First To Attack | Planned | — |
| 377 | Tail Lash | Playable | Happens by itself instead of a blow. No class can learn it, and no race or mob has it yet. |
| 378 | Horn Butt | Planned | — |
| 379 | Bite | Planned | — |
| 380 | Kvack Fu | Planned | — |
| 381 | Mend Armor | Planned | — |
| 382 | Repair Weapon | Planned | — |
| 383 | Detect Traps | Planned | — |
| 384 | Claw | Playable | Happens by itself instead of a blow, and can blind for a game hour. No class can learn it, and no race or mob has it yet. |
| 385 | Pounce | Playable | Happens by itself instead of a blow. No class can learn it, and no race or mob has it yet. |
| 386 | Ninjitsu | Planned | — |
| 387 | Adv. Martial Arts | Planned | — |

## Shared gaps

| Area | Current status |
| --- | --- |
| Training | `skills` and `spells` list known proficiencies. Guild training and eligibility are tracked in [#27](https://github.com/xergon85/EliteMUD-CS/issues/27). |
| Mob use | Mobs know the skills of their class and their own ([a mob's skills](../intents/54-mob-skills.md)). They use kick, bash, dodge, parry and the four extra attacks ([one round for everyone](../intents/58-one-round-for-everyone.md)). The [roadmap](../roadmap.md) tracks AI selection of skills and spells as future work. |
| Item spell activation | Imported items can reference spells. Potion and scroll activation are unimplemented. See the [spell vision](../vision/content-driven-spells.md#where-casting-and-drinking-meet) for the proposed invocation path. |
| Content-driven damage | Burning Hands, Lightning Bolt and Magic Missile use C# spell handlers. Their migration to a reusable damage effect is proposed under [#31](https://github.com/xergon85/EliteMUD-CS/issues/31). |
