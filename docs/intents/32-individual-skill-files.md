# A builder can reorganize skill files without changing what a character knows

## Why

A builder editing Dodge shares one JSON array with every other skill. A missing
comma can leave the loader with no skills, and a copied ID can silently replace
the original. A builder should be able to move Dodge into a folder of defences,
find mistakes by file and field, and have a returning character dodge and kick
with exactly the proficiencies and gain times they saved.

## Shape

Use #189 (`2a7c1a6`) as the comparison baseline. Follow
[individual spell files](27-individual-spell-files.md) and
[legacy skill IDs](31-legacy-skill-ids.md). Split
`content/skills/skills.json` once into twelve flat files under
`content/rules/skills/`, such as `kick.json`, `dodge.json` and
`second-attack.json`. Each file contains one existing entry plus integer
`"version": 1`. Drop the envelope and its description. Keep each entry's own
description, aliases, mechanics, class restrictions, formulas and values.

Use `ContentDiscovery.Find(contentRoot, "rules/skills")`. It already handles
stable recursive paths, skipped dotfiles, links and inaccessible entries. The
server skill reader owns JSON, versions, source locations and migration
diagnostics. Keep skill and spell policy out of discovery. Extend
`ContentDiscoveryRuleTests` to cover skills, using the real skill tree as the
second consumer. Keep paths out of handlers, combat, commands and saves.

Collect unambiguous readable positive ID claims across the tree before
registration, even on entries with another bad field. Reject all claimants of
a duplicate ID and report each location. Match the spell reader's claim rules
even for unsupported versions and repeated ID fields. Names and aliases are
case-insensitive lookup keys. Keep name-before-alias precedence and resolve
ties within each index by lowest usable ID, following spell lookup. Do not add
prefix matching to skills. Moving or renaming a file must never change the
result. The existing skill ID determines what a handler uses.

Check one object per file, required integer version 1, integer ID and nonblank
name. As for spells, warn and skip IDs below 1. Catch repeated and unknown
fields, wrong JSON types, repeated class restrictions and null collection
elements at the written path. Match field names without regard to case,
including repeated keys. Preserve existing optional fields and defaults. Keep
the existing class-reference and formula rules. Report the actual
content-relative path plus field or parser location.

Build one consistent view of available skills for startup, validation and
play. Availability comes from the successfully loaded definitions. Do not use
a character's saved percentage or the existence of an enum member as proof
that a skill can be used. Avoid separate registration in startup and command
services. Missing metadata must not throw during construction of the registry,
executors, command handlers or `CombatCalculator`. Keep genuine configuration
or programming failures visible. File paths and parsing stay in the server.
No dummy formulas or invented default skills.

For example, move `rules/skills/dodge.json` to
`rules/skills/defences/roll.json`. ID 318, the name Dodge and its mechanics
stay the same. A misspelling in that file should produce a finding like this:

```text
Error   Malformed skill   rules/skills/defences/roll.json, mechanics.activatonFormula (skill 318 'dodge')   isn't a field of skill mechanics
```

## Choices

- Follow intent 27 for file layout and diagnostics. Retire
  `skills/skills.json`. An old bundle gets one actionable error naming
  `rules/skills/`. Never read its entries, claim its IDs or fall back to it.
  Distinguish an old-only install from an absent or empty tree. Avoid twelve
  follow-on errors for an absent tree.
- The owner wants skills handled “the same as spells”. No mandatory roster at
  runtime. Check all twelve in shipped-content tests only. A missing file
  leaves that skill unavailable. A missing or empty tree with no old bundle is
  a warning, and validation passes on warnings alone. An old bundle,
  unreadable or malformed file, or duplicate ID is an error for `--validate`.
  Log each finding once and summarize at startup. Start with the usable skills,
  even if none remain. An old bundle alongside valid files cannot disable or
  supply them.
