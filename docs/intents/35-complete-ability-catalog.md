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

## Scenarios

1. Compare exact ID and name pairs per kind, including unregistered names.
   Expect 111 spells and 88 skills, initially 179 planned and 20 active.
   Replace one ID with an unused ID in a fixture and verify the inventory
   check identifies both missing and unexpected IDs despite equal counts.
   Also swap two valid names and require a mismatch naming the affected IDs.
2. Run startup and --validate on real content. Resolve all seven starting
   skills from the class plan (swim 308, sneak 312, hide 313, steal 314,
   backstab 315, pick-lock 316 and hunt 334). Verify hunt maps both ways to 334, distinct
   from Track 333. No new grants or handlers become available.
3. Verify cast 'cure' still selects Cure Critic 15 with Cure Blind 14 present.
   Recheck all nine playable spells and the existing playable skills.
   Tumble 338 stays planned and saved proficiency survives a round trip.

4. With shipped content, load stored Hunt proficiency of 75 and verify
   skills shows hunt* at 75% after reconnect. Fresh characters gain nothing.
   Keep unknown-ID persistence coverage with a genuinely absent ID where
   the fixture loads the full catalog. Check setskill and setspell refuse
   planned Hunt and Cure Blind.
5. Run the full suite and compare failures with main, including the known
   LegacyImporterTests.ImportAsync_WritesObjectData failure. Update the
   reference tables to distinguish planned identities from playable ones.

## Not this time

New mechanics, runtime catalog code, class migration, training or grants.

## Question

Should this job preserve the existing treatment of saved Hunt 334, or should
it depend on a change to how the game restores numeric skill keys?

Scenario 4 expects `skills` to show `hunt* 75%` after a character with
`{"334":75}` reconnects. At `f020719`, `CharacterMapper.ReadSkill` recognizes
only the twelve IDs in its historical save-key table.
`LoadByNumber` skips 334 when it populates the character's proficiency and
gain times. `SaveByNumber` copies the original entries back to storage.
`SkillsCommand` reads proficiency from the loaded character and displays
only positive values. Adding Hunt's planned definition resolves the builder
slug and leaves the stored proficiency opaque.

`CharacterMapperPersistenceTests.LastRecognizedSkillKeyWinsInEachField`
checks that 334 stays opaque in both fields and survives a save.
`AbilityCatalogRuleTests.AnIdentityAddedOnlyInContentCanMoveAndChangeItsDisplayNameWithoutGrantingPractice`
also checks that result with a planned Hunt file present. This follows
[intent 33](33-typed-skill-id.md#different-on-purpose) and the historical
save-key rule in [intent 34](34-ability-catalog.md#shape).

1. Keep this job content-only. Revise scenario 4 to check that stored Hunt
   proficiency and gain time survive reconnect and resave, with Hunt absent
   from the practice list. Keep the fresh-character and admin refusal checks.
2. Keep the visible `hunt* 75%` requirement and approve a separate
   persistence change as a prerequisite. Choose which numeric keys the
   mapper should restore in both fields and how a genuinely absent ID should
   behave. Existing saved values can become live proficiency under that
   rule. Planned Hunt remains unavailable to handlers and admin grants.
   The same persistence decision could be included here by explicitly
   expanding the scope of this job.
