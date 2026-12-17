# How legacy EliteMUD defends against spells

Source audit of the frozen C index, 17 December 2026. Line numbers refer to
`~/Dev/elitemud-index`. These are registered IDs, independent of which classes
can learn them. This is a static trace. The C game was not run.

## What was counted

I compared active `spello` calls in `spell_parser.c:998–1207` with numeric IDs
in `spells.h` and followed the dispatch flags in `spell_parser.c:443–499`.
98 calls register 97 distinct IDs. Spectre Touch is registered twice (1014, 1042).
The second assignment keeps both effects but changes mana from 18 to 30 and
clears the wear-off line (974–984). Disintegrate has damage code but its
registration is commented out (1056). Improved Bless is registered (1086)
but its handler is commented out (`magic.c:545–564,823–825`).

**42 damage spells, 6 additional spells with defensive rolls, 49 other registrations.**
Chill Touch and Spectre Touch count once each under damage. Each also tries a
Strength penalty. The 49 include Improved Bless. No defense roll doesn't imply
that a spell is unrestricted.

## Damage

All 32 direct and 10 area damage spells enter `mag_damage`. It checks permission
and magic resistance before computing damage. The save type starts at zero.
39 cases select a save for half, rounded down, and 3 skip that save
(`magic.c:125–339`). Area spells filter recipients and call the same routine
separately for each with the caster's level (`magic.c:343–410`).

| Save | Direct | Area |
|---|---|---|
| Magic (16) | Magic Missile, Colour Spray, Energy Drain, Harm, Warstrike, Shocking Sphere, Death Strike, Rimefang, Drain Life, Elemental Cannon | Fire Breath, Frost Breath, Lightning Breath, Maelstrom, Dragon Breath, Star Flare |
| Physical (12) | Flame Ray, Chill Touch, Burning Hands, Shocking Grasp, Spectre Touch, Lightning Bolt, Fireball, Project Force, Detonate, Call Lightning, Arc Fire | Ice Storm |
| Mental (9) | Mind Jab, Phase Knife, Psychic Scream, Phasefire, Mind Blade, Shadow Knife, Terrorweave, Unleash Mind, Phantasmal Killer | — |
| Poison (2) | — | Gas Breath, Acid Breath |
| None (3) | Dispel Evil, Gravity Focus | Earthquake |

### Similar checks, different consequences

- **Drain Life** gives the caster one quarter of the raw roll, at most 75 HP,
  before the victim's save. Resistance prevents both. A roll of 80 heals 20
  even if a save reduces damage to 40. There is no max-HP clamp in that addition
  (`magic.c:296–300,337–339`).
- **Dispel Evil** checks resistance on the original target. An evil caster then
  targets themselves for current HP minus one. Otherwise a good target gets
  protection and the function returns before combat (`magic.c:185–195`).
- **Death Strike** tests level to choose victim HP plus 11 or zero. Both still
  proceed through the magic save and ordinary damage rules (`magic.c:241–247`).
- **Energy Drain** has no break before Earthquake. Its initial amount is overwritten
  by Earthquake's roll but it keeps its magic save. Earthquake itself skips the save
  (`magic.c:204–213`). Decide parity explicitly before porting this apparent bug.

## When a spell applies a condition or moves a character

Read each row left to right. A successful resistance or negating save stops that
operation and skips later checks. A shortening save continues. References are in
`magic.c`.

| Spell | Order and consequence | Lines |
|---|---|---|
| Chill Touch and Spectre Touch | Damage first. For −1 Strength, magic save sets the fresh duration counter to 1 instead of 4. A new magic resistance roll can still prevent the penalty. | 159–162, 236–240, 513–524 |
| Blindness | Already blind → magic resistance → higher victim level → magic save to negate. Level and save failures tell the caster they failed. | 564–586 |
| Curse | Magic resistance → magic save to negate → higher victim level. The level refusal has its own message. | 589–608 |
| Poison | Magic resistance → poison save to negate. | 664–676 |
| Sleep | Player combat restrictions → higher victim level → magic save → Sleep-specific save → magic resistance. Either save negates. | 694–719 |
| Charm Person | Self, player, charm, level and follower checks → Charm-specific save to negate. No general magic resistance roll. | 1554–1581 |
| Summon | Level, protection, room and other eligibility checks → NPC-only Summon-specific save. On that save the caster gains 45 mana before ordinary spoken casting charges the cost. | 1453–1525 |

