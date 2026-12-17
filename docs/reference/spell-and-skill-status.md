# Spell and skill implementation status

Snapshot of EliteMUD-CS at `ec4c342`. The shipped catalog has **7 castable spells** and
**12 skill definitions**, with gameplay behavior for **11 skills**.

The tables cover the 111 named spells and 88 named skills in the legacy catalogs.
Legacy IDs and names come from `spellconst.c`, `constants.c` and `spells.h`.
See the [legacy source index](legacy-skills-and-spells.md) for rule locations.
A legacy catalog entry can represent unfinished or immortal-only content.

- **Playable** means the spell can be cast or the skill has an active gameplay path in the shipped game. Legacy parity is assessed separately.
- **Metadata only** means the port defines the entry but has no gameplay behavior for it.
- **Unported** means the shipped game has no playable entry for that legacy spell or skill. Import labels and item references can still exist.

## Spells

The [shipped definitions](../../content/spells/spells.json) use legacy spell IDs.
The [spell registry](../../src/EliteMud.Application/Spells/SpellRegistry.cs) exposes castable entries
to `cast` and `setspell`. For proposed mechanics, see [content-driven spells](../vision/content-driven-spells.md).

| Legacy ID | Spell | Status | Implementation | Behavior or follow-up |
| ---: | --- | --- | --- | --- |
| 1 | Armor | Playable | Content · `apply_affect` | Timed affect. −20 armor class for 24 in-game hours. |
| 2 | Teleport | Unported | — | — |
| 3 | Bless | Playable | Content · `apply_affect` | Timed affect. +2 hitroll and +5 magic save for 6 in-game hours, with one timer. |
| 4 | Blindness | Unported | — | — |
| 5 | Burning Hands | Playable | C# handler + Lua damage formula | Single enemy. 3d8 + 3 damage. Physical save for half. |
| 6 | Call Lightning | Unported | — | — |
| 7 | Charm Person | Unported | — | — |
| 8 | Chill Touch | Unported | — | Design example for combining damage with a harmful timed affect. |
| 9 | Clone | Unported | — | — |
| 10 | Color Spray | Unported | — | — |
| 11 | Control Weather | Unported | — | — |
| 12 | Create Food | Unported | — | — |
| 13 | Create Water | Unported | — | — |
| 14 | Cure Blind | Unported | — | — |
| 15 | Cure Critic | Playable | Content · `heal` | Restores 3d8 + 3 HP. |
| 16 | Cure Light | Playable | Content · `heal` | Restores 1d8 + 1 + floor(level / 16) HP. |
| 17 | Curse | Unported | — | — |
| 18 | Detect Alignment | Unported | — | — |
| 19 | Detect Invisibility | Unported | — | — |
| 20 | Detect Magic | Unported | — | — |
| 21 | Detect Poison | Unported | — | — |
| 22 | Dispel Evil | Unported | — | — |
| 23 | Earthquake | Unported | — | — |
| 24 | Enchant Weapon | Unported | — | — |
| 25 | Energy Drain | Unported | — | — |
| 26 | Fireball | Unported | — | — |
| 27 | Harm | Unported | — | — |
| 28 | Heal | Unported | — | Design example for ordered effects. Remove blindness, then restore HP. |
| 29 | Invisibility | Unported | — | — |
| 30 | Lightning Bolt | Playable | C# handler + Lua damage formula | Single enemy. (2d8 + 4) × floor(min(level, 60) / 4) damage. Physical save for half. |
| 31 | Locate Object | Unported | — | — |
| 32 | Magic Missile | Playable | C# handler + Lua damage formula | Single enemy. 4d6 + 2 × min(level, 15) damage. Magic save for half. |
| 33 | Poison | Unported | — | — |
| 34 | Protection From Evil | Unported | — | — |
| 35 | Remove Curse | Unported | — | — |
| 36 | Sanctuary | Unported | — | — |
| 37 | Shocking Grasp | Unported | — | — |
| 38 | Sleep | Unported | — | — |
| 39 | Strength | Unported | — | — |
| 40 | Summon | Unported | — | — |
| 41 | Ventriloquate | Unported | — | — |
| 42 | Word Of Recall | Unported | — | — |
| 43 | Remove Poison | Unported | — | — |
| 44 | Sense Life | Unported | — | — |
| 45 | Fly | Unported | — | — |
| 46 | Infravision | Unported | — | Design example for sharing a vision property between a timed affect and equipment. |
| 47 | Cat Eyes | Unported | — | — |
| 48 | Arc Fire | Unported | — | — |
| 49 | Freeze Foes | Unported | — | — |
| 50 | Word Of Healing | Unported | — | — |
| 51 | Levitation | Unported | — | — |
| 52 | Warstrike | Unported | — | — |
| 53 | Identify | Unported | — | — |
| 54 | Animate Dead | Unported | — | — |
| 55 | Fear | Unported | — | — |
| 56 | Fire Breath | Unported | — | — |
| 57 | Gas Breath | Unported | — | — |
| 58 | Frost Breath | Unported | — | — |
| 59 | Acid Breath | Unported | — | — |
| 60 | Lightning Breath | Unported | — | — |
| 61 | Regeneration | Unported | — | — |
| 62 | Flesh Restore | Unported | — | — |
| 63 | Shocking Sphere | Unported | — | — |
| 64 | Flesh Anew | Unported | — | — |
| 65 | Instant Wolf | Unported | — | — |
| 66 | Instant Slayer | Unported | — | — |
| 67 | Vorpal Plating | Unported | — | — |
| 68 | Quick Fix | Unported | — | — |
| 69 | Holy Water | Unported | — | — |
| 70 | Mage Gauntlets | Unported | — | — |
| 71 | Mystic Shield | Unported | — | — |
| 72 | Star Flare | Unported | — | — |
| 73 | Spectre Touch | Unported | — | — |
| 74 | Phase Door | Unported | — | — |
| 75 | Mystical Coat | Unported | — | — |
| 76 | Death Strike | Unported | — | — |
| 77 | Ice Storm | Unported | — | — |
| 78 | Stone To Flesh | Unported | — | — |
| 79 | Mind Jab | Unported | — | Proposed first new content-driven damage spell in [#31](https://github.com/xergon85/EliteMUD-CS/issues/31). Mental save for half. |
| 80 | Phase Blur | Unported | — | — |
| 81 | True Sight | Unported | — | — |
| 82 | Wind Warrior | Unported | — | — |
| 83 | Wind Ogre | Unported | — | — |
| 84 | Wind Dragon | Unported | — | — |
| 85 | Disrupt Illusion | Unported | — | — |
| 86 | Mind Blade | Unported | — | — |
| 87 | Rimefang | Unported | — | — |
| 88 | Maelstrom | Unported | — | — |
| 89 | Elemental Summoning | Unported | — | — |
| 90 | Gravity Focus | Unported | — | — |
| 91 | Group Heal | Unported | — | Legacy example for group targeting, per-recipient cost, and effect ordering. |
| 92 | Group Recall | Unported | — | — |
| 93 | Improved Bless | Unported | — | — |
| 94 | Phase Knife | Unported | — | — |
| 95 | Flame Ray | Unported | — | — |
| 96 | Psychic Scream | Unported | — | — |
| 97 | Project Force | Unported | — | — |
| 98 | Detonate | Unported | — | — |
| 99 | Phasefire | Unported | — | — |
| 100 | Drain Life | Unported | — | Legacy example for using one damage roll for both damage and caster healing. |
| 101 | Shadow Knife | Unported | — | — |
| 102 | Disintegrate | Unported | — | — |
| 103 | Dragon Breath | Unported | — | — |
| 104 | Terrorweave | Unported | — | — |
| 105 | Elemental Cannon | Unported | — | — |
| 106 | Unleash Mind | Unported | — | — |
| 107 | Phantasmal Killer | Unported | — | — |
| 108 | Water Breathing | Unported | — | — |
| 109 | Clan Recall | Unported | — | — |
| 110 | Holy Wrath | Unported | — | — |
| 111 | Locate Person | Unported | — | — |

[Meadow Mend](../vision/content-driven-spells.md#first-job--a-builder-can-cast-meadow-mend)
and [Meadow Ward](../intents/25-armor-and-bless.md) are test fixtures for adding heals and timed
buffs through content. They are outside the shipped catalog.

## Skills

The C# IDs come from the [shipped definitions](../../content/skills/skills.json).
Match legacy entries by name and behavior before comparing IDs. For example, legacy ID 328
means Parry, while C# ID 328 means Fourth Attack. The C# column records current IDs used in
saved proficiency data. See [numeric persistence](../intents/11-skills-saved-by-number.md).

| Legacy ID | Skill | C# ID | Status | Gameplay path or gap |
| ---: | --- | ---: | --- | --- |
| 300 | Stab | — | Unported | — |
| 301 | Bludgeon | — | Unported | — |
| 302 | Slash | — | Unported | — |
| 303 | Chop | — | Unported | — |
| 304 | Second Attack | 326 | Playable | Second swing on the player’s combat turn. |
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
| 317 | Dual Wield | 329 | Playable | Off-hand swing on the player’s combat turn. Requires a held item. |
| 318 | Dodge | 360 | Playable | Automatic melee defense. |
| 319 | Throw | — | Unported | — |
| 320 | Disarm Traps | — | Unported | — |
| 321 | Martial Arts | — | Unported | — |
| 322 | Critical Hit | — | Unported | — |
| 323 | Kick | 323 | Playable | `kick` command. |
| 324 | Bash | 324 | Playable | `bash` command. |
| 325 | Rescue | 325 | Playable | `rescue` command. |
| 326 | Third Attack | 327 | Playable | Third swing on the player’s combat turn. |
| 327 | Fourth Attack | 328 | Playable | Fourth swing on the player’s combat turn. |
| 328 | Parry | 361 | Playable | Automatic melee defense. |
| 329 | Berzerk | — | Unported | — |
| 330 | Two-Handed Weapon | — | Unported | — |
| 331 | Poison Blade | — | Unported | — |
| 332 | Battle Tactics | — | Unported | — |
| 333 | Track | 330 | Playable | `track` command finds the next direction toward a named target. Current `setskill` name lookup omits Track. |
| 334 | Hunt | — | Unported | — |
| 335 | Archery | — | Unported | — |
| 336 | Sail | — | Unported | — |
| 337 | Appraise | — | Unported | — |
| 338 | Tumble | 362 | Metadata only | `setskill` can grant it. Combat has no Tumble handler. |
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
