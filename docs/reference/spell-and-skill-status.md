# Spell and skill implementation status

The shipped files define nine active spells, eleven active skills and one
planned skill. The tables start from the implementation inventory at `ec4c342`
and include the [ability catalog](../intents/34-ability-catalog.md) change for Tumble.
Mind Jab and Gravity Focus became playable in [intent 28](../intents/28-content-driven-damage.md).

The tables cover the 111 named spells and 88 named skills in the legacy catalogs.
Legacy IDs and names come from `spellconst.c`, `constants.c` and `spells.h`.
See the [legacy source index](legacy-skills-and-spells.md) for rule locations.
A legacy catalog entry can represent unfinished or immortal-only content.

- **Playable** means the spell can be cast or the skill has an active gameplay path in the shipped game. Legacy parity is assessed separately.
- **Planned** means the file defines the identity only. Existing practice remains visible and the ability is unavailable.
- **Unported** means the shipped game has no playable entry for that legacy spell or skill. Import labels and item references can still exist.

## Spells

Spell files use legacy spell IDs. The snapshot predates the move to individual files in [#185](https://github.com/xergon85/EliteMUD-CS/pull/185).
The [spell registry](../../src/EliteMud.Application/Spells/SpellRegistry.cs) exposes castable entries
to `cast` and `setspell`. For proposed jobs, see [mechanic coverage](../plans/spell-jobs.md#which-mechanics-cover-the-most-spells).

For unported spells the last column describes **legacy behavior or a porting question**.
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
| 2 | Teleport | Unported | — | Self teleport to a random eligible room. Check origin and destination restrictions. |
| 3 | Bless | Playable | Content · `apply_affect` | Timed affect. +2 hitroll and +5 magic save for 6 in-game hours, with one timer. |
| 4 | Blindness | Unported | — | Already blind → resistance → level → magic save. Blind, −4 hitroll and +40 AC for 2 game hours. |
| 5 | Burning Hands | Playable | C# handler + Lua damage formula | Single enemy. 3d8 + 3 damage. Physical save for half. |
| 6 | Call Lightning | Unported | — | Single-target damage, physical save. |
| 7 | Charm Person | Unported | — | Follower eligibility and Charm-specific save. No general resistance roll. |
| 8 | Chill Touch | Unported | — | Physical save for half damage. Separate magic save shortens the accumulating Strength penalty. |
| 9 | Clone | Unported | — | Named in the catalog without an active spell registration. |
| 10 | Color Spray | Unported | — | Single-target damage, magic save. |
| 11 | Control Weather | Unported | — | Weather change without a character target. See `magic.c:1183`. |
| 12 | Create Food | Unported | — | Create object 7090. Handle a missing prototype. |
| 13 | Create Water | Unported | — | Targets a carried or equipped object. See `magic.c:1225`. |
| 14 | Cure Blind | Unported | — | Remove Blindness by spell ID. Tell the caster if nothing changed. |
| 15 | Cure Critic | Playable | Content · `heal` | Restores 3d8 + 3 HP. |
| 16 | Cure Light | Playable | Content · `heal` | Restores 1d8 + 1 + floor(level / 16) HP. |
| 17 | Curse | Unported | — | Resistance → magic save → level. Check the duplicate −1 hitroll application before porting. |
| 18 | Detect Alignment | Unported | — | Self only. Detect alignment for 12 + level game hours. |
| 19 | Detect Invisibility | Unported | — | Self only. Detect invisible characters for 12 + level game hours. |
| 20 | Detect Magic | Unported | — | Self only. Detect magic for 12 + level game hours. |
| 21 | Detect Poison | Unported | — | Report current poison status immediately. No timed detection buff. All-XX row. |
| 22 | Dispel Evil | Unported | — | Alignment can redirect damage to the caster or protect the target. No save. |
| 23 | Earthquake | Unported | — | Area damage. 2d8 + min(level / 4, 30), no save. |
| 24 | Enchant Weapon | Unported | — | Targets a carried or equipped weapon. See `magic.c:1265`. |
| 25 | Energy Drain | Unported | — | Falls through to Earthquake damage but keeps the magic save. Decide whether to reproduce it. All-XX row. |
| 26 | Fireball | Unported | — | Single-target damage, physical save. |
| 27 | Harm | Unported | — | Single-target damage, magic save. |
| 28 | Heal | Unported | — | Remove blindness silently, then heal 100 + 3d8 HP even if already sighted. |
| 29 | Invisibility | Unported | — | Character path grants invisibility and −40 AC. Check object targeting separately. |
| 30 | Lightning Bolt | Playable | C# handler + Lua damage formula | Single enemy. (2d8 + 4) × floor(min(level, 60) / 4) damage. Physical save for half. |
| 31 | Locate Object | Unported | — | Object lookup by search text. See `magic.c:1301`. |
| 32 | Magic Missile | Playable | C# handler + Lua damage formula | Single enemy. 4d6 + 2 × min(level, 15) damage. Magic save for half. |
| 33 | Poison | Unported | — | Resistance and poison save can negate. Character path applies poison and −2 Strength. |
| 34 | Protection From Evil | Unported | — | Self only. Protection from evil for 24 game hours. Verify which rules consume the flag. |
| 35 | Remove Curse | Unported | — | Remove Curse by source on characters. Check object handling separately. |
| 36 | Sanctuary | Unported | — | White aura for 4 game hours. Combat halves incoming damage before the cap. |
| 37 | Shocking Grasp | Unported | — | Single-target damage, physical save. |
| 38 | Sleep | Unported | — | Level, magic save, Sleep-specific save and resistance. Applies sleep and changes position. |
| 39 | Strength | Unported | — | Add +1 Strength through level 18, +2 above. Recasts add bonuses and average remaining and fresh time. |
| 40 | Summon | Unported | — | World target with eligibility checks and an NPC-only Summon save. Check the mana refund. |
| 41 | Ventriloquate | Unported | — | Named in the catalog without an active spell registration. |
| 42 | Word Of Recall | Unported | — | Self recall. Group Recall reuses the destination behavior. |
| 43 | Remove Poison | Unported | — | Remove Poison by source on characters. Check object handling separately. |
| 44 | Sense Life | Unported | — | Self only. Sense life with duration equal to caster level. |
| 45 | Fly | Unported | — | Flight for 6 game hours. Distinct from hovering. |
| 46 | Infravision | Unported | — | Infrared vision for 12 + level game hours. Compare timed and equipment sources. |
| 47 | Cat Eyes | Unported | — | Self only. Grants the light flag for 15 ticks, distinct from infrared. |
| 48 | Arc Fire | Unported | — | Single-target damage, physical save. Legacy wait is 6 beats. Decide how to round it. |
| 49 | Freeze Foes | Unported | — | Named in the catalog without an active spell registration. |
| 50 | Word Of Healing | Unported | — | Heal 2d8 HP. Legacy allows sitting, which the current spell schema cannot express. |
| 51 | Levitation | Unported | — | Hover for 20 game hours. Distinct from flight. |
| 52 | Warstrike | Unported | — | Single-target damage, magic save. |
| 53 | Identify | Unported | — | Identify a character or an inventory or equipped item. See `magic.c:1617`. |
| 54 | Animate Dead | Unported | — | Validate a corpse before summoning mob 3703. See `magic.c:946`. |
| 55 | Fear | Unported | — | Named in the catalog without an active spell registration. |
| 56 | Fire Breath | Unported | — | Area damage from 0 to max(10, caster HP / 4), magic save. |
| 57 | Gas Breath | Unported | — | Area damage from 0 to max(10, caster HP / 4), poison save. |
| 58 | Frost Breath | Unported | — | Area damage from 0 to max(10, caster HP / 4), magic save. |
| 59 | Acid Breath | Unported | — | Area damage from 0 to max(10, caster HP / 4), poison save. |
| 60 | Lightning Breath | Unported | — | Area damage from 0 to max(10, caster HP / 4), magic save. |
| 61 | Regeneration | Unported | — | Regeneration for 6 game hours. Trace the recovery rule before porting. |
| 62 | Flesh Restore | Unported | — | Heal 2d8 + 1 + level / 16 HP. Uses Cure Light messages. |
| 63 | Shocking Sphere | Unported | — | Single-target damage, magic save. |
| 64 | Flesh Anew | Unported | — | Heal 4d8 + 1 + level / 16 HP. Uses Heal messages. |
| 65 | Instant Wolf | Unported | — | Summon level / 12 + 1 wolves from mob 3094. |
| 66 | Instant Slayer | Unported | — | Summon mob 17010. Reuses Instant Wolf messages. |
| 67 | Vorpal Plating | Unported | — | Ally buff. −30 AC for 12 game hours. |
| 68 | Quick Fix | Unported | — | Heal 1d6 HP. Uses Cure Light messages. |
| 69 | Holy Water | Unported | — | Named in the catalog without an active spell registration. |
| 70 | Mage Gauntlets | Unported | — | Ally buff. +2 hitroll for 6 game hours. |
| 71 | Mystic Shield | Unported | — | Self only. −40 AC for 24 game hours. |
| 72 | Star Flare | Unported | — | Area damage. 5d8 + 2 × min(level, 50), magic save. |
| 73 | Spectre Touch | Unported | — | Physical damage save and separate Strength penalty like Chill Touch. Later registration sets mana to 30. |
| 74 | Phase Door | Unported | — | Named in the catalog without an active spell registration. |
| 75 | Mystical Coat | Unported | — | Self only. −50 AC for 48 game hours. |
| 76 | Death Strike | Unported | — | Level contest chooses target HP + 11 or zero. Magic save still applies. |
| 77 | Ice Storm | Unported | — | Area damage. 6d10 + 10, physical save. |
| 78 | Stone To Flesh | Unported | — | Named in the catalog without an active spell registration. |
| 79 | Mind Jab | Playable | damage effect | In the content-driven damage job. 3d6 + min(level, 20), mental save. |
| 80 | Phase Blur | Unported | — | Self only. −40 AC for 3 game hours. Castable in combat. |
| 81 | True Sight | Unported | — | Named in the catalog without an active spell registration. |
| 82 | Wind Warrior | Unported | — | Named in the catalog without an active spell registration. |
| 83 | Wind Ogre | Unported | — | Named in the catalog without an active spell registration. |
| 84 | Wind Dragon | Unported | — | Named in the catalog without an active spell registration. |
| 85 | Disrupt Illusion | Unported | — | Named in the catalog without an active spell registration. |
| 86 | Mind Blade | Unported | — | Single-target damage, mental save. All-XX row. |
| 87 | Rimefang | Unported | — | Single-target damage, magic save. |
| 88 | Maelstrom | Unported | — | Area damage. 5d20, magic save. |
| 89 | Elemental Summoning | Unported | — | Named in the catalog without an active spell registration. |
| 90 | Gravity Focus | Playable | damage effect | In the content-driven damage job. 1d100 + 100, no save. Standing, explicit target. |
| 91 | Group Heal | Unported | — | Heal before clearing blindness. Costs 40 extra mana per recipient. All-XX row. |
| 92 | Group Recall | Unported | — | Recall with 10 extra mana per recipient. All-XX row. |
| 93 | Improved Bless | Unported | — | Registered but the affect handler is commented out. All-XX row. |
| 94 | Phase Knife | Unported | — | Single-target damage, mental save. |
| 95 | Flame Ray | Unported | — | Single-target damage, physical save. |
| 96 | Psychic Scream | Unported | — | Single-target damage, mental save. |
| 97 | Project Force | Unported | — | Single-target damage, physical save. |
| 98 | Detonate | Unported | — | Single-target damage, physical save. |
| 99 | Phasefire | Unported | — | Single-target damage, mental save. |
| 100 | Drain Life | Unported | — | Heal caster by a quarter of raw damage, capped at 75, before the victim’s magic save. |
| 101 | Shadow Knife | Unported | — | Single-target damage, mental save. |
| 102 | Disintegrate | Unported | — | Damage code exists but registration is commented out in `spell_parser.c:1056`. |
| 103 | Dragon Breath | Unported | — | Area damage. (1d20 + 10) × (min(level, 109) / 5), magic save. |
| 104 | Terrorweave | Unported | — | Single-target damage, mental save. |
| 105 | Elemental Cannon | Unported | — | Single-target damage, magic save. |
| 106 | Unleash Mind | Unported | — | Single-target damage, mental save. |
| 107 | Phantasmal Killer | Unported | — | Single-target damage, mental save. |
| 108 | Water Breathing | Unported | — | Water breathing for 10 + level / 10 game hours. |
| 109 | Clan Recall | Unported | — | Self recall with clan-specific destination rules. All-XX row. |
| 110 | Holy Wrath | Unported | — | Self only. Hitroll scales with caster level for 4 game hours. Check averaging on unequal recasts. |
| 111 | Locate Person | Unported | — | Character lookup by search text. All-XX row. See `magic.c:1338`. |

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

**Likely gameplay bug.** Cure Light and Cure Critic restore HP without updating
position. Legacy calls `update_pos` after healing (`magic.c:461–464`,
`fight.c:159–190`). In the port, `Effects/Heal.cs` writes HP and reports the
amount. The position update in the combat damage path doesn't run for a cure.

Try a player incapacitated at −3 HP. Restore 5 HP. Legacy returns them to
standing at 2 HP. Check the recipient's next command in the port. Also try
−6 → −4 (still incapacitated), a seated recipient who should stay seated and
a mob. Reusing the damage path unchanged would stand a seated player.
Keep the rule in character recovery so a new healing spell needs no special case.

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
checks position, known proficiency and mana. `PlayerState.TryImproveSpell`
uses a per-spell cooldown and a roll against proficiency. It never consults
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
use the legacy skill IDs. A file can move within that directory without changing the saved skill.
The skill rows reflect the
[legacy ID correction](../intents/31-legacy-skill-ids.md). The spell rows retain
the earlier snapshot.

| Legacy ID | Skill | C# ID | Status | Gameplay path or gap |
| ---: | --- | ---: | --- | --- |
| 300 | Stab | — | Unported | — |
| 301 | Bludgeon | — | Unported | — |
| 302 | Slash | — | Unported | — |
| 303 | Chop | — | Unported | — |
| 304 | Second Attack | 304 | Playable | Second swing on the player’s combat turn. |
| 305 | Cook | — | Unported | — |
| 306 | Spellcraft | — | Unported | — |
| 307 | Flay | — | Unported | — |
| 308 | Swim | — | Unported | — |
| 309 | Dive | — | Unported | — |
| 310 | Climb | — | Unported | — |
| 311 | First Aid | — | Unported | — |
| 312 | Sneak | — | Unported | — |
| 313 | Hide | — | Unported | — |
| 314 | Steal | — | Unported | — |
| 315 | Backstab | 315 | Playable | `backstab` command. |
| 316 | Pick Lock | — | Unported | — |
| 317 | Dual Wield | 317 | Playable | Off-hand swing on the player’s combat turn. Requires a held item. |
| 318 | Dodge | 318 | Playable | Automatic melee defense. |
| 319 | Throw | — | Unported | — |
| 320 | Disarm Traps | — | Unported | — |
| 321 | Martial Arts | — | Unported | — |
| 322 | Critical Hit | — | Unported | — |
| 323 | Kick | 323 | Playable | `kick` command. |
| 324 | Bash | 324 | Playable | `bash` command. |
| 325 | Rescue | 325 | Playable | `rescue` command. |
| 326 | Third Attack | 326 | Playable | Third swing on the player’s combat turn. |
| 327 | Fourth Attack | 327 | Playable | Fourth swing on the player’s combat turn. |
| 328 | Parry | 328 | Playable | Automatic melee defense. |
| 329 | Berzerk | — | Unported | — |
| 330 | Two-Handed Weapon | — | Unported | — |
| 331 | Poison Blade | — | Unported | — |
| 332 | Battle Tactics | — | Unported | — |
| 333 | Track | 333 | Playable | `track` command finds the next direction toward a named target. Current `setskill` name lookup omits Track. |
| 334 | Hunt | — | Unported | — |
| 335 | Archery | — | Unported | — |
| 336 | Sail | — | Unported | — |
| 337 | Appraise | — | Unported | — |
| 338 | Tumble | 338 | Planned | Preserves saved proficiency. Automatic defence and new admin grants are unavailable. |
| 339 | Blindfight | — | Unported | — |
| 340 | Disbelieve Illusion | — | Unported | — |
| 341 | Joust | — | Unported | — |
| 342 | Feign Death | — | Unported | — |
| 343 | Riding Landbased | — | Unported | — |
| 344 | Riding Airborne | — | Unported | — |
| 345 | Disarm Foe | — | Unported | — |
| 346 | Fish | — | Unported | — |
| 347 | Forgery | — | Unported | — |
| 348 | Stonemasonry | — | Unported | — |
| 349 | Herbalism | — | Unported | — |
| 350 | Disquise | — | Unported | — |
| 351 | Jump | — | Unported | — |
| 352 | Ventriloquism | — | Unported | — |
| 353 | Intimidate | — | Unported | — |
| 354 | Animal Handling | — | Unported | — |
| 355 | Set Snare | — | Unported | — |
| 356 | Heroic Rescue | — | Unported | — |
| 357 | Taunt | — | Unported | — |
| 358 | Escape | — | Unported | — |
| 359 | Scout | — | Unported | — |
| 360 | Spy | — | Unported | — |
| 361 | Search | — | Unported | — |
| 362 | Trip | — | Unported | — |
| 363 | Unfair Fight | — | Unported | — |
| 364 | Headbang | — | Unported | — |
| 365 | Extra Damage | — | Unported | — |
| 366 | Vitalize Mana | — | Unported | — |
| 367 | Meditate | — | Unported | — |
| 368 | Trade | — | Unported | — |
| 369 | Mounted Battle | — | Unported | — |
| 370 | Find Path | — | Unported | — |
| 371 | Navigate | — | Unported | — |
| 372 | Circle Around | — | Unported | — |
| 373 | Pugilism | — | Unported | — |
| 374 | Vitalize Stamina | — | Unported | — |
| 375 | Pierce | — | Unported | — |
| 376 | First To Attack | — | Unported | — |
| 377 | Tail Lash | — | Unported | — |
| 378 | Horn Butt | — | Unported | — |
| 379 | Bite | — | Unported | — |
| 380 | Kvack Fu | — | Unported | — |
| 381 | Mend Armor | — | Unported | — |
| 382 | Repair Weapon | — | Unported | — |
| 383 | Detect Traps | — | Unported | — |
| 384 | Claw | — | Unported | — |
| 385 | Pounce | — | Unported | — |
| 386 | Ninjitsu | — | Unported | — |
| 387 | Adv. Martial Arts | — | Unported | — |

## Shared gaps

| Area | Current status |
| --- | --- |
| Training | `skills` and `spells` list known proficiencies. Guild training and eligibility are tracked in [#27](https://github.com/xergon85/EliteMUD-CS/issues/27). |
| Mob use | Mob proficiency support is tracked in [#72](https://github.com/xergon85/EliteMUD-CS/issues/72). The [roadmap](../roadmap.md) tracks AI selection of skills and spells as future work. |
| Item spell activation | Imported items can reference spells. Potion and scroll activation are unimplemented. See the [spell vision](../vision/content-driven-spells.md#where-casting-and-drinking-meet) for the proposed invocation path. |
| Content-driven damage | Burning Hands, Lightning Bolt and Magic Missile use C# spell handlers. Their migration to a reusable damage effect is proposed under [#31](https://github.com/xergon85/EliteMUD-CS/issues/31). |
