# Every named legacy spell and skill has a definition

## Why

Ranger's starting Hunt 75 (act.wizard.c:2201) needs to resolve to Hunt 334
before class files can migrate. Builders need the same guarantee for every
named legacy entry, even those without an active legacy registration.

## Shape

Compare docs/reference/spell-and-skill-status.md with the legacy source
index and spells.h. Add 178 planned version 1 files under content/rules.
Use exactly version, id, slug, name and status. Preserve all 21 existing
identities. Add 102 spells and 76 skills. Use the existing loaders.

Audit against spells.h:15–125,170–259, spellconst.c:17–129 (1–111)
and constants.c:231–319 (300–387). Include Disintegrate 102 even though
spell_parser.c:1056 comments out its registration. Exclude item marker
298, combat messages and unnamed slots.

Replace synthetic Hunt and Cure Blind additions in AbilityCatalogTests
with shipped content where appropriate. Use unused IDs and slugs for
isolated invalid fixtures and the move/rename architecture test. Keep
each duplicate test invalid for exactly the intended reason.

## Choices

Keep this content review separate from loader and gameplay changes.
Use the inventory for tests only. Runtime identity comes from the files.
Keep an independent test snapshot of kind, ID, name and slug. Check
availability separately so later ports can change status.

Preserve shipped dual wield 317 and parry 328 despite dual weapons and
parrying in constants.c:249,260. These are the only name differences
between the status tables and C after lowercasing.

Keep lowercase legacy names. For skill 350, use the legacy spelling
`disquise` for both name and slug (constants.c:282, spells.h:222).
Use lowercase hyphenated slugs, dropping the period in `adv-martial-arts`
and keeping `two-handed-weapon`.

## Tests

1. `LegacyAbilityInventoryTests` compares the catalog with a checked-in copy
   of the C ID and name inventory, including builder slugs. Replacing Hunt's
   ID reports both missing and unexpected entries. Swapping the names of Cure
   Blind and Disintegrate reports both IDs.
2. `ShippedRulesProvideStartingSkillIdentitiesAndKeepTheExistingAvailability`
   runs startup rule checks and validation against real content. It resolves
   every starting skill slug in both directions, checks Track 333 separately,
   and verifies the 20 active and 179 planned entries. The move-and-rename
   architecture test uses fixture skill 999 and checks command registration.
   `SpellRuleTests` checks numeric spell comparisons, patterns and typed ID
   construction against the full catalog, including planned and low IDs.
   Its controls retain the active ID and name protections and accept the
   existing dice bounds.
3. `CureBlindCanKeepItsNumberWithoutTakingTheCurePrefix` resolves Cure Blind
   14 for builders. `ShippedCureBlindPreservesEveryPlayableCast` casts all
   nine playable spells, including Cure Critic 15 through `cast 'cure'`. It
   exercises the cast and admin refusals for Cure Blind.
   `SavesPreservePlannedTumble_AndSetSkillCannotGrantIt` still checks Tumble
   before and after the save round trip.
4. `ShippedHuntStaysOpaqueAcrossSaveAndReconnect` checks saved Hunt 334 at
   75 and its gain timestamp. The save preserves both values and the
   reconnect restores no live Hunt proficiency. The practice list omits
   Hunt. `CreatingAndEnteringAsARangerDoesNotGrantPlannedHunt` creates a
   Ranger through the race and class menus, reloads the saved character,
   and enters gameplay. The stored skills have no Hunt key, the practice
   list omits Hunt, and an admin grant is refused.
5. The full suite compares behavior with `f020719`. The known
   `LegacyImporterTests.ImportAsync_WritesObjectData` failure is present in
   both runs. The real server also starts and accepts a Telnet connection.

## What changed

The catalog supplies 102 more spell identities and 76 more skill identities
in individual version 1 files. All 199 identities are available for builder
references. The status tables distinguish identities from playable abilities.

The test inventory comes from `spellconst.c:17–129`, `constants.c:231–319`,
and `spells.h:15–125,170–259`. Disintegrate 102 is included despite the
commented-out registration in `spell_parser.c:1056`. Item marker 298, combat
messages and unnamed slots are outside the inventory.

## Different on purpose

The catalog keeps the already shipped skill names `dual wield` (317) and
`parry` (328) for legacy `dual weapons` and `parrying` (`constants.c:249,260`).
It preserves `disquise` (350) from the legacy name table. The slug
`adv-martial-arts` omits the period from the name.

The save adapter still recognizes its historical skill keys. A stored Hunt
proficiency and gain time survive reconnect and resave as opaque data. The
`skills` command displays restored proficiency, so it omits Hunt. Tumble is
a historical save key, and its stored proficiency displays with the planned
marker.

## Left for later

Class file migration can bind starting abilities by slug. Training, starting
grants and mechanics for planned abilities still need their own work.
