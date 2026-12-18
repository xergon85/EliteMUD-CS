# Class files and training rules

_18 December 2026 · Design direction and proposed jobs · [Planning overview](spell-jobs.md#class-migration-and-training)_

A level 22 Psionicist with five levels of Wizard asks a guildmaster to practice
Quick Fix. The Psionicist can learn it. The Wizard cannot yet, but brings the
fee down from 4,840 to **640 gold**. The guildmaster doesn't ask which class
to train as. The same calculation supplies the listed price and the charge.

## What belongs where

- A class lists the spells and skills it teaches. Each entry supplies a learning
  level, a proficiency ceiling and a practice factor. A reverse lookup such as
  “who teaches Bless?” is derived from these lists.
- Shared training rules combine the character's class levels with those entries.
  A guildmaster can offer practice and charge for it. Listings, practice and
  improvement through use must agree on eligibility and caps.
- The character remembers one proficiency per ability across classes. Losing
  access to training or falling above a new cap preserves what was earned.
- A spell defines what happens on use. A known, available spell can be cast
  below its learning level if the ordinary casting checks pass. An unavailable
  definition preserves saved knowledge but cannot be cast or practiced.
  See [spell identity](../intents/19-spell-id.md).

For example, a level 5 Cleric granted Bless at 60% can cast it. With no other
class teaching it, the Cleric cannot practice or improve it until level 10.
Legacy marks this extra knowledge with an asterisk in the spell list.

## Proposed class document

All 17 classes already exist. Start from the [current class fields](../content-schema.md#classes-races-and-progression).
Use one flat document with integer `version` 1 under `content/rules/classes/`.
Discover subdirectories recursively. Identity comes from the stable string
`id`. Preserve the legacy number, menu letter, XP curve, level-up profile,
prime stats, exceptional Strength flag, THAC0 divisor and all 40 title pairs.
Keep race choices in the race's allowed class list.

At migration, require a `family` slug resolved to a typed definition under
`rules/class-families/`. Keep the shared base of 11 in character creation.
Ranger's class file contributes the following data for a later creation job.

```json
{
  "family": "warrior",
  "startingModifiers": { "str": 2, "con": 2 },
  "startingSkills": [{ "skill": "hunt", "proficiency": 75 }]
}
```

Hunt can resolve while planned. Loading the class grants nothing.
After the file move, add a `training` section. This is a fragment of Wizard
showing one future spell entry, not a complete loadable class.

```json
{
  "version": 1,
  "id": "wizard",
  "training": {
    "spells": [
      { "spell": "quick-fix", "minLevel": 8, "maxProficiency": 75, "practiceFactor": 3 }
    ],
    "skills": []
  }
}
```

Use `spell` and `skill` slugs in their respective lists. Resolve them through
the [ability files](spell-jobs.md#ability-identities-and-files). Keep numeric
IDs for persistence. Require every entry field explicitly. Omit an ability
the class cannot teach. Reject a null level, duplicate references within a
list, unknown fields and invalid numbers. Report the file, class, index and
field. Abilities with no teacher can still exist.

Move the complete set of teachable legacy rows for each ability kind at
its cutover. Planned and disabled references are valid but unavailable for
practice. A typo is an error. For training entries, the proposed recovery is
to flag the error at startup and in `--validate`, disable that entry and keep
unrelated entries usable. Keep failures in essential class data fatal.

## How class contributions combine

Use **all teaching classes** for cost, cap and practice factor. Check eligibility
separately. A teaching class contributes even before it reaches its own
minimum. A class without an entry contributes nothing.

| Question | Rule |
| --- | --- |
| Can the character train? | At least one class has reached its own minimum for the ability. |
| What is the fee? | Take the lowest minimum among teaching classes. Charge 10 × that level squared in gold per session. |
| What is the ceiling? | Highest proficiency cap among teaching classes. |
| How fast does practice work? | Highest practice factor among teaching classes. Gain floor(INT × factor / 5) percentage points, limited by the ceiling. |
| What does a successful practice spend? | One session and the quoted fee. The fee is independent of current proficiency. |
| How are sessions earned? | Legacy grants max(1, floor(WIS / 3)) on level-up, with a balance cap of 100. |

With no qualifying class, offer no training. Never use a default minimum of
zero to grant free practice. Check available sessions, gold and proficiency
before spending anything. A character already at or above the cap keeps their
proficiency and pays nothing.

**Quick Fix (68)** comes from `spellconst.c:253,382,512`. The higher legacy
difficulty number gives a larger gain, hence the proposed name `practiceFactor`.

| Class | Mortal minimum | Legacy cap | Factor | Fee alone |
| --- | ---: | ---: | ---: | ---: |
| Magic-user | 65 | 75% | 3 | 42,250 |
| Psionicist | 22 | 95% | 2 | 4,840 |
| Wizard | 8 | 75% | 3 | 640 |
| Illusionist | None | 95% | 1 | Unavailable |

- Psionicist 22 / Wizard 5 qualifies through Psionicist, pays 640 gold and
  gains 10 points at INT 18, up to 95%. Starting at 90% gives 95% for the same fee.
- Wizard 10 / Psionicist 5 qualifies through Wizard and still gets the 95% cap.
- Wizard 7 / Psionicist 21 cannot practice. Overall level cannot unlock it.
- **Deliberate departure** — Wizard 10 / Illusionist 5 caps at 75%. Legacy
  takes the highest cap across even non-teaching classes, producing 95%.
  Omit the Illusionist row. Preserve earned proficiency above the new cap.

Keep the contributor choice in one shared progression policy. The proposed
setting is `trainingContributors` with value `all_teaching_classes`. A future
`qualified_classes` policy would exclude the level 5 Wizard from the price
calculation. Keep eligibility independent in either case. Validate supported
choices in C# and keep the fee formula in shared progression rules. No spell,
class or guildmaster supplies its own resolution order. The exact settings
file and formula syntax remain open. [Tiered disciplines](../vision/tiered-disciplines.md)
and playable multiclass characters can wait. Test combinations with fixtures.

## Where to resume each job

The [overview](spell-jobs.md#class-migration-and-training) gives the order and dependencies.
These are proposals. The [content schema](../content-schema.md) describes the running game.

### Class files

After `ability-catalog`, follow `LegacyRulesImporter` through staged export, `RulesContentLoader` and character
creation. Reuse `ContentDiscovery` from #185. Compare every loaded class before
and after the move. Move Wizard into a subdirectory, create a character, save
and reconnect. Check duplicate IDs, duplicate menu keys, a broken XP reference
and an old folder left beside the new one. Report the old path without loading
two copies. Leave training ownership and race file locations unchanged.

### Spell learning data

Start from [the seven-spell audit](../reference/spell-and-skill-status.md#class-data-and-improvement).
Check the full catalog, including Mind Jab and Gravity Focus. Transpose the three arrays in `spellconst.c` using spell ID
minus one and legacy class number minus one. Compare all eligible rows.
Move the data and remove spell `classRestrictions` and `minimumLevel` together.
Retire their reader and old reference checks. Explain rejected old files to
builders. Test a misspelled field, a disabled spell, a spell with no teacher
and a learned spell saved and restored while unavailable. Leave casting,
item levels and existing proficiency untouched.

### Skill learning data

Audit each skill's execution checks before moving its training data.
[Map the IDs](../reference/spell-and-skill-status.md#skills) by behavior.
By this point the ID correction has restored Parry to 328 and Fourth Attack
to 327. Verify both slugs resolve to those IDs and saved proficiency survives
the class data move. Move skill access once
and preserve any genuine execution requirement. Check mob callers separately.

### Training lookup and use

Give the list commands and later guild practice the same answers. Compare
the Quick Fix cases above and a real skill. Show a known extra ability even
when it cannot be trained. Keep the read-only lookup independent of payment.
For improvement through use, test class eligibility, a cap reached after a
gain and knowledge retained above the cap. Decide separately whether to
adopt legacy's shared gain counter and two rolls or keep today's cooldown.
See [legacy improvement](../reference/legacy-skills-and-spells.md#learning-and-improvement).

### Sessions and guild practice

Reuse the [practice balance plan](levelling-and-classes.md#practice-sessions)
for level-up, display, migration and reconnect. Decide how rebuilds affect the
balance. Then show the guild's quoted fee and gain and perform one transaction.
Try enough sessions but one gold short, enough gold but already capped, and a
successful practice followed by reconnect. Check the message, balance, gold
and proficiency together. Decide how to handle a calculated gain of zero and
whether temporary stat bonuses count before implementing the transaction.
