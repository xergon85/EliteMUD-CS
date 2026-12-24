# Content-driven spells, effects and affects

_Living design notes · Updated 16 December 2026 · Armor and Bless checked at `ead75cf` (PR #183)_

## Pick up here

Start with the [spell job overview](../plans/spell-jobs.md) for the current
sequence, dependencies and open questions. [Class training](../plans/class-training.md)
owns learning requirements. A spell can be known and cast even when no current
class can teach it. The notes below explain the examples.

**[Meadow Mend merged](https://github.com/xergon85/EliteMUD-CS/pull/178).** Cure Light and Cure
Critic now share one heal effect. The [completed job](https://github.com/xergon85/EliteMUD-CS/blob/15a0d50e49a143e1df3757ab573a112ca1805af8/docs/intents/20-meadow-mend.md)
shows how a builder can add Meadow Mend without recompiling. The production file still has seven spells.

**[Stat Foundation merged](https://github.com/xergon85/EliteMUD-CS/pull/179).**
The [completed job](https://github.com/xergon85/EliteMUD-CS/blob/9d3171f754c47f6c26256ff31863a086f9861905/docs/intents/21-stat-foundation.md)
covers generated registration and typed reads for Strength, Hitroll and ToHit.

**[Equipment Modifiers merged](https://github.com/xergon85/EliteMUD-CS/pull/180).**
The [completed job](https://github.com/xergon85/EliteMUD-CS/blob/47bc266ee93b1e420880a8111cdcec5e9641287b/docs/intents/22-equipment-modifiers.md)
introduced typed equipment contributions alongside the old affect reader.

**[Active Affects merged](https://github.com/xergon85/EliteMUD-CS/pull/181).**
The [completed job](https://github.com/xergon85/EliteMUD-CS/blob/b2a0a05d3e07d03266323c5f5faf911ea1057663/docs/intents/23-active-affects.md)
retired `AffectLocation`. Bless has one timer and two modifiers. Armor and Bless
still have their own spell classes and recasts replace the whole affect.

**[Effect Fields merged](https://github.com/xergon85/EliteMUD-CS/pull/182).**
The [completed job](https://github.com/xergon85/EliteMUD-CS/blob/776d5875c46e2e489d18e3bff6b954434652b9e4/docs/intents/24-effect-fields.md)
binds structured fields and numeric inputs using the immutable declaration checked at registration.

**[Armor and Bless merged](https://github.com/xergon85/EliteMUD-CS/pull/183).**
[Meadow Ward](../intents/25-armor-and-bless.md) proves a builder can copy a timed buff.
Casting and login share one validated definition. A recast averages the remaining and
fresh durations once for the whole affect and uses the fresh bonuses.

**Damage job sent for [#31](https://github.com/xergon85/EliteMUD-CS/issues/31).**
Migrate the three existing damage spells, then prove a builder can add **Mind Jab**
and **Gravity Focus** through content alone. Gravity Focus still faces magic
resistance but has no save. Reserve invented spells for tests. Mind Jab keeps
legacy ID 79, deals 3d6 + min(level, 20) and uses a mental save for half
(`spells.h:93`, `spellconst.c:97`, `spell_parser.c:1000`, `magic.c:268–271`).
Magic Missile uses a magic save. Burning Hands and Lightning Bolt use physical
saves. Against a target with only a guaranteed mental save and no magic
resistance, only Mind Jab should be halved. Check the level cap at 19, 20 and 21.

**Damage job boundary.** A hostile effect receives the checked `Attack` from
`Attack.Start`. Keep permission there, costs in casting and fight resolution in
`CombatDamage`. Prove that resistance still costs mana without starting a fight.
Keep this to one effect on one enemy. Chill Touch can test combining effects later.

**What an effect needs at #185.** Heal and ApplyAffect read the spell name for
casting messages. ApplyAffect also reads the ID to construct a cast origin.
Keep the name and stable source on the bound owner. Supply level and origin
at activation. Reuse the existing `AffectOrigin` representation for saved buffs.
Keep cast-specific wording at the presentation boundary. Test the same buff
from a cast and an item with different levels and origins but one source.

**Proposed contract after #185.** Keep formula slots and restore metadata on the
common bound effect. Put execution on `IBoundEffect<TUse>.Prepare(TUse use)`.
Friendly uses carry characters. Hostile uses take an `Attack` and derive both
participants from it. Check the target against the bound contract at load time.
Try a direct call with only a victim and a damage definition targeting an ally.
Neither should reach a damage handler.

**Authorized targeting example.** Armor accepts a recipient. Curse against
another character requires an `Attack`. That path
resolves defenses after payment and only then passes `attack.Victim` to the same
internal renewal and application code. Hide the raw application entry point.
Restoring an existing timer is independent of authorizing a new cast.

**Counterexample to a single target path per spell.** A black vial (object 14007,
`content/objects/objects.json`) invokes Heal (28), Strength (39), then Blindness
(4) at level 80. The drinker is both actor and target. Heal removes existing
blindness before the last spell tries to apply it again. In a lawful room the
first two can succeed and the third is blocked. The vial is consumed either way
(`spell_parser.c:408–420,443–453,629–647,1077,1088,1114`,
`magic.c:564–586,844–849`). Keep the order and separate defensive rolls.

**Proposal.** Keep `Attack.Start` for hostile actions against others. For an
adverse potion effect let consumption supply a self-only input with exactly one
character. Derive both participants from it. Retain the spell's defenses and
room rules. Never expose a second target or relax the normal cast's self check.
Test a protected drinker, a resisted dose and a lawful room. This is a future
item requirement, outside the single-target damage migration.

**Open question.** A typed binding protects a spell already classified as hostile.
What catches a builder changing Curse to `SingleAlly`? A hostile behavior can
require an enemy target at binding. Modifier sign alone cannot classify intent.
Try mislabeling Curse and calling its bound effect directly as separate checks.

**Proposed dispatch.** At load time bind a function that selects the input from
the authorized spell use. For an ally heal select the recipient. For enemy damage
pass the checked attack. A future caster heal within an enemy spell can select
`attack.Attacker` without authorizing another target. Reject incompatible bindings
at load time. Shared targeting can dispatch on the required input once before
costs. A separate pair of execution classes may be unnecessary. Pass a parameterless
preparation callback to casting so formula evaluation still happens after
concentration. No effect kind switch in a command, wand or casting.

Legacy wands require a target and a positive charge count, spend one charge,
then invoke one spell at the item's level (zero means 14). Even a no-magic room
can consume the charge. A staff spends once before iterating targets. Scrolls
and potions can invoke up to three spells before consumption
(`spell_parser.c:408–412,517,534–647`). Keep these costs outside effect execution.
Decide separately what a broken formula should cost an item user.

Keep the existing parameterless, single-use `PreparedEffect.Apply()` inside the
same synchronous cast. No caller can substitute a victim at application. Single
use alone cannot prevent a stale attack. Never queue a prepared cast or retain
it for a later tick. For delayed actions acquire fresh permission when they run.

**Design direction.** Keep spell knowledge out of damage. The leading proposal combines
typed inputs with one-shot preparation. Bind the checked attack during preparation.
At application, after payment, a separate rule uses the existing
[resistance and save rolls](../intents/12-spells-resisted.md). For Magic Missile,
resistance skips damage entirely. A magic save halves the amount, so even a result
of zero still reaches combat. Keep spell messages outside damage.

**Proposed defense declarations.** Builders select stats. Each stat declares its
check and response for damage in C#, sharing the same halve-on-save rule across
physical and magic saves. Bind names through the catalog when loading content.
Try a copy of Magic Missile with a physical save, then try `hitroll` in the same field.

**Open proposal — defense order per effect.** Compare Chill Touch with Curse.
Both penalties use the same two stats in opposite orders. A fixed priority per stat
or even per stat and effect kind cannot express both. Keep the roll with the stat.
Try a named rule that owns the sequence and the consequence of a successful save.
Bind it once and roll separately for each effect at use.

| Legacy operation | Checks in order | Source |
|---|---|---|
| Chill Touch damage | Magic resistance can stop damage before the damage dice. A physical save halves the roll. | `magic.c:138,159–162,337–339` |
| Chill Touch Strength penalty | A magic save sets the fresh counter to 1 instead of 4. A separate magic resistance roll can still prevent the penalty. | `magic.c:513–524` |
| Curse | Magic resistance first. If it fails, a magic save can prevent the curse. The level check follows. | `magic.c:589–596` |
| Blindness | Already blind, magic resistance, higher victim level, then magic save. Stop at the first refusal. | `magic.c:564–574` |

**Ownership decision.** Game code defines defensive behavior. Builders cannot
author check sequences or profiles. Start with ordinary C# functions for shared
behavior. A distinct outcome can justify its own function without a general
chain builder. Keep the precise representation open.

**When order can change.** Simplify when the end result stays the same. Compare
the chances of each outcome, feedback for every viewer, costs, combat, follow-up
effects and persisted state. Check failures and recasts too. Flag changes in random
draws separately. Equal success rates alone cannot establish equivalence.

For the Chill Touch penalty alone, take a magic save of 50 and magic resistance
of 51 (the resistance comparison is strict). With independent rolls either order
gives 50% prevention, 25% counter 1 and 25% counter 4. With the same dice sequence
of 20 then 80, legacy applies counter 1 while resistance first prevents it and
skips the next roll. Decide whether repeatability matters before changing this.

**Candidate for exact parity.** Reuse one check for a victim above
the caster's character level. Put it before the save for Blindness and after it
for Curse. Equal levels pass. Keep this inside effect resolution after payment.
The C# function decides which check runs next. Return the reason so messages
can differ without teaching the level check about spells.

**Chill Touch and Spectre Touch share a second behavior.** One function can
return a fresh duration of 1 or 4, or prevention after a separate resistance
roll. Test it independently of renewal. Both use the same join settings as
Strength (`magic.c:513–524,721–726`, `handler.c:421–449`). Recasting the same
source averages time and adds modifiers. With 3 left and −1 Strength, a saved
but unresisted recast gives counter 2 and −2. A resisted penalty leaves both
unchanged. The port currently replaces magnitude. Decide how to persist a
stacked modifier before porting these spells.

Try a higher-level target with no magic resistance and a guaranteed magic save.
Blindness fails on level without rolling the save and tells the caster “You fail.”
Curse stops silently at the save. With a failed save Curse reaches the level check
and tells the caster “Pick on someone your own size!” Compare rolls as well as text.

Legacy dispatches damage then affects (`spell_parser.c:443–447,1008`). Try a resisted
hit followed by a successful penalty on the same valid target. Check roll order and
messages as well as final HP. The port currently prepares damage before resistance.
Keep that difference visible when comparing random sequences.

**[Legacy defense audit](../reference/legacy-spell-defenses.md), 17 December.**
All 42 registered damage spells check magic resistance. 39 then use one save
for half. Dispel Evil, Gravity Focus and Earthquake skip the save. Combat later
applies a separate percentage keyed by attack ID, even for an unsaved hit.

**Balance baseline.** Keep legacy chances and outcomes as the starting point.
Keep the stat values and roll rules independently tunable in game code. The
cast-type switch is commented out (`spell_parser.c:428–441`), but damage still
selects and rolls saves (`magic.c:125–145,337–339`). Players initialize at zero
(`db.c:3190–3191`). Bless adds five points to magic saves (`magic.c:534–542`).
Loaded mobs default to half level on the four saves, with separate magic resistance
at zero and optional overrides (`db.c:1668–1694`). Test zero and nonzero values
so a disabled check cannot look correct simply because the target had no chance.

**Next question.** Can one damage rule cover all 42 defense sequences with a
required save stat or explicit `none`? Prove it with magic and physical saves.
Keep spell-specific behavior like Drain Life's gain between resistance and the
save visible for later. Compare exact order with a shared order for negating
penalties before porting them. Changing feedback or roll consumption needs an
explicit decision.

**Review lesson.** Make the boundary testable. A new effect leaves casting unchanged.
A new stat must work without a legacy code. Include the contracts in the architecture
test and try a declaration that would bypass validation, such as a key reassigned at runtime.

## Decisions to carry forward

- **Compose defenses from reusable rules.** Keep each stat's meaning consistent.
  Bind it to one check in code. The consequence depends on what the check protects
  against. A magic save halves Magic Missile damage but shortens Chill Touch's
  Strength penalty from 4 to 1 before its resistance check (legacy `magic.c:130–145,
  337,513–521`). Keep the response out of individual spell entries.
  A new save stat using the same roll should work through `ISavingThrow` without
  changing casting or damage.
- **Future builder tooling.** Explore generating JSON Schema from the same field
  declarations and catalogs used at load time. An editor could offer only saving
  throws compatible with the effect kind in the save field.
  Keep Lua result checks at runtime. The JSON shape and defaults are still open.

- **Use reusable duration renewal policies.** Armor and Bless share averaging.
  Keep modifier stacking separate. The proposed default for omitted renewal is average.
- **Support legacy random choices in all effect message templates.** Select at
  delivery per viewer, including application and expiry. Restore Armor's three variants.

- **Use `stat` and `modifier` for new content and future legacy imports.** Builders
  and the importer use the same keys. Keep existing zones unchanged and read their
  `Location` entries through a compatibility adapter.
- **Keep both source and origin for debugging and telemetry.** The active Bless affect
  supplies both modifiers. Its origin records what applied it, such as a spell, potion
  or scroll. Both modifiers share the origin of the latest successful application.
- **Keep the source of each modifier identifiable.** An optional stat breakdown can
  explain each contribution, including bonuses hidden by a cap. Keep the ordinary
  player display unchanged.
- **Each source calculates its modifier.** The stat determines how contributions combine
  and applies its limits. Slot-adjusted armor, flat item bonuses and the Armor spell
  all contribute to one `ArmorClass` stat. Apply the slot multiplier only to the armor rating.
- **Warn on known but unimplemented item modifiers.** Keep the item usable and apply
  every supported bonus. Show the inactive modifier in builder validation without
  failing the check. See [Malthus' thinking cap](#malthus-thinking-cap).
- **Fail builder validation for unknown or read-only modifier targets.** Report an error
  for a typo such as `Inteligence` or a direct bonus to `to_hit`. The server still starts.
  Skip only the invalid modifier and keep the item and its working bonuses.
- **Use individual types for character conditions.** Avoid a central condition enum. A condition
  can express presence alone (`Invisible`) or carry a value (`DamageReduction(50)`). The source
  affect tracks where the condition came from and when it ends.
- **Replace `AffectLocation` with registered, self-describing stat types.** Each stat owns how
  to read its base value, apply its limits and validate rules intrinsic to that stat. The resolver
  gathers contributions from gear and affects. The source generator automatically registers
  concrete `IStat` implementations in scope. Adding a stat takes its definition and tests.
- **Read stored and calculated stats through the same typed interface.** A caller can ask
  for maximum HP, THAC0 or a future derived combat stat without knowing how it was obtained.
- **Stat dependencies use effective values.** Resolve each dependency with its modifiers
  and limits before using it. If Strength totals 23 with a cap of 20, a future Carry
  Capacity stat receives 20. Level-up rolls explicitly read stored abilities for permanent growth.
- **Check stat dependencies at compile time.** Typed calculation parameters declare
  dependencies once. A C# source generator wires the calls and reports mistakes during the build.
- **Stats are read-only by default.** Each stat explicitly opts in to direct modifiers.
  Resolve contributions from current gear and active affects on read. Removing a source
  drops its contribution and leaves the base value untouched.
- **Use current balance when restoring a buff.** Remember which buff is active and how much time
  remains. Keep shared definitions and messages in content. Save additional per-cast state only
  where it makes a difference to gameplay. Preserve the accumulated Strength bonus until it expires.
- **Distinct AC spells stack.** Players routinely kept the whole set active. Renewing one spell
  should leave the others alone. Defer shared stacking groups and Sanctuary tiers.
- **Renew all of Bless together.** Recasting a timed buff replenishes some lost duration, up to a
  fresh cast. Both Bless bonuses get the same renewed duration. Keep both lines in player `stats`.
  This deliberately drops the asymmetric behaviour described [below](#armor-and-bless).
- **Keep the originating skill or spell available for messages.** Two abilities can produce the
  same effect and use different wording. A shared mechanic alone cannot select the right lines.
- **Separate definition, concrete effect and typed handler.** The definition holds the builder's
  formula. Evaluating it for this use produces an immutable instruction such as `Heal(7)`.
  `HealHandler` applies that amount to the target within the HP cap. It needs no Lua or casting level.
  Keep the parts of a mechanic easy to find together, as with command metadata and execution.
- **Effects describe themselves.** Each mechanic declares its stable name, purpose, parameters and
  formula inputs once. Validation, builder help and a future editor should read the same declaration.
  Keep mechanics modular and catch wiring mistakes at compile time where possible.
- **Compose ordinary spells from named effects in content.** Builders choose the operations and
  their order. Lua formulas supply values. The engine implements each operation once. Legacy Heal
  gives us a reason to express a sequence even though Meadow Mend only needs one effect.
  We chose the explicit `effects` format for the first job so builders can name the mechanic directly.
  Supporting sequences is a later job.
- **Separate activation, magic execution and effects.** Activation supplies the level and target.
  Casting owns knowledge, concentration and mana. Drinking a potion invokes the same spell at the
  item's level. Shared magic rules apply to both. A nonmagical skill can reuse healing directly.
  See the [no-magic room example](#where-casting-and-drinking-meet).
- **A number identifies a spell.** Content defines it, the engine determines whether it can run, and a
  character remembers proficiency separately. A rename preserves knowledge. Class content should own
  teaching and proficiency rules. Granting a spell for testing tells us nothing about who can learn it.
- **Keep readable definitions with unsupported mechanics.** Warn builders with the number, name and reason.
  Let the rest of the world load. Exclude the spell from casting. Preserve existing knowledge.
- **Builders reuse mechanics.** Ordinary spells and supported combinations belong in content. New mechanics
  can require code. Builders edit formulas for balance. The engine enforces rules such as HP caps and the
  existing `Attack` requirements for hostile actions.
- **Share behaviour across spells, skills and items, starting with spells.** Preserve source identity
  for messages, expiry and diagnostics. A mechanic needs the relevant source, target and level. It can
  work without knowing a particular spell number.

## What we mean by effect and affect

| Concept | Question | Example |
|---|---|---|
| Activation | What did someone do, and was it allowed? | Cast Armor, read a scroll, put on a helmet |
| Effect | What happens when it succeeds? | Restore HP, apply Armor, remove blindness |
| Affect | What condition remains, and when does it end? | Armor modifies armor class until it expires |

Healing changes HP immediately. There is nothing to tick. Casting Armor applies an affect whose modifier
continues to matter after the cast. Cure Blindness removes an affect.

### Replacing AffectLocation

**Agreed sequence after Stat Foundation.**

1. **Equipment modifiers (merged in #180).** Equipment uses typed modifiers. The importer
   writes the new format and both loaders validate bonuses through the same parser.
2. **Active affects.** Migrate timed modifiers and saves, retain source and origin, and
   retire `AffectLocation`. Keep the existing Armor and Bless spell classes for this step.
3. **Armor and Bless.** Move both spells into content and implement the agreed renewal
   rules for one or several modifiers sharing a lifetime.

**Equipment acceptance examples.** Load a test ring granting +10 to a test-only Fire
Resistance stat through the item loader. Equipping and removing it changes the stat by 10
without a location code or any special case in the loader. No fire damage rules are needed.
Separately, at #179 `LegacyLocations` reads both gear and affects. Once gear moves to its
own contribution source, only active affects should contribute through that adapter.
Base hitroll 1, a +3 ring and existing Bless +2 must give 6. Removing the ring leaves 3.
Expiring Bless first instead leaves 4. Check the breakdown agrees with each read.

**Verified in #179.** The Luck fixture has no legacy code. A test contribution source
supplies +3 from a charm and +2 from an affect. Base 4 resolves to 8 after the cap,
then 6 without the charm, for both players and mobs. At that point production gear and
affects still used location codes. The next migration should prove hitroll cannot qualify as a save.

The enum currently answers two different questions. Bless contributes +5 to saving magic.
A spell that allows a magic save needs to name the stat even when the target has no bonuses.
Keep that distinction when choosing the replacement.

**Agreed responsibilities.** Give each stat one self-describing definition. Stable content names
let builders refer to stats. Code can use the corresponding types directly.

```mermaid
flowchart LR
    Base["Strength reads base value · 13"] --> Sum["Resolver totals contributions · 25"]
    Gear["Gear · +7"] --> Sum
    Buff["Active Strength · +5"] --> Sum
    Sum --> Limit["Strength applies racial cap · 20"]
    Limit --> Value["Effective Strength · 20"]
```

**Permanent growth.** `PlayerProgression` uses stored abilities for level-up rolls. If a
character has 13 base Strength and a +5 buff, a permanent +1 raises the base to 14.
With a cap of 20 the player sees 19, then 14 when the buff expires. Keep progression
reading the base even when combat and derived stats read effective Strength.

**Expiry.** In the diagram the character keeps 13 base Strength throughout. On each read, `EffectiveStats`
sums the contributions still present and applies the cap. If the buff expires first, the gear
alone still brings Strength to 20. Subtracting 5 from the capped value would incorrectly give
15. Expiry just removes the affect. A stat accepting modifiers means it can receive these
contributions, with no need to change its base value.

**Validation example.** A +5 bonus is valid even when it would put this character over the
cap. Compute the limit after adding all contributions. Removing the gear leaves 18. Likewise
`MaxHit` has a minimum of 1, but a negative modifier is legal. The limit on maximum HP must
never rewrite current HP when a character changes gear.

**Calculated stats.** Maximum HP starts with a stored player value or a mob definition.
Gear and affects can change the total. THAC0 comes from class and level for a player,
with 20 for mobs and unknown classes. Both are values a caller can read for one combatant.

**Agreed boundary.** Enforce modifier eligibility at compile time for typed code and
when loading content for builders. Start with maximum HP as modifiable
and THAC0 as read-only, matching today's mechanics.

**Shipped in #179.** The generator wires five effective inputs to `ToHit.Calculate`.
Strength and Hitroll own their base and limits. Exceptional Strength, Intelligence and
Wisdom use the restricted `LegacyReads` adapter. Bless adds 2 to hitroll, raising the
bonus by 2 while THAC0 stays unchanged. Combat still rolls against the victim.

The generator diagnoses unsupported inputs and cycles. It emits the validated key as
a literal. Calculating a stat from typed dependencies and accepting direct modifiers
on that same stat remains future work, as in the Carry Capacity example.

#### Registration options

**Decision — C.** The generator discovers concrete partial stat types in
`EliteMud.Application` through `IStat`. Declare a constant expression such as
`public static string Key => "hitroll";`. Effects retain their existing registration.

**Test isolation.** Keep test stats in `EliteMud.Tests`, which compiles separately.
Exercise discovery in a test compilation containing a fixture stat. Verify that its key
resolves there and is absent from the production catalog used by the server and `--validate`.
This keeps test concerns out of production stat definitions.

All three can use typed contracts and generated code. Registration determines catalog
membership. Modifier eligibility is a separate capability in every option.

| Option | What registers a stat? | Trade-off |
|---|---|---|
| A | An entry in a central list | Easy to audit or select a subset. A new stat needs a second edit and an omission check. |
| B | An attribute such as `[Stat("hitroll")]` on the type | Explicit local opt-in and a literal key. Check for missing attributes on intended stats. |
| C | A concrete implementation of `IStat` in scope | No extra opt-in to forget. Every matching implementation joins, including experimental ones unless excluded. |

With B, keep the interface for the contract and the attribute for registration. With C,
require a key the generator can read at build time if it must diagnose duplicate keys.
Missing registrations can only be diagnosed when the generator has evidence of intent,
such as a required dependency or a convention covering all concrete stat types.

**Builder validation.** Extend the existing shared startup and `--validate` checks.
Use the catalog to catch valid JSON with an unknown stat key or an illegal modifier
target. Report the affected file and field, the offending value and a useful correction.
For example, suggest `hitroll` for `hitrol` and explain why THAC0 cannot take a bonus.
These are proposed diagnostics for the new model.

**Open design example.** A mob's base magic save comes from its definition or defaults to
half its level. The stat can supply that value. A separate saving throw rule rolls against
the resolved total. A typed saving throw contract could restrict which stats the rule accepts.
Keep negative totals valid as covered by `EffectiveStatsTests`. The current magic resistance
limit of 85 applies only to its roll and must not silently become a cap on the displayed stat.

**Design example.** A character with a base hitroll of 1, a ring granting +3 and Bless granting
+2 has 6 hitroll. Removing the ring leaves 3. Bless expiring leaves 1. The stat exists throughout.
One option is a typed stat such as `Hitroll` and a contribution such as `Modifier<Hitroll>(2)`.
Conditions such as `Invisible` need no numeric amount. Sharing a source and lifetime does not
require every property to combine the same way.

**Compatibility.** At `15a0d50`, `EffectiveStats` uses the enum for base values, gear, affects,
caps and saves. `ContentLoader` reads item location names and `CharacterMapper` persists numeric
locations. Preserve both at the boundaries. Cover the existing rule that both `Armor` (15) and
`ArmorClass` (17) contribute to effective AC. These are location codes, separate from spell IDs
and saved affect types.

**Concrete migration trap.** Saved C# location 15 means `Armor`. Legacy object import index 15
means `Gold` and index 17 means `Armor` (`LegacyImportLookup.ApplyFromIndex`). Decode each
format on its own terms. Test flat AC and slot-adjusted armor together to catch double scaling.

**Agreed AC example.** With base AC 100, body armor rated 3 contributes −9 after
the equipment multiplier. An explicit −2 bonus on the same item and a −20 Armor spell
bring AC to 69. Removing the item leaves 80. The spell expiring then restores 100.
Only the equipment conversion needs to know the slot multiplier.

**Agreed breakdown.** In the AC example, show both contributions from the same armor
piece (−9 and −2), the Armor affect (−20), the gear subtotal (−11) and effective AC (69).
Use the same rules as combat. For capped stats, keep each full contribution visible
alongside the total before limits and the effective value.

**Proposed test.** Equip two identical +2 hitroll rings in different slots and apply
Bless (+2). With base hitroll 1, the breakdown must identify three contributions and
agree with the ordinary read of 7. Remove one ring and verify the other ring and Bless
remain identifiable at 5. At `9d3171f`, equipment exposes the slot and object instance.
An affect's optional `Source` is display text. A shared label alone cannot distinguish
two sources. Build detail on demand from the live sources.

#### Builder modifiers

**Agreed direction (B).** Use the same vocabulary for item bonuses and future timed
affects. This example shows a new item bonus and the existing equivalent.

```json
{ "modifiers": [{ "stat": "hitroll", "modifier": 2 }] }
```

```json
{ "Affects": [{ "Location": "Hitroll", "Modifier": 2 }] }
```

Both should resolve to exactly one +2 contribution through the same stat catalog.

**Agreed importer behaviour.** At `9d3171f`, the legacy importer writes the older
shape. Change future imports to emit `modifiers`. Test that legacy object entry
`A` with location 18 and amount 2 produces the first example and loads identically
to the second. Preserve known inactive entries such as Age +40 for validation.
Keep old aliases in the adapter. Leave existing zones untouched and update the
content schema when the loader supports the new format.

**Conflict rule in #180.** An empty legacy `Affects` array may accompany `modifiers`
because the old importer routinely emitted it. For a populated legacy list alongside
`modifiers`, `--validate` reports an error
and the server uses only `modifiers` for explicit bonuses. An old +2 hitroll and a new
+3 give +3. The item's own armor rating still contributes separately. For example,
body armor rated 3 also gives −9 AC, counted once.

#### Malthus' thinking cap

Object 1820 in [The Chessboard](../../zones/zone_018_The%20Chessboard.json#L8984)
combines Intelligence +2, Wisdom +2, Age +40 and Mana +40. At `15a0d50` the zone
loader maps Mana to maximum mana and silently maps Age to `None`. The legacy importer
recognizes Age (index 9). A typo such as `Agge` currently ends up with the same result.

At `9d3171f`, `LegacyLocations` owns the mappings for Strength and Hitroll.
Stat contracts have no location codes. Intelligence and Wisdom still receive gear
bonuses through the old resolver even though the catalog lists them as read-only.

**Implemented in #180.** Intelligence and Wisdom are now modifiable. Old names and
numbers stay in format-specific adapters. A new stat can receive an item bonus by key
without allocating an enum value.

```mermaid
flowchart LR
    Item["Item · Mana +40"] --> Names["Item name adapter"]
    Save["Saved location 12"] --> Codes["Save adapter"]
    Names --> Max["Maximum mana"]
    Codes --> Max
    Max --> Read["Resolve contributions and limits"]
    Age["Item · Age +40"] --> Warning["Known legacy field · report as inactive"]
```

**Agreed behaviour.** Keep the cap usable with +2 Intelligence, +2 Wisdom and +40 maximum
mana. Leave Age +40 inactive. Report a warning in `--validate` identifying item 1820
and the Age field. This warning alone must leave validation successful.
Test that equipping and removing the cap changes maximum mana by 40 and leaves current
mana alone. No age mechanic or change to the original item is implied.

### When one affect changes several things

**Design proposal.** An active affect owns a source and lifetime. It may contribute numeric
modifiers, conditions that other rules check, or both. The rule using a condition decides how
it interacts with others. For example, blindness blocks ordinary sight in a dark room even
with Infravision. Curing blindness restores night vision if Infravision is still active.

```mermaid
flowchart LR
    Source["Invisibility spell"] --> Active["One timed affect"]
    Active --> AC["−40 armor class"]
    Active --> Invisible["Invisible"]
    AC --> Stats["Effective stats"]
    Invisible --> Sight["Visibility rules"]
    Detect["Observer has Detect Invisibility"] --> Sight
```

| Legacy example | Contribution | Where the game uses it |
|---|---|---|
| Infravision | Infrared sight | Light check in `utils.h:431–439` |
| Invisibility | Invisible and −40 AC | `magic.c:651–662`, observer check in `utils.h:435–439` |
| Blindness | Blind, −4 hitroll and +40 AC | `magic.c:576–586`, light check in `utils.h:431` |
| Sneak | Silent movement until expiry or toggled off | `act.other.c:229–257`, movement text in `act.movement.c:161–202` |
| Sanctuary | Protection that halves incoming damage | `magic.c:685–691`, before the cap in `fight.c:852–856` |

Seeing an invisible target and removing its Invisibility are different operations. One observer
can see through the concealment while the target retains the AC bonus. A useful test is whether
ending the source also removes every contribution it supplied. Start with numeric modifiers for
Armor and Bless. These examples inform the design without expanding that job.

### Armor and Bless

#### Factory draft after #182

**Builder test.** Copy Bless to a fresh spell ID, give it a new name, change a bonus
and its messages. Validate, cast on players and mobs, recast, save, reload and expire
without a new class, registration or special case. Original Bless and the copy coexist.

**Proposed JSON.** Keep one effect per spell and use the equipment modifier vocabulary.
This fragment is illustrative. The spell supplies its ID, display name and targeting.

```json
{
  "effects": [{
    "kind": "apply_affect",
    "duration": 6,
    "renewal": "average",
    "modifiers": [
      { "stat": "hitroll", "modifier": 2 },
      { "stat": "saving_magic", "modifier": 5 }
    ],
    "messages": {
      "recipient": "You feel righteous.",
      "wearOff": "You feel less righteous."
    }
  }]
}
```

Armor uses duration 24, one `armor_class` modifier of −20 and its existing messages.
Keep spell IDs 1 and 3. Preserve the counter convention and existing command display.
Test a successful same-source recast at counter 2. Armor becomes 13 and Bless becomes
4 for both bonuses. Neither stacks magnitude. At counter 0, Bless renews to 3 and
expires four ticks later. A failed cast leaves the original timer and origin alone.

**Architecture boundary.** Bind one reusable definition per spell at load time.
The effect handler uses it for application and renewal. The existing definition lookup
uses it for silent restore. Preserve #181 saves. Keep concrete mechanics out of casting,
the tick loop, persistence and stat resolution. Remove both spell classes and exercise
the existing effect architecture guard. Keep healing unchanged.

**Validation.** A bad modifier must prevent the whole spell from binding. Report the
spell and offending field in builder checks. Keep the two shipped spells on fixed
numbers. Defer Strength stacking and item activation.

#### Numbers and formulas

**Verified in #182.** Declare defaults as content inputs. At registration,
validate every default through its field reader with the catalog's own stats and
formula rules. Include nested defaults even when every spell supplies an override.
For example, reject a default of `to_hit` at `modifiers[].stat` for the same reason
as an explicit read-only target. Keep the resolved values typed.

**Preferred direction.** Accept JSON integers and Lua formulas for duration and each
modifier. Keep the same field names. Consider a test spell at invocation level 20.

```json
{
  "duration": "return 4 + div(level, 2)",
  "modifiers": [
    { "stat": "hitroll", "modifier": 2 },
    { "stat": "saving_magic", "modifier": "return 1 + div(level, 10)" }
  ]
}
```

Expect counter 14, +2 hitroll and +3 saving magic. Use the saved invocation level
when restoring modifiers. Keep the remaining counter. A random duration rolls once
per successful application. Defer random modifier amounts until a save can preserve
the roll. Random message choices remain independent.

**Agreed split.** At `b2a0a05`, `EffectKind.Bind` expects required text fields and
`BoundFields` treats them as formulas. First prove a test effect can bind nested
modifiers, optional fields and messages through the existing catalog. Keep heal
working. Share the rules between builder checks and execution. Restrict modifier
formulas to deterministic helpers, including through the Lua math table. A sample
evaluation alone misses branches such as a random roll only above level 10.
Then implement `apply_affect`, renewal, message delivery and the two conversions.

#### Renewal policies

**Agreed direction.** Resolve a named policy at content binding. Give it the remaining
and fresh duration counters once per successful same-source recast. The policy has
no reason to know the spell, stat, modifier count or messages. A fresh cast uses the
fresh duration. Restore uses the saved duration. Neither invokes renewal.

**Proposed first scope.** Register only `average` for production. Omission selects
`average` and an unknown name fails validation. Prove extensibility with a test-only
policy that returns the fresh duration, without edits to casting or `ApplyAffect`.
Use an odd sum in tests. Bless at 1 with fresh 6 yields 3 for both bonuses.

#### Armor messages

| When | Legacy recipient text | Source |
|---|---|---|
| Successful application or recast | `You feel someone protecting you.` | `magic.c:526–533` |
| Checking score while active | `You feel protected.` | `act.informative.c:1233–1234` |
| Expiry | `You feel {less protected^little exposed^less armored}.` | `spell_parser.c:1082,56–64` |

Expiry selects one phrase. Bless has a single wear-off line (`spell_parser.c:1084`).
Other listeners, including a recipient distinct from the caster, can also hear the
generic incantation (`spell_parser.c:309–323`). The caster gets `Ok.` on success
(`spell_parser.c:871–872`). Keep those separate from the affect's own messages.

At `b2a0a05`, `ArmorSpell` uses only “You feel less protected.” on expiry.
`GameTickService` sends that text directly. Route expiry through the same choice
logic as `ActMessenger`. Application and heal messages already use that path.
Choose once per viewer at delivery, before substituting names and other literal text.
Use controlled randomness to exercise each Armor ending. Require one line per expiry,
no literal braces and no output on restore. Plain messages stay unchanged.
Treat the score line as a separate display decision.

#### Legacy behaviour and comparisons

**Exploration, 14 December 2026.** Armor changes armor class by −20 for 24 game hours. Bless
adds 2 to hitroll and 5 to the saving throw against magic for 6 game hours. That save is a
different stat from magic resistance. Both spells tell the recipient once when applied.

**Player recollection.** Hitroll was the main reason to cast Bless. Ordinary players saw the name
Bless twice in `stats`. Neither line identified the stat or the size of the bonus. Preserve this
display with either lifetime model. The surviving code prints the duration counter plus one and
the spell name for each affect. Only viewers at `LEVEL_DEITY` or above see modifier details
(`act.wizard.c:1365–1404`).

For Magic Missile, a magic save halves damage. Bless raises a 10% save to 15%, for example,
after the separate magic resistance check (`handler.c:174`, `spell_parser.c:328–353`,
`magic.c:130–146`). How valuable that felt in play is a separate question.

**Agreed behaviour, proposed representation.** Calculate one duration for the whole buff.
Two visible entries can share one timer.

```mermaid
flowchart TD
    A["Recast Bless"] --> Timer["Renew the duration once"]
    Timer --> Hit["Hitroll +2"]
    Timer --> Save["Saving magic +5"]
    Hit --> Left["Stats · Bless"]
    Save --> Right["Stats · Bless"]
```

In C# at `15a0d50`, `BlessSpell` evaluates duration once and creates two `Affect` records.
`AffectsCommand` displays each separately. `AffectList.Add` replaces both on a recast.
`GameTickService.ProcessAffects` groups simultaneous expirations by type for one message.
Zero is the final active hour, so a fresh duration of 6 expires on the seventh tick.

**Recast with both internal duration counters at 2.** Legacy `stats` would show 3 hours.
The counters immediately after casting differ.

| Implementation | Hitroll | Saving magic |
|---|---:|---:|
| Current C# replaces both | 6 | 6 |
| Surviving C code, traced by hand | 4 | 3 |
| One shared timer, if we average once | 4 | 4 |

In `magic.c:534–544`, Bless reuses the same structure for both calls to `affect_join`.
`handler.c:421–449` updates the incoming duration in place when spell number and stat match.
The first average is (6 + 2) / 2 = 4. The next starts at 4 and gives (4 + 2) / 2 = 3.
Saving magic appears first because it is added last at the head of the list (`handler.c:345–348`).

**Remembered live behaviour.** The owner recalls that stacking Bless added duration only to
saving magic. No specific pair of displayed durations was recalled. The surviving C source
doesn't reproduce that rule. With both counters at 4, integer division gives 5 for hitroll
and 4 for saving magic. Recasting immediately with both at 6 leaves both at 6.
The owner recalls partial renewal across buffs. Regardless of which Bless bonus benefited in the
live game, renewing just one bonus is explicitly unwanted in the rewrite.

### Renewing a buff before a fight

With one hour of Sanctuary left, players could recast and start a short fight with three hours
of protection, or wait for expiry and cast fresh for five. The surviving C source matches this
example exactly. Sanctuary starts at counter 4 (`magic.c:685–691`). Zero is still active, and
`stats` shows the counter plus one (`act.wizard.c:1388–1389`). At one hour remaining, averaging
the old and new counters gives (0 + 4) / 2 = 2, displayed as 3. Recasting it immediately again
would show 4. Integer division rounds down.

**Proposed arithmetic from the C source.** Armor, Bless and Sanctuary all request duration
averaging. For these spells, average the remaining and fresh durations once, rounding down.
With one hour showing, Armor goes to 13 of 25, Sanctuary to 3 of 5 and both Bless lines to
4 of 7. The surviving C code instead gives 4 hours of hitroll and 2 of saving magic.
The current C# replacement rule gives both 7. Recasting should leave the +2 and +5 unchanged.

### Strength and recasting

The owner remembers Strength as one of the most valuable levelling spells. Going from 13 to 18
can unlock an existing exceptional Strength score. At the racial cap, more Strength adds nothing
while the character stays capped. The spell modifies STR alone (`handler.c:133`). At effective
STR 18, the lookup uses the character's separate exceptional score (`utils.h:225`, `constants.c:2492–2524`).

The 13 December journal entry *One tick of Sanctuary left* records repeatedly casting Strength
to reach the racial maximum. The earlier discussion already identified two separate decisions
for the same timed buff. How much time remains? How large is each modifier?

| Spell | Duration on recast | Modifier on recast |
|---|---|---|
| Armor | Average remaining and fresh | Average the two AC modifiers. −20 stays −20. |
| Bless, proposed correction | Average once for both bonuses | Keep +2 hitroll and +5 saving magic on equal recasts. |
| Strength | Average remaining and fresh | Add to the existing Strength bonus. |

In `magic.c:721–726`, Strength gives +1 through invocation level 18 and +2 above. Its duration
uses the caster's level, which can differ from the invocation level for item magic. At caster
level 20 a fresh counter is 14. With 4 remaining, a second level 20 cast gives a counter of
9 and raises the modifier from +2 to +4. Both points gained on the recast expire with the original
bonus. Gear and affects contribute before the racial cap is applied (`handler.c:279–324`).

`affect_join` (`handler.c:421–449`) combines matching timed modifiers and leaves innate and
permanent matches alone. Chill Touch and Spectre Touch also add their respective Strength
penalties (`magic.c:513–522`). A single “stackable” setting would hide these distinctions.
Strength is a design example for the Armor and Bless work. Its implementation can wait.

### Identifying an affect

**Legacy example.** Armor and Bless are the only current timed buff spells. They have no shared
replacement rule. In the C source, Bless (3) and Mage Gauntlets (70) each grant +2 hitroll
(`magic.c:534–544,777–783`). The spell number identifies the source (`magic.c:510`).
`affect_join` matches spell number and stat, regardless of caster. Different spells can add
to the same stat (`handler.c:166,421–449`).

**Gameplay test.** Armor (−20 AC) and Vorpal Plating (−30 AC) together contribute −50 AC.
Recasting Armor renews only Armor. When Vorpal Plating expires, Armor still contributes −20 AC.
The owner recalls using all the AC spells together as standard practice.

**Proposal for timed spell buffs.** Renew by source `SpellId` on the recipient. A second cleric
renews Bless. Mage Gauntlets contributes separately. Together they give +4 hitroll and +5 saving
magic. If Bless expires first, +2 hitroll remains. Defer shared replacement groups until an
actual pair of spells needs one.

**Compatibility.** Today `AffectType` controls replacement,
display and removal. Its Armor and Bless values (15 and 16) differ from the spell IDs (1 and 3).
`CharacterMapper` saves those affect types. Preserve old saves when exploring source identity.

**Proposal.** One apply-affect operation creates one timed condition with a source and one or
more modifiers. This fits the single-effect limit. Test renewal with both players and mobs
and check that swapping the order of the modifiers makes no difference.

### Source and origin

| What happened | Modifier source | Origin of this application |
|---|---|---|
| Drink a Holy Potion | Bless | Holy Potion |
| A cleric renews Bless | Bless | Bless spell |

**Agreed behaviour.** A successful renewal updates the origin for the entire affect.
A failed renewal leaves it unchanged. If a potion grants +2 Strength and a spell adds
another +2, the active bonus is +4 and the latest origin is the spell. A renewal event
can report the +2 change separately from the +4 total.

**Persistence proposal.** Save a lightweight reference to the latest successful origin.
Future telemetry can record each application and renewal separately. Allow an unknown
origin when an older save only tells us that Bless is active.

### Restoring active buffs

**Agreed recovery for an unreadable collection (C).** Allow login, warn and start
with no active affects. Preserve the original text separately for repair. New buffs
work and save normally. Keep the original exactly once through repeated saves,
including saves with no active buffs. Null and empty saves remain ordinary empty saves.

**Agreed recovery for individual records.** At `47bc266`, `CharacterMapper` reads the entire affect list
through `SavedJson.Read<List<AffectDto>>`. A string in one numeric duration field can
make the whole list load as empty and the next save overwrite it. In both formats,
isolate malformed entries, warn with the character, entry and offending field, and
preserve the original entry across saves. It grants no bonus and does not tick.
Valid siblings continue normally. After a tick and a reload, Bless should show 4
instead of 5 while Armor's invalid duration remains untouched. Restore Armor once
on a later load when the data can be interpreted safely.

**Agreed principle.** Preserve the facts of the application and use current content for
the rules. Armor gives −20 AC at every level. A character who logs out with 12 ticks
left returns with −20 AC for 12 ticks. Restoring a buff must not replay the cast,
charge mana, announce it or reset time.

**Rebalance test.** Change the fixed bonus to −30 and the starting duration in a test
fixture only. Restoring the same save should give −30 AC for the original 12 ticks.

**Level-dependent example.** Suppose a fictional ward grants one point of resistance
per invocation level. A level 40 scroll gives a level 10 reader +40. If the reader
levels up, restoring the ward still uses 40. Preserve that input when it matters.
Keep rolled outcomes so login cannot reroll a bonus.

At `15a0d50`, `CharacterMapper` saves only active affects, but each modifier carries its own duration,
value, source and messages. The proposed format for today's fixed bonuses needs one reference and
one timer per active spell. Bless can still produce two lines in `stats`.

```mermaid
flowchart LR
    Save["Character save · Armor 1 · 12 ticks left"] --> Restore["Restore active buff"]
    Content["Armor definition · −20 AC"] --> Restore
    Restore --> Active["−20 AC for 12 ticks"]
```

**Compatibility.** Count remaining ticks explicitly in this example. The current zero counter is
still active for one tick. Preserve that last tick and map old affect types to the correct sources.

**Agreed exception.** Strength from casts at levels 10, 20 and 20 adds +1, +2 and +2. Save the
accumulated +5 with its source and remaining time. Keep that +5 across a rebalance. A later cast
adds its contribution using the current formula. Apply the racial cap when computing effective
Strength, so temporarily wearing gear that reaches the cap cannot erase the earned bonus.

**At the cap, the buff stays active and its timer keeps running.** With base STR 13, a +5 buff
and a racial cap of 20, equipping +7 STR gear gives 20. Remove the gear before expiry and STR
returns to 18. If the buff expires while the gear is on, removing the gear leaves 13.

**Superseded.** The next three rules no longer hold: a saved affect the game can't use at
login is dropped with a warning, and the old formats are no longer read
([unusable affects](../intents/42-unusable-affects-dropped.md)).

**Agreed recovery rule (C).** If a saved affect's definition is unavailable, warn and
preserve the entry across saves. It grants no benefit and its timer stays frozen even
while the character is online. Resume on the first login that can resolve the definition.
Missing origin information alone leaves a known affect active.

**Agreed Bless migration.** If either old bonus is active, restore one complete Bless
using the longest surviving counter. Warn when one active bonus is missing or the
counters disagree. Hitroll at 2 hours and saving magic at 5 become one Bless showing
5 hours for both bonuses. A lone bonus at zero restores both for one final tick.
If neither survives, restore nothing. This repair applies only when reading old saves.

**Agreed fallback for missing invocation level.** If a changed formula needs a level
absent from an old save, warn and preserve the saved amount across logins until expiry
or successful replacement. Never guess the level from the recipient. A failed cast
leaves the fallback intact. A successful replacement uses the current formula and
records the actual invocation level. Fixed bonuses still use current balance.

### One healing operation, several spells

**Agreed direction.** Read each row from left to right. The arrows show execution order.

```mermaid
flowchart LR
    Mend["Meadow Mend"] --> Seven["Restore HP · 7"]
    Light["Cure Light"] --> LightRoll["Restore HP · 1d8 + 1 + floor(level / 16)"]
    Critic["Cure Critic"] --> CriticRoll["Restore HP · 3d8 + 3"]
    Full["Heal"] --> Clear["Remove blindness"] --> BigRoll["Restore HP · 100 + 3d8"]
```

**First step.** Move the two cures' formulas into the same `heal` effect a builder would use
for Meadow Mend. Keep the existing spells' messages, costs and identities. Check
the whole definition before making it available. Until removal is supported, legacy Heal must stay
unavailable even though the engine understands the HP restoration part.

### Two ways to share behaviour

**Agreed spell reuse and proposed equipment behaviour.** A potion and a scroll can reuse the whole
spell. A helmet and a spell can grant the same ability while keeping separate lifetimes.

```mermaid
flowchart TD
    Cast["Cast Meadow Mend"] -->|Caster level| Mend["Meadow Mend"]
    Potion["Drink potion"] -->|Item level| Mend
    Scroll["Read scroll"] -->|Item level| Mend
    Mend --> Heal["Restore HP up to the target's maximum"]

    Sight["Cast Infravision"] --> Timed["Timed affect"]
    Timed -->|Until expiry or removal| Vision["Can see in the dark"]
    Helmet["Equip enchanted helmet"] -->|While worn| Vision
```

**Invoke the same spell.** Legacy potions and scrolls reference up to three spells and supply an item
level. A potion targets the drinker. A scroll can target someone else. A change to Meadow Mend's formula
should reach both without copying the formula into either item.

**Contribute the same property.** Imagine wearing a helmet that grants Infravision while a timed
Infravision spell is active. Vision cares whether the character can see in the dark. Taking off the helmet
should leave the spell working. Letting the spell expire first should leave the helmet working. This is
a proposed overlap test. Equipment needn't cast a spell to provide a property.

**Later — Sanctuary tiers.** The owner suggested a weaker Sanctuary for levelling, perhaps 20%
damage reduction. It should never compound with full Sanctuary. Keep source identity separate
from the rule for combining protections. Whether the stronger one replaces or temporarily
suppresses the weaker one is open. Leave both the new spell and stacking groups out of Armor
and Bless.

### Where casting and drinking meet

**Agreed 14 December 2026.** Let the activation supply the level. Change Meadow Mend's
test formula from `return 7` to `return level` so we can tell which level it used. Start each example
at 50/100 HP.

| Action | Level passed to the spell | Result in an ordinary room |
|---|---|---|
| Level 20 character successfully casts on self | 20 from the caster | 70 HP |
| Same character drinks a level 5 potion | 5 from the potion | 55 HP, even with no spell knowledge |

In legacy `spell_parser.c`, casting checks concentration and passes the character's level (866–879).
Drinking supplies the item level and targets the drinker (629–646). Both reach `call_magic` (401–412),
which blocks magic in a no-magic room. The potion is consumed even when the magic fails.

```mermaid
flowchart TD
    Cast["Cast on self"] --> Check["Check knowledge, mana and concentration"]
    Check -->|Success, level 20| Magic{"Does the room allow magic?"}
    Drink["Drink and consume potion"] -->|Level 5| Magic
    Magic -->|Yes| Formula["Evaluate Meadow Mend at the supplied level"]
    Magic -->|No| Fizzle["Fizzle without healing"]
    Formula --> Heal["Restore HP up to maximum"]
    Aid["Possible nonmagical First Aid skill"] -.->|Amount| Heal
```

If a potion calls healing directly, it bypasses the room check. If it goes through the full cast,
it inherits a proficiency roll and mana cost. Sharing spell execution after activation preserves both
legacy cases. The healing operation itself only needs the target and amount to change HP.

### Who executes a heal?

**Chosen direction — typed effect handlers.** Each spell supplies its own amount formula.
The handler can change how HP restoration works in one place, independently of spell identity.

```mermaid
flowchart LR
    Mend["Meadow Mend · return 7"] --> Evaluate["Evaluate for this cast"]
    Evaluate --> Fixed["Heal(7)"]
    Fixed --> Handler["HealHandler"]
    Handler --> HP["98 of 100 HP becomes 100"]
```

Cure Light rolls fresh dice on each successful cast. A skill can supply a calculated amount directly.
Legacy Drain Life uses one damage roll twice. A roll of 80 grants the caster 20 HP before the victim's
save, even if the victim ultimately loses only 40. Sharing that roll is a future design test.
Legacy adds HP directly here (`magic.c:296–300`), so check its cap behaviour before reusing ordinary healing.

We considered direct calls from spell execution and a central switch over effect kinds. A typed
handler keeps each mechanic's dependencies local. The command precedent is `[Command]` metadata
beside an `ICommand` implementation. Effects also carry builder-supplied values that vary per spell.

### Meadow Mend branch review

At `355ca10`, `HealHandler` owns the HP change. The old healing branch in `SpellCasting.Help`
remains. Casting now takes a `HealHandler`, calls `ISpellHandler.HealAt` and formats the healing
messages. `EffectSpell` knows the amount parameter, validation and formula for healing.

**Merged in #178.** When loading content, bind the effect kind to a typed implementation.
After a successful cast, pass the actor, target and level to the prepared operation. Keep the
spell identity available to the message code. Only the effect implementation needs the heal handler.

```mermaid
flowchart LR
    Cast["SpellCasting"] --> Run["Run the bound helpful effect"]
    Run --> Heal["Evaluate amount and apply HealHandler"]
    Heal --> Result["Actual HP restored"]
    Result --> Text["Spell messages"]
    Source["Source spell"] --> Text
```

Test the boundary with an imagined restore-movement effect. Adding it should require its own
definition, handler, registration and wording, with no new method on `ISpellHandler` or branch in
`SpellCasting`. Keep hostile execution behind `Attack`. This example adds no second production effect.

**Verified in #178.** Explicit registration pairs typed instances. Binding attaches the handler.
The test-only `test-mark` uses `value` instead of `amount`, casts through the command and produces
a typed result alongside messages. `EffectRuleTests.Casting_KnowsNoKindOfEffect` guards
`SpellCasting`, `ISpellHandler`, `EffectSpell` and `CastCommand` against concrete effect dependencies. Old `Self` heals keep the `meadow mend.healingFormula` diagnostic path.
Conflicting definitions stay inspectable and unavailable.

### Gear swapping between ticks

The owner recalls building sets around tick timing. Wear the regen kit for its high HP and mana
maxima at the tick. Switch to damage or armor class gear, cast or attack, then put the regen kit
back on before the next tick. **110/100 HP is a valid state.** An ordinary gear change must preserve
current HP and mana even when it lowers their maxima (`handler.c:154–156,975–993`).

| At 110/100 HP | Surviving C source | Merged at `15a0d50` |
|---|---|---|
| Stay in the damage kit through a normal regen tick | HP falls to 100. Mana also caps at its current maximum (`limits.c:591–594`). | Both stay above their maxima if already over them (`RegenerationService.cs:109–120`). |
| Receive a seven-point cure before switching back | HP falls to 100 (`magic.c:461`). The full-health message uses final HP (`magic.c:478,488`). | HP stays at 110. Both `Healed.Restored` and the message report zero. |

**Agreed legacy gameplay target.** The owner confirmed these outcomes for a seven-point heal.
Cap the gain at the missing HP. Preserve any excess from gear swapping. This follows the remembered
live game and deliberately differs from the surviving C calculation at `magic.c:461` when above
maximum. Regeneration timing remains a separate question.

| Before | After | HP restored |
|---|---|---:|
| 50/100 | 57/100 | 7 |
| 98/100 | 100/100 | 2 |
| 100/100 | 100/100 | 0 |
| 110/100 | 110/100 | 0 |

### Healing messages

Legacy Cure Light uses different lines for self and other, partial and full healing, and each
audience (`lib/misc/messages:762–771`, selected in `magic.c:470–495`). Quick Fix and Flesh Restore
borrow Cure Light's lines while retaining their own identities (`magic.c:442–455`).

**Future message design.** The merged handler reports the actual gain. Choosing legacy full-health
lines would also require knowing whether the target ended at maximum HP.
The caller still knows the source, actor and target. Combine those facts when choosing the message.

```mermaid
flowchart TD
    Source["Skill or spell"] --> Words["Own or shared messages"]
    Words --> Select["Select wording"]
    Result["Healing result · actual gain and full health"] --> Select
    Audience["Actor, target and audience"] --> Select
    Select --> Render["Render for each recipient"]
```

Both 50 → 57 and 93 → 100 restore seven points. Only the second uses the full-health line.
98 → 100 restores two and also uses that line. A builder might override only Meadow Mend's
full-health line for the recipient. Existing C# cures can keep their current wording while we
decide how to represent shared messages and overrides.

### Later — combat numbers and telemetry

Keep the skill or spell's normal wording and append a number such as `[100]` to the combat log
each round. At `f672730`, `SpellCasting.Damage` already appends the damage outcome to individual
spell hits. For a round with hits of 60 and 40, decide later whether to show `[60]` and `[40]`
on the individual lines or `[100]` for the round.

Structured outcomes could also support combat and healing telemetry. For example, Meadow Mend
at 98/100 HP requested seven and restored two. Keep the source and those quantities distinguishable
without parsing player messages. Telemetry and combat log changes are outside the first job.

### How does the engine find effects?

**Option A shipped.** `GameEffects.Catalog` pairs each effect kind with a handler through
`.Add(new HealEffect(), new HealHandler(stats))`. Startup and `--validate` use the same catalog.
The five class-based spells still use reflection. Adding another cure requires only content.

```mermaid
flowchart TD
    Explicit["A · Shipped · Explicit registration"] --> Catalog["Available effects"]
    Scan["B · Alternative · Runtime discovery"] -.-> Catalog
    Generate["C · Alternative · Source generation"] -.-> Catalog
    Catalog --> Loader["Validate and bind spell definitions"]
    Catalog --> Editor["Future editor lists effects and inputs"]
    Loader --> Cast["Cast using the bound operation"]
```

`HealEffect.Amount` is a required `NumberFormula<LevelInputs>`. The same declaration supports
validation and evaluation. The catalog pairs the handler at load time. The cast supplies the level.

| Mistake | Detection |
|---|---|
| Mismatched kind and handler | C# compiler checks both instruction and result types |
| Duplicate kind | Startup fails when registering the second entry |
| Unknown kind, missing amount or unexpected field | Binding reports a problem and leaves that spell unavailable |
| Broken Lua on a supported spell | Formula checks fail startup and report the location in `--validate` |

## What the merged game does

`SpellRegistry.Find` resolves numbers and prefixes among playable spells for `cast`. The lowest
playable number wins. The admin command `skillset` takes the full name, slug or number of any skill
or spell instead. `spells` still shows a known spell if its definition exists but is unavailable.
A missing definition stays out of the list.

The [SpellId job](https://github.com/xergon85/EliteMUD-CS/pull/177) fixed persistence. Save and reload
preserve 80% and the last gain time even with the definition absent. Old save names still resolve.
A saved 150% loads with a warning and saves at 100%. The earlier experiment at `8fd810b` predates this fix.
999 is only a fixture. Permanent number allocation remains open.

## First job — a builder can cast Meadow Mend

**Completed in #178.** A builder copies the converted
Cure Light into test content, changes the ID and name, and edits the amount. Relevant fields only:

```json
{
  "id": 999,
  "name": "meadow mend",
  "targetType": "SingleAlly",
  "effects": [
    { "kind": "heal", "amount": "return 7" }
  ]
}
```

Version 2 moves both cures to `effects[0].amount` with their existing formulas. The loader
adapts version 1 `mechanics.healingFormula`, retaining its diagnostic location. An adapted heal
can target `Self` or `SingleAlly`. New effects require `SingleAlly`. See the [content schema](../content-schema.md).

| Builder experiment | Expected result |
|---|---|
| Copy Cure Light as 999, name it Meadow Mend and set the formula to `return 7`. | Grant by ID, cast by name. A successful cast takes 50/100 to 57, costs eight mana and imposes one round of wait. |
| Cast by number at an ally with 98/100 HP. | The ally reaches 100. The message names Meadow Mend and reports two HP restored. |
| Cast at an ally with 110/100 HP after a gear swap. | The ally keeps 110 HP. The result and message report zero restored. |
| Change only the formula to `return 12` and reload the content. | The same successful cast from 50 reaches 62 without recompiling. |
| Change `kind` to an unsupported name. | Retain the definition and warn with its ID, name and reason. Cure Light still works. |
| Append a second effect, even another `heal`. | Mark the entire definition unavailable with a diagnostic. Never execute just the first effect. |
| Restore the simple cure after saving and reloading while unavailable. | The character still has the original 80% and last gain time before the next cast. |

**Builder details at #182.** Both `"amount": "return 7"` and `"amount": 7` work.
The quoted string `"7"` is still invalid Lua. An explicit
`"effects": null` can still fall back to the old format. That question remains parked.

Defer item activation, new message formats, telemetry and source generation. Add damage, applying
affects and removing affects in separate jobs. Use legacy Heal to test ordered execution later.

## Legacy examples to revisit when needed

The [legacy source index](../reference/legacy-skills-and-spells.md#casting-and-timed-effects)
traces casting, item activation, joining and expiry. For a new timed effect,
compare the first cast, a recast and the final tick against the same source.

| Example | Design pressure | Indexed C source |
|---|---|---|
| Cure Light, Cure Critic, Quick Fix | Same HP cap, different formulas. Quick Fix reuses Cure Light messages. | `magic.c:415` |
| Heal | Removes blindness before restoring HP. | `spell_parser.c:443–453`, `magic.c:848` |
| Chill Touch | Damage and a strength penalty with its own save and resistance rules. | `magic.c:159,513` |
| Drain Life | Caster gains a quarter of rolled damage, capped at 75, before final damage resolution. | `magic.c:296` |
| Group Heal | Charges per recipient and calls healing before blindness removal. | `magic.c:53` |
| Scrolls and potions | Item level and spell references enter shared magic execution. | `spell_parser.c:602–646` |
| Equipment | Stat modifiers and while-worn flags have distinct removal paths. | `handler.c:922–991` |

## Keeping this useful

Update **Pick up here** when the discussion moves on. Move resolved questions into decisions with the
example that settled them. When implementation catches up, update the revision and link the completed job.
Add or revise a Mermaid diagram when a choice is easier to compare visually. Label proposals, open
alternatives and implemented behaviour. When a choice is settled, mark the selected path and record why.
Keep sketches separate from the [content schema](../content-schema.md).
