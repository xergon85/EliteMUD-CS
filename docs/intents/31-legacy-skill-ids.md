# A skill has the same number in legacy, game content and character saves

## Why

A builder looking up Parry in legacy finds 328. Today that number grants
Fourth Attack in C#. Changing the definitions alone would turn a character's
saved Fourth Attack practice into Parry on their next login. Before builders
split skills into files and reference them from classes, each number must
mean the same skill wherever it is granted, used or saved.

## Shape

Match by name and behaviour against ~/Dev/elitemud-index/spells.h:176–210.
Use fight.c:1524–1543,1673–1676, act.offensive.c:249–255,562–580,621–642,673–686
and graph.c:295 to check what the numbers mean. Change all eight together.

| Skill | Current | Legacy |
|---|---:|---:|
| Second Attack | 326 | 304 |
| Dual Wield | 329 | 317 |
| Dodge | 360 | 318 |
| Backstab | 315 | 315 |
| Kick | 323 | 323 |
| Bash | 324 | 324 |
| Rescue | 325 | 325 |
| Third Attack | 327 | 326 |
| Fourth Attack | 328 | 327 |
| Parry | 361 | 328 |
| Track | 330 | 333 |
| Tumble | 362 | 338 |

Keep SkillType and skills.json in sync. Audit literal references by meaning,
including imported mob data, commands, combat and fixtures. Leave unrelated
numbers alone. Keep the existing name-based save reader. Reserve legacy
numbers for their original meanings. Choose a separate range before adding
any original abilities.

## Choices

The owner chose a reset. Only test characters exist, so retraining eight
skills is acceptable and avoids translating old progress. Keep the four
unchanged skills and all unrelated character data.

Use one transactional EF migration before login. In both Skills and
LastSkillgainTimes remove the old keys 326, 327, 328, 329, 330, 360, 361,
362 and their exact enum names SecondAttack, ThirdAttack, FourthAttack,
DualWield, Track, Dodge, Parry and Tumble. Handle each field independently,
including timestamps without a proficiency. Leave empty fields alone.
Keep this logic out of CharacterMapper. Use migration history so a restart
cannot wipe newly learned skills. Document backup and restore before switching.

If a previously unknown key would now grant a skill or activate a gain time
(304, 317, 318, 333 or 338), stop for inspection before changing the database.
Preserve unrelated unknown keys.

## Tests

1. `ShippedContentAndEnum_MatchLegacyIndependently` checks all twelve skill pairs against
   hard-coded legacy IDs. `SpellFileTests` checks the nine shipped spell IDs.
2. `EverySkill_KeepsItsLegacyNumberAndGainTime_AcrossSqliteSaves` grants all twelve, saves,
   checks the stored JSON, reloads and saves again. It includes a name key and an unrelated unknown.
3. `ExtraAttacks_UseOnlyTheirLegacySkills` exercises the extra swings in a combat tick with
   fixed dice. `Defense_UsesDodgeAndParryAtTheirLegacyNumbers` exercises defense with fixed
   activation rolls and checks that Fourth Attack and Parry stay independent.
4. `TheDualAttack_SwingsTheHeldWeapon`, `Defense_UsesDodgeAndParryAtTheirLegacyNumbers`
   and `Track_SuccessfulTrack_ShowsDirection` grant the abilities by legacy ID.
   `Skills_AreAllListed_ByNumber_WithTheWordAndTheNumber` checks order and proficiency
   descriptions. Tumble is included in the persistence and defense tests.
5. `ImportAsync_WritesMobData` checks that the importer preserves distinct values at
   326, 327 and 328 and that the spawned mob exposes zero proficiency.
6. `Upgrade_RemovesOnlyTheOldSkillsAndTimes_AndRunsOnlyOnce` starts the server bootstrap
   on an old SQLite database, checks what survived, grants Parry and starts again.
   `FreshDatabase_AppliesTheResetMigration` checks a new database through the same path.
7. `Upgrade_RefusesUnsafeData_AndPreservesBothRowsAndHistory` checks every newly recognized
   number, malformed data including raw NUL, diagnostics and retry through startup.
   The other migration tests cover escaped-NUL keys, whitespace-only fields and
   EF's refusal to downgrade without the backup.

## What changed

- `SkillType` and `skills.json` now agree with `spells.h:176–210`. Legacy
  `fight.c:1524–1543,1673–1676` identifies the defenses and extra swings.
  `act.offensive.c:249–255,562–580,621–642,673–686` and `graph.c:295`
  identify the command skills.
- Combat and commands already used named enum members. Imported mob labels already carry
  legacy numbers and pass through unchanged. The skills list orders by the corrected IDs.
- The existing startup call to EF applies `ResetLegacySkillIds` before login. The migration
  validates both JSON fields across all characters, removes the selected keys and records
  completion in the same transaction. A refused migration names the character row and
  field. Whitespace-only fields use the same definition of empty as the save
  reader. The reset protects escaped NUL in unrelated JSON keys from SQLite's
  path matcher. The next startup skips the reset once it has been recorded.
- The [database migration guide](../database-migrations.md#back-up-before-the-legacy-skill-id-reset)
  documents backup and restore before switching server versions.

## Different on purpose

- The reset clears old proficiency and cooldown entries for the eight renumbered skills.
  Those test characters need to retrain them. Backstab, Kick, Bash and Rescue keep their
  proficiencies and gain times. Spell data and unrelated character data are preserved.
- Tumble remains grantable and saved at 338. Its legacy combat behavior is outside this change.
  Existing combat and skill improvement rules continue to apply.

## Left for later

- Individual skill files, the ability catalog, typed skill IDs and class training.
  Reserve legacy numbers for their original meanings and choose a separate range before
  adding original abilities.
- Tumble combat behavior and changes to `setskill`, including a Track name.