- Keep the spell distinction between a rejected document and a fatal rule. A
  broken executable formula on an otherwise loaded skill still stops startup,
  as does a reference to a nonexistent class on loaded content. Report both
  through `--validate` even alongside independent file errors.
- Unavailable skills cannot be used, granted or advertised as available.
  Refuse an unavailable command cleanly before costs, waits or combat. Skip a
  missing defence or extra swing without disabling unrelated actions.
  Preserve saved percentages and gain times through login and save. Restoring
  the file and restarting restores access without retraining.
- Preserve the existing distinction between metadata and behaviour. Tumble
  stays grantable and saved without a combat handler. The extra swings and
  Dual Wield still use `CombatRound`, following `fight.c:1673–1676`. Keep
  Tumble's placeholder text and the four unused activation formulas out of
  execution.

## Scenarios

Use disposable content trees and SQLite databases. Write failing tests first.
For content errors exercise reading, startup and `--validate` on the same
input. Assert the specific reason, severity, relative path, count and usable
skills. A nonzero exit alone proves too little.

1. **The split preserves the bundle.** Compare all twelve parsed documents
   with the corrected bundle from `git show 2a7c1a6:content/skills/skills.json`,
   excluding only the new version. Compare loaded metadata too. Keep no second
   bundle or Git dependency in the suite. Check IDs 304, 315, 317, 318, 323,
   324, 325, 326, 327, 328, 333 and 338, both aliases (`b` and `bs`), seven
   handlers and unchanged spell IDs.

   The one-time parsed comparison found 12 of 12 entries equal after removing
   `version`. A separate comparison of serialized `ContentLoader.LoadSkills`
   results from #189 and this split found all twelve metadata records equal,
   ignoring only the new file-location properties (`Source`, `SourcePath` and
   `FieldNames`). Neither comparison is part of the test suite. Tests:
   `SkillFileTests.TheShippedSkills_AreOneFileEach_AtVersion1_AndKeepTheirLegacyIds`,
   `SkillMetadataLoaderTests.ShippedContentAndEnum_MatchLegacyIndependently`,
   `SkillMetadataLoaderTests.LoadSkills_ShouldLoadKickMetadata`,
   `SkillMetadataLoaderTests.LoadSkills_ShouldLoadBackstabMetadataWithAlias`,
   `SkillMetadataLoaderTests.LoadSkills_ShouldLoadClassRestrictions`,
   `SkillMetadataLoaderTests.LoadSkills_ShouldLoadDodgeAsPassiveSkill`,
   `SkillMetadataLoaderTests.LoadSkills_ShouldLoadRequirementsAndEffects`,
   `FormulaCheckerTests.ContentFormulaFields_AllReachTheirSlots` and
   `SpellFileTests.TheShippedSpells_AreOneFileEach_AtVersion1`.

2. **Moving a learned Kick and Dodge keeps the character.** Save distinct
   percentages and gain times in upgraded SQLite. Move the files to
   `attacks/basic/move.json` and `defences/move.json`. Save again while both
   definitions are missing, then restore them at those moved paths and restart.
   Verify each saved percentage and gain time before use. With controlled rolls,
   check the skills list, Kick's damage and message, and a successful Dodge's
   reduction and message. Save and reload once more.

   Test: `CharacterMapperPersistenceTests.MovingKickAndDodgeFiles_KeepsSavedPercentagesAndGainTimes_WhenUnavailableAndAfterUse`.
   It also checks the loaded source paths and that the same Kick and Dodge
   handlers return after restoring the files. No schema or migration history
   changes.

3. **No copy wins a duplicate.** Copy Kick into another folder with ID 323
   and break only `waitStateRounds` on the copy with a string. Both ID locations
   appear; neither copy wins. Reverse path order and repeat. Check a repeated
   ID property separately. Remove the duplicate and verify Kick returns. With
   distinct IDs, try a case-only name collision and a shared alias in either
   path order. The same lowest ID wins each lookup, while a name keeps
   precedence over an alias.

   Tests: `SkillFileTests.ARepeatedIdAndADuplicateClaim_LeaveEveryCopyOut_AndReportTheirFiles`,
   `SkillFileTests.LookupConflicts_UseLowestIdAndKeepNamesAheadOfAliases_WhateverThePaths`.