Damage and affects are separate calls (`spell_parser.c:443–447`). Returning early
from damage does not cancel the next call. For example, both resistance rolls
can succeed and each can send feedback. Check the target is still valid before
applying a later effect in the port.

## Three different meanings of resistance

1. **Magic resistance** rolls 1–100 strictly below the smaller of the stat and 85.
   At 85 or above, 84 outcomes resist. It sends its own messages
   (`spell_parser.c:372–381`).
2. **Saving throws** roll 1–100 less than or equal to the chance. IDs 1000–1003
   select physical, mental, magic or poison. Other IDs look up a specific entry
   in the victim's mob resistance table, defaulting to zero
   (`spells.h:292–296`, `spell_parser.c:328–369`). The normal race defaults
   use level for Sleep, twice level for Charm and three times level for Summon,
   capped at 100 (`constants.c:2235–2239`, `utility.c:74–81`). Check the mob's
   own list before assuming defaults (`db.c:1374–1390,1521–1536,1643–1657`).
3. **Damage adjustment** uses the attack ID, here the spell number. After combat
   starts, Sanctuary halves damage, the result is clamped to 0–500, and
   `SAVE_SPECIAL` returns a percentage without rolling. Damage becomes
   `damage * (100 - percent) / 100` before HP loss (`fight.c:795–861`).
   At 100 damage the Fire Elemental's Fireball entry of +95 leaves 5. The Water
   Elemental's −95 gives 195. This adjustment can exceed the earlier cap.
   These are Fireball-specific entries, not general fire defenses
   (`constants.c:2264–2267`, assuming signed char as used by the negative values
   in `structs.h:760–762,815,1091–1094`).

## Other registrations

The following have no direct magic resistance or saving throw in their registered
routine. Heal removes blindness before healing. Group Heal reverses that order
(`spell_parser.c:449–453`, `magic.c:52–63,842–856`).

- `POINTS` (6) — Word Of Healing, Cure Critic, Cure Light, Flesh Restore, Flesh Anew, Quick Fix.
- `POINTS | UNAFFECTS` (1) — Heal.
- `AFFECTS` (24) — Armor, Bless, Improved Bless, Detect Invisible, Detect Magic, Detect Poison, Detect Align, Infravision, Invisible, Protect From Evil, Sanctuary, Holy Wrath, Strength, Sense Life, Levitation, Fly, Regeneration, Cat Eyes, Vorpal Plating, Mage Gauntlets, Mystic Shield, Mystical Coat, Phase Blur, Water Breathing.
- `UNAFFECTS` (3) — Cure Blind, Remove Curse, Remove Poison.
- `MANUAL` (9) — Enchant Weapon, Word Of Recall, Clan Recall, Identify, Locate Object, Locate Person, Teleport, Control Weather, Create Water.
- `CREATIONS` (1) — Create Food.
- `SUMMONS` (3) — Animate Dead, Instant Wolf, Instant Slayer.
- `GROUPS` (2) — Group Heal, Group Recall.

## Implications for the port

Keep permission separate from defenses. Legacy flags mark Curse, Sleep and Charm
as non-offensive despite their effects (`spell_parser.c:405–420,861–864,1090,
1112,1150`). Do not infer the port's authorization from that flag alone.

For damage, test one rule with a required choice of save or explicit absence.
Keep the sequence in game code. The current port prepares damage before resistance,
so preserving legacy random consumption is a separate decision. Test a resisted
hit, a save reducing 1 to 0, and a resisted hit followed by a penalty. A later
combat adjustment needs the attack's identity even when no regular save applies.
