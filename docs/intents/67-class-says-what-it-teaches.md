# A class says what it teaches

## Why

Which classes learn backstab, and from which level, was written in backstab's file. Whoever wanted to know what a ninja learns
had to open every skill, and a new class meant changing them all. The owner found it while reviewing backstab: skills
shouldn't have class restrictions.

Now the ninja's file lists what a ninja learns. A skill's file and a spell's say nothing about classes.

## Shape

In `content/classes/ninja.json`:

```json
"training": {
  "skills": [
    { "skill": "backstab", "minLevel": 5, "maxProficiency": 95, "practiceFactor": 10 },
    { "skill": "dual-wield", "minLevel": 15, "maxProficiency": 95, "practiceFactor": 10 }
  ],
  "spells": []
}
```

| Before | Now |
|---|---|
| `classRestrictions` in 11 skill files, 69 rows | `training.skills` in the class files, by the skill's slug |
| `classRestrictions` in 9 spell files, 20 rows | `training.spells`, by the spell's slug |
| `difficulty` | `practiceFactor`. In legacy a higher number gives *more*, so `difficulty` said the opposite |
| `minimumLevel` in 9 spell files | Gone. It was the lowest `minLevel` of the spell's rows, and nothing read it |
| `ClassSkillRestriction`, `ClassSpellRestriction` | One type for both, `Taught`, in `ClassDefinition.Training` |

Nothing in play uses the lists, before or after: training isn't built. They are checked when they are read.

## Choices

- **Moved and not deleted.** The rows are legacy's levels and limits, checked in
  [62](62-skillset-usage-and-class-lists.md).
- **Spells too,** so that there is one way to say it.
- **Every row has all four fields.** A class that can't learn something doesn't list it.
- **A row may name a planned or turned-off skill or spell.** So may it one whose file is left out for a mistake of its own: that
  mistake is told there, and it doesn't stop the server through the classes. A slug that no file has is a mistake, so a
  file is taken away together with its rows. A file whose slug can't be read, such as one that isn't JSON, counts as no file.
  A file of another version is left out, but its slug is known here.
- **No field can be written twice in a class, race or progression file.** The last one would count, so a bad merge could
  silently empty what a class teaches. The importer refuses a class file with two `training` as well.
- **With no skill file at all, no skill's slug is judged,** and the same for spells, as for the skills that mobs name. Content
  without them only had a warning, and still does.
- **A mistake stops the server from starting,** as a misspelled class in a skill's file did, and `--validate` tells it. The plan
  was to leave out only that row. But classes are few and always needed, and a class that quietly teaches less is harder to
  notice.
- **The skills and spells are read before the classes,** so the rows are checked as the class files are read, and nothing is
  loaded twice. `RulesContentLoader.CheckClassReferences`, which ran after all of them, is gone.
- **The legacy importer keeps `training`** of a class file that it writes again, as it is written there. If the file can't be
  read, the import stops before it writes anything.

## Scenarios

1. All 89 rows are in the class files, each with the level, maximum and factor it had. No row is added or lost.
2. A class that learns nothing yet, such as the mariner, has two empty lists or no `training`.
3. No skill or spell file has `classRestrictions`, and no spell file `minimumLevel`. One that does is reported at its place
   ("isn't a field of a skill"), and the skill or spell is left out.
4. These are reported with the class's file, the list, the row and the field: a slug that doesn't exist, a skill among the
   spells, the same one twice, a missing or misspelled field, a value of the wrong type, `minLevel` below 1, `maxProficiency`
   below 1 or above 100, `practiceFactor` below 1.
5. A row for a planned skill or one that is turned off is no mistake.
6. Importing the legacy rules over the class files keeps their `training`, and changes nothing else than before.
7. Creating a character, levelling, casting, `skillset`, `skills` and `spells` do and read as before.

## Tests

- `ClassListTests`: scenarios 1, 2 and 3. It holds the 89 rows as they were in the skill and spell files.
- `ClassTrainingTests`: scenarios 2, 4 and 5, each mistake with its whole message, and that it stops the server.
- `LegacyRulesImporterTests.ImportingAgain_KeepsTraining_AndChangesNothingElse` and
  `AClassFileThatCantBeRead_StopsTheImport`: scenario 6.
- `SkillFileTests.AFieldThatNothingUses_…` and `SpellValidationTests.EachValue_IsChecked`: scenario 3 for a file that has the
  old fields.
- Scenario 7 is what the other tests hold, unchanged.

Earlier tests that changed, because they used `classRestrictions` or took a file away that a class names:

| Test | Now |
|---|---|
| `SkillFileTests.FormulaAndClassReferenceLocations_…` | `FormulaLocations_…`, with kick's `checks` in place of track's restrictions |
| `SkillFileTests.BrokenDocuments_…` | A null in backstab's `requires` in place of one in the restrictions |
| `SkillFileTests.BrokenExecutableFormulaAndClassReference_…` | `…AndTraining_…`: the mistake is in the ranger's file |
| `SpellValidationTests`: four mistakes, fields in another case | The same rules with `mechanics` |
| `SpellValidationTests.AClassRestrictedTwice_…`, `AClassRestriction_WithoutAClass_…` | Gone; `ClassTrainingTests` has the same for a row |
| `RulesContentLoaderTests`: skills and spells that name classes | Gone with `CheckClassReferences` |
| `SkillMetadataLoaderTests.LoadSkills_ShouldLoadClassRestrictions` | Gone; `ClassListTests` has every row |
| `DamageSpellTests.TheNewSpells_HaveLegacysNumbers` | Reads the classes' numbers from the classes |
| `OldBundleAlongsideFiles_…`, `BothLayouts_…`, `MagicMissile_TwiceOrMissing_…`, `TwoAbilitiesThatShare_…` | The classes' rows go away, or the slug comes back, with the file |

## Not this time

- Using the lists: guildmasters, practice and improvement ([the plan](../plans/class-training.md)).
- Legacy's rows for skills and spells that are only planned.
- Moving the class files to `content/rules/classes/`, class families and starting skills (*class-file-migration*).
- Mob classes (`content/mob-classes/`).
- `type`, `school`, `castTimeRounds` and `mechanics.note` in the spell files.