4. **Bad documents stay local and name the written field.** In one run try
   malformed JSON, an array root, missing version, text `"1"`, version 99, a
   repeated field, a null restriction and a misspelled
   `mechanics.hitFormla` in otherwise valid files with distinct IDs. Also
   repeat a class restriction. Check specific paths and reasons, including
   nested fields and supported version. Verify stable order, no synthetic
   `skills[index]` and no double reporting. Formula and class-reference
   diagnostics must retain the spelling of every parent field.

   Tests: `SkillFileTests.BrokenDocuments_AreReportedAtTheirWrittenFields_AndValidSiblingsStillLoad`,
   `SkillFileTests.FormulaAndClassReferenceLocations_PreserveEveryWrittenParentSpelling`,
   `SkillContent.Check` and `SkillFileTests.ARepeatedIdAndADuplicateClaim_LeaveEveryCopyOut_AndReportTheirFiles`.

5. **Unavailable actions do not spend or erase practice.** With a trained
   character, corrupt Kick, remove Dodge, move Second Attack outside the tree
   and remove Bash. Start with the real command and combat wiring. `skills` and
   `setskill` help omit unavailable skills. Attempting to grant Kick leaves its
   saved value alone. Kick cannot start a fight or impose a wait. Dodge cannot
   activate, while Parry still can. An ordinary attack works without the
   second swing; another learned extra attack still works. Bash cannot break
   a door. Save while unavailable, restore files and restart, then check saved
   percentages and gain times before exercising them again.

   Separately combine malformed Kick, a broken Dodge activation formula, a
   nonexistent class in Track and a spell error. `--validate` reports all four
   with actual paths, `mechanics.activationFormula` and the restriction index.
   Repair only the fatal formula and class-reference rules; startup succeeds
   despite the remaining file errors, and all nine valid spells still load.

   Tests: `SkillAvailabilityTests.MissingSkills_AreNotGrantedOrUsed_AndDoNotDisableAvailableCombat`,
   `CharacterMapperPersistenceTests.MovingKickAndDodgeFiles_KeepsSavedPercentagesAndGainTimes_WhenUnavailableAndAfterUse`
   and `SkillFileTests.BrokenExecutableFormulaAndClassReference_AreReportedAlongsideFileAndSpellErrors`.

6. **The old bundle never resurrects a definition.** Try only the old bundle,
   both layouts, a missing tree, an empty tree and a linked subtree. Check
   warnings versus errors, migration advice, no reads outside the selected
   tree and no fallback. With no skills, start the game, look, attack normally
   and cast a working spell. Check startup logs and `--validate` counts once
   per finding against a clean baseline. The old bundle alone produces one
   migration error. With both layouts, remove one new file and corrupt another;
   neither comes back. Build real `rules/skills` and `rules/spells`
   directories in test fixtures. Never write through links to shipped files,
   including case variants.

   Tests: `SkillFileTests.OldBundleIsOneError_AndNoSkillsIsAWarningWithoutConstructionFailures`,
   `SkillFileTests.OldBundleAlongsideFiles_DoesNotSupplyOrRestoreDefinitions`,
   `SkillFileTests.EmptySkillTree_IsOneWarning_AndLinkedSubtreesAreNotRead`,
   `SkillAvailabilityTests.EmptySkillTree_StillAllowsLook_NormalCombat_AndAWorkingSpell`,
   `SkillFileTests.Fixture_DoesNotLinkCaseVariantRulesOrWriteIntoItsRepository`,
   `ContentDiscoveryRuleTests` and `SkillContent.Check`.

