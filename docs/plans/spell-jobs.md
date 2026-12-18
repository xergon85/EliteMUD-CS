# Planning spell and class jobs

_18 December 2026 · [Spell work, #31](https://github.com/xergon85/EliteMUD-CS/issues/31)_

**Resume with `formula-limit`.** A runaway formula can freeze the game for
everyone. Once that fix merges, pick up `numeric-range-validation` so invalid
numbers use the same recovery paths. Next, [restore legacy skill IDs](#ability-identities-and-files)
and build the ability catalog before sending `class-file-migration`.

**Independent spell work.** Reproduce the [cure recovery issue](../reference/spell-and-skill-status.md#healing-and-recovery)
before adding more heals. Blindness remains the next proposed new spell
mechanic. Area damage is the alternative if coverage takes priority.

## Starting a new session

Look up the candidate in the [spell](../reference/spell-and-skill-status.md#spells)
or [skill](../reference/spell-and-skill-status.md#skills) table. Use its legacy ID
to find the original behavior in the [source index](../reference/legacy-skills-and-spells.md).
Check the snapshot revision against main. A playable entry can still lack a
legacy behavior, and a skill definition alone doesn't make a skill playable.

1. Check main and the newest [intent](../intents/). The last confirmed base is
   [#186](../intents/28-content-driven-damage.md) (`0dcf5f4`). It moved Magic
   Missile, Burning Hands and Lightning Bolt to the damage effect and removed
   `damageFormula`. Mind Jab and Gravity Focus bring the shipped total to nine.
   The seven-spell status snapshot predates those additions.
2. **Drafts** — look up the two formula jobs and `class-file-migration` under
   `projects/elitemud-cs/jobs/`. Check each draft against the latest merged
   code before sending it. The [formula jobs](#formula-safety) share failure
   handling but have separate acceptance tests.
3. **Proposed** — choose a row below. Read [architecture](../architecture.md),
   [the spell decisions](../vision/content-driven-spells.md#decisions-to-carry-forward)
   and the indicated examples. Confirm the open choice with the owner before
   making it a job requirement. Use real legacy spells for playable examples
   and invented spells for tests.

## Formula safety

### 1. Stop runaway formulas (`formula-limit`)

Start at `FormulaEvaluator.Evaluate` in [Scripting](../../src/EliteMud.Scripting/).
Give each evaluation a finite instruction budget and guard against recursion.
Stop the Lua execution itself. A caller timeout can leave the evaluator locked.
Keep world scripts and numeric range changes outside this job.

- Run loop and recursion probes in isolation with an external deadline. Check
  that startup and `--validate` identify the formula and a fresh evaluation works.
- Try a spell that passes the level 1 sample and loops at level 20. The caster
  keeps the wait, spends no mana, starts no fight and can issue another command.
- Trace failures through active and passive skills, saved affect restoration
  and level gains. Verify that a failed restore leaves the save recoverable
  and a failed gain leaves no partial advancement.

### 2. Reject invalid numbers (`numeric-range-validation`)

Start after `formula-limit` merges. Follow `FormulaChecker` and
`FormulaEvaluator.EvaluateInt` to the shared `WholeNumber` check in
[FormulaSlot.cs](../../src/EliteMud.Scripting/FormulaSlot.cs). Require a finite
result within the inclusive signed Int32 range before truncating toward zero.
Keep stricter field limits, raw `EvaluateNumber` and downstream arithmetic unchanged.

- Accept both endpoints. Reject −2147483648.5, 2147483647.5, NaN and either
  infinity. Damage and duration still reject −0.5. Signed modifiers stay valid
  and a valid negative heal restores zero HP.
- Compare startup and `--validate` with failures reached only during play.
  Exercise Cure Light, Kick, Dodge after activation and a failed mana gain
  after the HP calculation succeeds. Check the player sees the failure where
  appropriate and that no partial gain survives a save and reload.

## Ability identities and files

These are proposed jobs in dependency order. A Ranger starts with Hunt at
75%. The class file needs a valid reference to Hunt even while Hunt has no
handler. The skill file itself supplies that identity. There is no second
list of abilities for builders to synchronize.

### 1. Restore legacy skill IDs (`legacy-skill-ids`)

Compare the [skill table](../reference/spell-and-skill-status.md#skills)
with `spells.h` by name and behavior. Restore original numbers everywhere
they are used, including handlers, combat, commands, mob data, fixtures and
persistence. Verify all 12 current entries, including Tumble. Parry moves
from 361 to 328, Fourth Attack from 328 to 327, Third Attack from 327 to 326
and Second Attack from 326 to 304. Treat this as one change so overlapping
numbers cannot redirect an ability. Verify spell IDs stay unchanged.

Only test characters exist. A clean break with the old skill numbers is
acceptable. Avoid a permanent translation table. Before switching, choose
and document a one-time reset of affected test proficiencies or a remap from
an untouched snapshot. Never silently reinterpret Fourth Attack as Parry.
Prove new grants, use, save and reload agree on each ID. Preserve unrelated
character data. Reserve legacy IDs for their original meanings. Choose
non-conflicting ranges for original abilities before assigning any.

### 2. Individual skill files (`individual-skill-files`)

After the ID correction, move the skill bundle to one versioned document per
skill under `content/rules/skills/`. Follow [#185](../intents/27-individual-spell-files.md)
for recursive discovery, paths, duplicate claims and validation. Compare
loaded definitions and gameplay with the corrected bundle. Move a file,
reload a saved character and exercise active and passive skills. Keep
learning requirements where they are until the class data jobs.

### 3. Complete the ability catalog (`ability-catalog`)

After individual skill files, make the spell and skill files the catalog.
Start from [the status snapshot](../reference/spell-and-skill-status.md).
Cover all **111 named spells and 88 named skills**, including entries without
an active legacy registration. Verify the nine spells from #186 still cast.
A planned Hunt definition could be as small as this.

```json
{ "version": 1, "id": 334, "slug": "hunt", "name": "Hunt", "status": "planned" }
```

- Numeric IDs identify abilities in play and saves. Stable slugs identify
  them in authored references. A file move or display rename changes neither.
  Reject duplicate IDs and duplicate slugs within each kind across all states.
- Proposed states are `planned` for identity only, `active` for fully validated
  playable definitions and `disabled` for intentional unavailability. Settle
  document versioning and the transition for existing entries like Tumble
  (grantable metadata without gameplay) when shaping this job.
- Bind typed references from the loaded files. A recognized unavailable
  ability can be referenced without enabling use, training or starting grants.
  An unknown slug is an error. An active definition with broken mechanics
  must fail validation. Never infer planned status from missing fields.
- Test startup, `--validate`, lookup, saves and restoration. Adding planned
  Cure Blind must not steal the playable `cast 'cure'` abbreviation. Check
  that activating a planned ability uses its existing identity. Avoid
  requiring a handler for every planned skill.

## Class migration and training

The [class file plan](class-training.md#class-files) follows `ability-catalog`.
Stage imports separately for review. Keep [learning ownership](../architecture.md#who-owns-training)
separate from initial grants and spell execution.

| Proposed job | Needs | What proves it works |
| --- | --- | --- |
| 1. [Move class files](class-training.md#class-files) (`class-file-migration`) | Ability catalog | All 17 classes bind typed families and starting skill slugs. Ranger resolves planned Hunt. Starting modifiers and skills remain data only. |
| 2. [Move spell learning data](class-training.md#spell-learning-data) | 1 | Import all teachable legacy rows into `training.spells` by slug, including planned spells. Retire spell-side learning fields together. A Cleric granted Bless early can still cast it. |
| 3. [Move skill learning data](class-training.md#skill-learning-data) | 1 and a skill execution audit | Fill `training.skills` by slug for the full catalog. Preserve genuine use requirements. Reuse the checks from 2. |
| 4. [Resolve training and show it](class-training.md#training-lookup-and-use) | 2 and 3 | One policy computes eligibility, price, ceiling and factor. Check Quick Fix in both class orders. Only available abilities can be practiced. |
| 5. [Gate improvement through use](class-training.md#training-lookup-and-use) | 4 | An extra ability still works but cannot improve. Restoring eligibility allows gains up to the cap. Decide the gain roll separately. |
| 6. [Earn and save sessions](levelling-and-classes.md#practice-sessions) | Existing progression, independent of 1–5 | Level-up awards sessions once. The balance survives reconnect and stays at or below 100. |
| 7. [Practice at a guild](class-training.md#sessions-and-guild-practice) | 4 and 6 | The price shown is the price paid. A failed check spends nothing. One successful practice saves gold, sessions and proficiency together. |

Applying starting modifiers and skills belongs to a later character creation
job. Family access rules, playable multiclass characters, disciplines and race
file migration are separate. The spell content batch can resume after the
spell learning data move and the cure check without waiting for guilds.

## Which mechanics cover the most spells?

The [catalog](../reference/spell-and-skill-status.md#spells) has 111 names.
The [registration audit](../reference/legacy-spell-defenses.md#what-was-counted)
finds 97 active IDs. With nine shipped spells at #186, **88 registered
candidates** remain. The counts describe legacy behaviors. Effort and class
access still need checking for each spell.

Each ID appears once below, grouped by the main work still needed. The
[damage table](../reference/legacy-spell-defenses.md#damage) lists the save
families. The catalog gives the behavior of each named spell.

| Main work | IDs left | What the count means |
| --- | ---: | --- |
| Single-target damage definitions | 21 | 7 physical, 6 magic and 8 mental. Level and dice suffice. Set aside Arc Fire (6-beat wait) and Mind Blade (no mortal class entry), leaving **19** to try first. |
| Timed conditions | 17 | 13 beneficial or utility conditions and 4 hostile ones. Each needs a rule that observes it. See below. |
| Area damage | 10 | 5 use the existing formula inputs. Fire, Gas, Frost, Acid and Lightning Breath also need current caster HP. Dragon Breath uses level. |
| Numeric buffs | 7 | Vorpal Plating and Mage Gauntlets fit the ally pattern. Mystic Shield, Mystical Coat and Phase Blur need explicit self targeting. Holy Wrath also needs a recast decision. Strength accumulates. |
| Direct damage exceptions | 6 | Chill Touch and Spectre Touch combine effects. Dispel Evil, Death Strike, Drain Life and Energy Drain have distinct exceptions. |
| Healing definitions | 4 | Quick Fix, Flesh Restore and Flesh Anew fit the heal operation. Word of Healing needs sitting as a minimum position. |
| Removal and ordered healing | 4 | Cure Blind, Remove Curse, Remove Poison and Heal. Each cure needs a source worth removing. |
| Other registered behaviors | 19 | 11 manual handlers, 3 summons, 2 group spells, Create Food, Detect Poison (an immediate query) and Improved Bless (inactive handler). |

**Why conditions count differently.** The 13 are IDs 18–20, 29, 34, 36, 44–47,
51, 61 and 108. A timer alone cannot make someone fly, change vision or halve
damage. Blindness, Curse, Poison and Sleep add hostile checks. Charm Person
is counted under manual handlers because it also needs follower rules.
The totals exclude 14 names without active registrations, including Disintegrate.
Keep Energy Drain separate until someone decides whether to preserve the fallthrough.

**Evidence to recheck.** Compare `spell_parser.c:998–1207` with
`magic.c:125–410,415–464,513–877` and the minimum-level rows in
`spellconst.c:173–304`. Check the port's `EffectSpell` target restrictions,
the [casting waits](../intents/06-casting-as-legacy.md) and the [schema](../content-schema.md)
on the job base. A matching formula still needs a review of training access, messages,
costs and a successful cast. These candidates have not been playtested.

## Spell work after the data move

**First, test the content workflow.** The 19 damage candidates, three heals
and two ally buffs give **24 candidates** without an obvious new mechanic.
Keep the first sample small. Quick Fix heals 1d6 and reuses Cure Light wording.
Vorpal Plating grants −30 AC with a starting counter of 12. Phase Knife tests a mental save at
level 1 and Shocking Grasp tests a physical save with flat damage dice plus 5.
Activate the existing definitions for IDs 68, 67, 94 and 37. Run `--validate`, teach each with
`setspell`, cast it and check the messages, cost and results. A builder should
need no edits to casting or combat. Add the rest in batches as useful.

**Then choose the next rules job.** For the black vial and mixed spells, keep
**Blindness → Cure Blindness → Heal → Strength → Chill Touch and Spectre Touch**.
Heal tries two effects on a living ally before we handle death between effects.
Strength can move earlier if hostile targeting is changing. Item activation
can start with one existing spell.

**For faster catalog growth**, move area damage ahead of Blindness. Start
with Earthquake (no save) and Ice Storm (physical save), then Star Flare,
Maelstrom and Dragon Breath. Read `magic.c:343–410`. Casting should pay once,
check each eligible target through `Attack.Start` and resolve defenses per
victim. Decide how to handle an empty room, a refused target and a death
during iteration. Test a mixed room where a refusal or death cannot skip
the next eligible victim. Leave the five HP-based breaths for a separate
decision about when to sample caster HP. A smaller alternative is self-only
buff targeting, with three fixed bonuses as examples.

| Proposed job | What it needs | What a player should be able to demonstrate |
| --- | --- | --- |
| 1. Blindness | Checked hostile targeting from damage, existing `apply_affect` | Blind an enemy without starting a fight. Sight and both penalties recover together on expiry. |
| 2. Cure Blindness | A way to identify the source of blindness | Cure the spell, reconnect and keep the cure. An unrelated affect survives. |
| 3. Heal | Removal plus the existing healing effect | Restore sight before HP. A wounded character who can see still gets healed. |
| 4. Strength | Timed bonuses and save restoration | Recast at a different level, reconnect with the accumulated bonus and lose it on expiry. |
| 5. Chill Touch and Spectre Touch | Hostile affects, ordered effects and accumulating modifiers | Resist damage yet still lose Strength. A lethal hit leaves no new penalty. |
| 6. Item activation | Invocation level and origin independent of casting | Drink a potion, then try a scroll and a charged wand. Treat these as separate candidates. |

## Where to start each discussion

Legacy line numbers refer to the read-only C index in `~/Dev/elitemud-index`.
The [defense audit](../reference/legacy-spell-defenses.md) compares outcomes
across spells. Application paths below are relative to `src/EliteMud.Application/`.

### 1. Blindness

If two sources blind a character, what should they see when Cure Blindness
removes the spell? Trace one real visibility check before choosing how to
represent conditions.

Read `Combat/Attack.cs`, `Effects/ApplyAffect.cs`, `Stats/ActiveAffects.cs` and
[one affect with several consequences](../vision/content-driven-spells.md#when-one-affect-changes-several-things).
Compare `magic.c:564–586` with `utils.h:431`. Legacy checks existing blindness,
resistance, target level and a magic save, in that order. On success it applies
blindness, −4 hitroll and +40 AC. Decide which perception checks belong in the
first job and how they learn the character is blind.

Keep authorization in `Attack.Start` for hostile casts against others. The
defense rule belongs in C#. Builders shouldn't have to program the checks.
Armor and Bless must still work without an attack. Try a higher-level target,
an already blind target and a save after payment. Compare messages, mana,
combat state and what survives login.

### 2. Cure Blindness

Read [affect identity](../vision/content-driven-spells.md#identifying-an-affect)
and `magic.c:842–877`. Legacy removes by spell ID. Decide how to identify what
to remove when other sources grant the same condition. Compare curing someone
who can see with Heal's silent removal attempt. Who decides what the caster hears?

### 3. Heal

Compare `spell_parser.c:443–453,1077` with `Spells/SpellCasting.cs`.
Decide what happens when an effect has nothing to change, when preparation
fails and when execution must stop. Try a broken second formula in a test.
Can we leave sight, HP and mana untouched on that failure, yet still charge
only once for a successful two-effect cast?

### 4. Strength

Read [Strength and recasting](../vision/content-driven-spells.md#strength-and-recasting),
`magic.c:721–726`, `handler.c:421–449` and `SavedAffectsTests.cs`.
With +2 and a counter of 4, another level 20 cast gives +4 and a counter of 9.
The latest level alone cannot reconstruct the total. Decide what to persist
and how changes to content affect old saves. Test the racial cap, equipment
changes and expiry without changing base Strength or how Bless renews.

### 5. Chill Touch and Spectre Touch

Compare `magic.c:159–162,236–240,513–524`. Damage uses a physical save for
half. The penalty has its own magic save, shortening the counter from 4 to 1,
and a separate resistance check. Decide how execution learns that its target
died. Keep spell defenses out of combat damage. Test both spells through the
same behavior, including a save on the penalty and resistance on damage alone.

### 6. Item activation

Start with [casting and drinking](../vision/content-driven-spells.md#where-casting-and-drinking-meet)
and `spell_parser.c:602–647`. Decide who supplies the target, level and origin,
and when a consumable or wand charge is spent. Try a single spell first.
Then use black vial #14007 as the combined test. At level 80 it invokes Heal,
Strength and Blindness in sequence. In a lawful room the drinker can get the
first two benefits and consume the vial even when Blindness is blocked.
How can drinking authorize only the drinker without weakening attack rules?

## Keeping the handoff current

When a job is sent, mark it here. When it merges, check the affected rows in
the [status tables](../reference/spell-and-skill-status.md) against what shipped.
Update the rows, totals and snapshot revision as needed. Link the intent here, remove the
finished proposal and update the starting question and prerequisites. Keep
lasting rules in [architecture](../architecture.md), file formats in the
[content schema](../content-schema.md) and investigations in the
[vision notes](../vision/content-driven-spells.md). Retire this plan once the
sequence is complete or superseded.