7. **Full verification covers both layouts and the real host.** Run the full
   suite on #189 and after this change, real `--validate`, and a disposable
   server startup. Retain the formula-limit and numeric-range tests against
   individual skill files. Raw formula coverage visits all twelve IDs. Verify
   that the nine spells still load when skill validation reports errors. The
   #189 baseline passed 2,072 of 2,073 tests; only
   `LegacyImporterTests.ImportAsync_WritesObjectData` failed.

   Tests: `FormulaCheckerTests.ContentFormulaFields_AllReachTheirSlots`,
   `FormulaLimitInGameTests` and `NumericRangeInGameTests`; the full suite and
   disposable host checks are recorded in the pull request.

   On the first full transition run, ten tests still expected the old source
   path or bundle fixture and failed alongside the known importer failure.
   The spell and formula fixtures now build real skill trees, the class
   diagnostic assertion names its file, and the effect guard reads the shared
   JSON helper. Final verification: `dotnet build EliteMUD.sln --no-restore`
   succeeded with no warnings or errors; 2,087 of 2,088 tests passed, with only
   `LegacyImporterTests.ImportAsync_WritesObjectData` failing as it did on
   #189. On disposable content, `--validate` returned 0 for shipped files,
   1 for a malformed `rules/skills/broken.json`, and 0 with one warning for an
   absent skill tree. The server initialized its database and listened on port
   0. Ctrl-C shut it down after the check; its existing cancellation path also
   printed a `TaskCanceledException` from the background game tick task.

## What changed

- `content/skills/skills.json` is gone. Twelve version 1 files now live under
  `content/rules/skills/` with their existing IDs and values.
- `ContentDiscovery` owns recursive paths and filesystem boundaries. The
  server's skill reader owns each document's JSON, version, fields, ID claims
  and migration finding. The shared `JsonFields` helper supplies the same
  case-insensitive field handling and written-path support used by spells;
  each reader retains its own validation rules.
- `SkillMetadata` carries its source file and written root/mechanics field
  spellings. Class restrictions retain their written path, so class and formula
  findings keep the builder's casing all the way through startup and
  `--validate`.
- `SkillRegistry` builds from the definitions loaded by `ServerBootstrap`.
  The same registered instance serves command handlers and combat. Only a
  missing-metadata exception skips an individual handler; other construction
  failures remain visible. Missing commands, defences and extra attacks are
  unavailable without blocking unrelated actions.
- `setskill` and `skills` use that availability. Saved proficiency and gain
  time remain keyed by the unchanged legacy ID through unavailable periods,
  file moves, restart and use. Test fixtures now write real rules trees and do
  not write through links to repository content.
- The content schema, architecture, status reference, roadmap and active plan
  describe the per-skill layout and the next ability-catalog work.

## Different on purpose

- `skills/skills.json` is one migration error and is never read, even when
  individual files exist. A missing or empty new tree is one warning and makes
  all skills unavailable, while unrelated combat and spells remain usable.
- A malformed file leaves out its own definition; duplicate positive IDs
  leave out every claimant, even a claimant with another field error. Neither
  condition disables valid siblings.
- Availability follows successfully loaded definitions, not an enum member or
  a saved proficiency. A trained character still keeps the saved data while a
  skill is unavailable and can use it again after a repair and restart.
- A missing passive defense or extra swing is skipped. Tumble remains
  metadata-only and grantable, and its placeholder text and unused formulas
  remain unchanged.
- File moves do not change skill IDs, handlers, mechanics, class access or
  persistence. The split makes no database, save-format or training change.

## Left for later

- Ability slugs and availability states, completing the catalog, typed
  `SkillId`, moving training data, enabling Tumble, activating unused formulas
  (#33), skill composition (#71) and hot reload (#35).
- New commands, changes to save or database behavior, and a permanent bundle
  converter. `setskill` keeps its accepted syntax and existing names; a content
  file cannot create a new C# skill implementation.
