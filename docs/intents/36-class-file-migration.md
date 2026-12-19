# A builder can reorganize class files and review imports without losing edits

## Why

A builder can already put spells into folders, but moving Wizard into a folder
of mage classes makes it disappear from the class loader. Even renaming the
file breaks it. Races and progression still refer to `wizard`, so a change made
to tidy up the files can prevent the game from starting. Before classes take
on learning requirements, a builder should be able to organize all 17 classes,
validate a change and reconnect an existing Wizard with the same progression.
Today the rules importer writes straight into whichever folder it is given.
A builder who has edited Wizard should be able to regenerate the legacy rules
for comparison without having to recover an overwritten file.

A Paladin starts with higher Strength and Wisdom but improves Wisdom and
Intelligence more often. Today's files only describe growth. Capture the
starting modifiers and skill grants while the legacy source is being checked,
so a later creation job can use them without guessing from growth or training.

A Paladin belongs to the Cleric family even though its XP curve is fighter.
Builders should be able to describe that relationship once and later refer
to the family in access requirements without editing C# or inferring membership
from unrelated rules.

## Shape

Start from main including #194 (`9c54771`). Read `docs/architecture.md`,
`docs/plans/class-training.md` through Class files, the migration section of
`docs/plans/spell-jobs.md`, `docs/plans/levelling-and-classes.md`, the class
and progression schema and intents 26–28 and 31–35. This advances #121.
Keep the broader content work open.

1. Move the 17 shipped files from `content/classes/` to
   `content/rules/classes/`, initially flat. Each is one JSON object. Add
   `"version": 1` beside the stable slug `id`. Preserve all existing fields,
   values and array order, including all 40 male/female title pairs. Keep the
   class ID, legacy number, display name and menu letter independent. Legacy
   anchors are `structs.h:230–253`, `constants.c:193,987,2181` and
   `limits.c:245–302`. The shipped data is the comparison baseline.
2. Use `ContentDiscovery.Find(contentRoot, "rules/classes")` from #185.
   The class reader owns parsing, version checks, ID claims and validation.
   The slug in the document is the sole class identity for references and
   persistence. Match it ordinally. Never derive it from a path or a display
   name. Renaming a file is safe. Changing a slug changes identity.
   Retain the actual content-relative path through cross-file
   checks, including menu collisions. Keep paths out of gameplay and saves.
3. Validate each field and collection element before constructing a class.
   Require the documented fields with their JSON types, nonblank identifiers
   and names, a one-letter lowercase menu key, valid curve and profile IDs,
   recognized prime stats, a boolean strength bonus, a positive THAC0 divisor
   and 40 title objects with male and female text. Check the existing legacy
   number mapping. Reject unknown and duplicate properties, including duplicates
   differing only in case. Preserve existing case-insensitive property matching
   and comment handling. No silent defaults for missing or malformed fields.
   Collect all unambiguous readable ID claims across the tree, even on an
   otherwise invalid class. Report every conflicting path. No winner by order.
4. Keep required class configuration fatal. Accumulate independent findings
   for startup and `--validate` before refusing the snapshot. Include the real
   file, written field or array index, ID when known and reason. Keep failures
   controlled even if a file cannot be inspected or a reference cannot resolve.
   Preserve menu, race, progression membership, skill and spell checks.
5. Have `elitemud-import rules <legacy> <staging-root>` generate a separate
   tree for review. Write versioned classes to `rules/classes/<slug>.json`
   there. Preserve the existing relative paths for races, progression and the
   log. Keep legacy mapping and skipped slots in the importer. The filename is
   only an export convenience. No lookup or update of live files by slug.
   Document how to compare by slug and manually apply selected changes to the
   existing file even when its path differs. Validate the resulting game tree.
   Update fixtures, CLI help, schema, architecture, roadmap and the next intent.
6. Extract ordinary single-class starting modifiers and initial skill
   proficiencies into all 17 documents and retain them in the loaded class
   definition. Validate them in the same pass as every other class field.
   Do not apply them at creation, login, level-up, remort or admin rebuild.
   No changes to player state, saved proficiency or skill registration.
7. Add one required `family` slug to every class. Discover versioned family
   documents under `content/rules/class-families/` with the same discovery
   and validation conventions as classes. Load families before binding class
   references in the same rules snapshot. Include both trees in staged imports.

### Class families

One complete family document, for example `rules/class-families/cleric.json`:

```json
{ "version": 1, "id": "cleric", "name": "Cleric" }
```

The relevant fields in Paladin:

```json
{
  "id": "paladin",
  "family": "cleric",
  "xpCurve": "fighter",
  "levelUpProfile": "priest"
}
```

- A family has only a required version, stable slug and nonblank display
  name. Apply the class rules for slug syntax, version, unknown fields,
  duplicate properties, duplicate ID claims and real file locations.
  Class and family IDs have separate namespaces. Both can define `cleric`.
  Only a valid, unambiguous family can satisfy a reference.
- Resolve the slug once at load time. In Game expose a required typed
  reference such as `ClassFamilyDefinition Family` on `ClassDefinition`
  and a family catalog on `RulesContent`. Use the same resolved definition
  for classes in a family. Keep the serialized reference in the file model.
  No enum, runtime whitelist, default family, repeated string lookup in
  gameplay or separate membership list. Save the existing class identity only.
- Legacy import owns the mapping from the four groups in `structs.h:230–253`
  and `utils.h:279–297`. Emit four family files in staging and the matching
  slug on each imported class. Preserve gaps in the legacy numbers. Never
  compute family from a number, folder, curve or profile in the running game.

| Shipped family | Legacy single classes |
| --- | --- |
| `magic-user` | Magic-user, Psionicist, Wizard, Illusionist |
| `cleric` | Cleric, Monk, Druid, Paladin |
| `thief` | Thief, Bard, Assassin, Mariner, Ninja |
| `warrior` | Warrior, Knight, Ranger, Cavalier |

These four families are initial content. A builder can add a fifth by file
alone. Family membership conveys no inherited stats, skills, training,
equipment permissions or access. Future access requirements can resolve a
family through the same catalog. Leave their syntax and enforcement for later.

### Starting data

Character creation owns the shared base attributes. Today `CharacterStart.Stat`
supplies 11 for each of STR, INT, WIS, DEX, CON and CHA to both creation and
admin rebuild. Leave that rule in place. Class files contain only the changes
to those scores. A later creation job will apply them once.

Ranger fragment referencing Hunt by its stable skill slug:

```json
{
  "startingModifiers": { "str": 2, "con": 2 },
  "startingSkills": [
    { "skill": "hunt", "proficiency": 75 }
  ]
}
```

- Require a `startingModifiers` object keyed by the six ordinary attribute
  IDs. Each supplied value is a signed integer added to its base. An omitted
  key contributes zero. An explicit `{}` means no changes. Reject missing
  or null objects, duplicate keys, unknown stats and malformed values.
  Keep these modifiers independent of `primeStats`, family and `strengthBonus`.
- Follow first entry at `interpreter.c:2096–2099` to `act.wizard.c:2082–2127`
  and `2146–2204`. In the importer read the six base assignments and class
  overrides in `roll_abilities`. Emit only nonzero differences, calculated
  per attribute as assigned score minus source baseline. Read skill grants
  from the class switch in `do_start`. Exclude racial overrides, remorts and
  the first level gain. Treat an unreadable baseline or missing expected
  class case as an import error. Do not copy the baseline into class files.
- Compare all six scores per class. Ordinary starts have 11 except for two
  scores at 13. Magic-user, Wizard, Psionicist, Illusionist, Cleric and Druid
  raise INT/WIS. Monk and Paladin raise WIS/STR. Thief, Assassin, Bard, Mariner
  and Ninja raise DEX/STR. Warrior, Knight, Ranger and Cavalier raise STR/CON.
- Check all 15 class grants. Thief and Bard each get Sneak 10, Hide 5,
  Steal 15, Backstab 10 and Pick Lock 10. Assassin gets Sneak 15, Hide 10 and
  Backstab 20. Mariner gets Swim 20 and Ranger gets Hunt 75. Write an empty
  list for the other 12 classes. Distinguish no grants from a missing switch.
- Require `skill` and `proficiency` for each entry. Resolve each slug through
  the skill definitions from `complete-ability-catalog`. Use the typed skill identity
  in the loaded class. Class data holds no numeric skill reference, display
  name or filename. Do not maintain a second identity list or resolve by
  class-specific string switches.
- During import resolve the C symbol via `spells.h` to the restored numeric
  ID, then obtain the slug from the canonical skill files. Keep catalog inputs
  read-only and separate from the clean staging destination. Document how
  the CLI supplies the source catalog. The current reader is internal to Server.
  Keep CLI on its existing Game and Legacy dependencies. Pass the resolved
  lookup to Legacy and test CLI identity results against Server for nested
  files and duplicate IDs or slugs across statuses.
  Fail clearly on unknown or ambiguous mappings before emitting output.
- A planned or disabled skill is a valid identity. Preserve its proficiency
  in the class definition without granting it, registering a handler or
  changing availability. Unknown, wrong-kind, duplicate or ambiguous
  references are class errors. No fallback to a name or number. This job
  neither changes skill IDs nor rewrites test saves.
- In `ServerBootstrap.BuildRules`, read skills once before binding classes.
  Share `skillFile.Catalog` with the rules loader and skill metadata registry.
  Use `AbilityCatalog<SkillId>.TryResolve` for starting skills and `SlugOf`
  for export. Keep the reverse checks of ability class restrictions after
  class binding. No second scan or dependency on playable handlers.

## Check the legacy data before and after the move

A file comparison alone would preserve any old import mistake. Compare the
frozen C sources, a clean staged export, the shipped files and the loaded
definitions by slug. Record coverage and any differences in the intent.
Use small fixtures for automated tests so CI needs no private legacy tree.
The following numbers describe the frozen source, never runtime limits.

| Check | Source and expected result |
| --- | --- |
| Identity and display | `structs.h:230–253`, `constants.c:77,987,2181`. All 17 single classes, their original numbers, menu letters, names, color codes and 680 title pairs. Ninja remains 19, menu key `s`. Preserve the gaps. |
| Favored stats and exceptional Strength | `limits.c:44–80,118–130`. Check both prime stats on every class. Only Warrior, Knight, Ranger and Cavalier get `strengthBonus`. Explicit false matters as much as true. |
| Progression and combat | `constants.c:987`, `limits.c:149,245–308`, `fight.c:1075–1128`. Check XP rows, curve and level-up profile membership, gains and THAC0 divisor separately. Paladin uses fighter XP, priest growth, WIS/INT, no exceptional Strength and divisor 4. Warrior uses fighter growth and divisor 3. |
| Race access | Decode `structs.h:259–283` against `constants.c:193–228`. Compare the actual allowed sets across all 25 race definitions, not just the 91 single-class links in total. Bit 4 (`NE_CLASS`) is Psionicist, bit 18 is Ninja. Preserve logged exclusions of unused and multiclass slots and the missing Angel row warning. |

### What a comparison of the existing fields misses

Trace from consumers back to the source as well. In the intent, distinguish
data carried by the class file, data owned elsewhere and behavior the port
doesn't represent yet. Check these known omissions without enabling them
as a side effect of moving files. Report new gaps to the owner.

- Race innates, exceptional remort rules and race changes have separate
  paths (`act.wizard.c:2129–2141,2207–2371,4477–4506`). Dual/triple display
  abbreviations also live separately (`utility.c:393–398`).
- Check class predicates against actual callers. The thief family can peek
  (`utils.h:283–287`, `act.informative.c:590–600`). Guild guards check families
  (`spec_procs.c:945–989`). Do not infer access from XP or assume every
  named macro works. Some compare a modulo-four value to a class ID above 3.
- Item class exclusions use the item's mask and the original class numbers
  (`act.obj2.c:723–738`, `spec_procs.c:1954–1971`). The object importer keeps
  nonzero masks as decimal strings. The runtime has no corresponding reader
  at #186. Object 117 has mask 4369, covering Magic-user, Psionicist, Wizard
  and Illusionist. Confirm that the move preserves these number mappings.
  Equipment and guard enforcement are separate gameplay decisions.

## Choices

- Legacy assigns 13 directly over a base of 11. Store +2 so a future
  character creation rule can change the base without rewriting all classes.
  A base of 12 would yield 14. This is a deliberate difference if the base
  changes. This migration loads the data only.

- Use lowercase ASCII letters and digits in nonempty groups separated by
  single hyphens. Match the entire string (`[a-z0-9]+(?:-[a-z0-9]+)*`).
  Examples include `wizard` and `magic-user`. Reject whitespace, uppercase,
  underscores, path separators and leading, trailing or repeated hyphens.
  Never trim, case-fold or repair IDs silently. Preserve all 17 shipped slugs.
  References must resolve to the exact slug. Keep display names editable.

- Follow #185 for discovery and required integer version 1. Reject missing,
  fractional, repeated and unsupported versions. A version error names the
  supported version and the supplied value when present. Keep the existing
  generic filename check for races, XP curves and level-up profiles.
- Class data is required for character creation and progression. A bad class
  cannot silently disappear while the game starts with the rest. A bad spell
  retains its existing isolation. No change to the spell reader or to
  `ContentDiscovery` should be needed for either tree. Extend the architecture
  guard to keep class and family knowledge out of discovery and verify the
  bound class exposes a typed family reference. Keep Server dependencies out of Legacy and Game.
- Clean cutover. Retire the old reader in this change. An old
  `content/classes/` tree with class JSON gets one actionable migration error
  naming the new folder, version and schema. Never read old definitions as
  fallback, merge them or let them claim IDs. An empty old directory is harmless.
  When only the old files exist, lead with the migration instruction and avoid
  a cascade of missing-reference errors caused solely by the move.
- Stage every rules import. Use a new or empty destination outside game
  content. Allow the existing input `meta/legacy-import.json` to be copied
  into staging first. Read it without changing it so race decisions survive.
  Keep the existing missing-config warning. Show this workflow in the docs.
- Enforce the destination check in `LegacyRulesImporter.ImportAsync` for CLI
  and direct callers before writing any output. Refuse an occupied destination
  (including a previous run), a linked output tree or a destination that cannot
  be inspected. Name the path and suggest a fresh folder. Return a nonzero CLI
  exit. This replaces the old after-the-fact stale-file warning for rules imports.
  Create output files exclusively, including the log, so a later collision
  cannot truncate anything. No automatic copy-back, cleanup, force flag or
  overwrite of existing files. Other import commands are outside this change.

## Scenarios

Use disposable content trees. Exercise each broken class document through the reader,
startup rules and `ServerBootstrap.ValidateContent`. Assert the specific
finding and path, controlled startup refusal and nonzero validation exit.
An unrelated error cannot satisfy a test.

1. **All 17 survive the move.** Compare every shipped document with its prior
   values excluding version, location, family and the new starting fields.
   Check the four family definitions and all 17 memberships against the table.
   Check the starting data independently against the source examples above. Load the complete rules and verify
   the resolved class IDs, menu choices, stats, titles, XP curves and profiles.
   Exercise both strength flag values in controlled level gains. Verify that
   the same attack progression and race choices survive moving the files.
   In a test only, combine the creation baseline with loaded modifiers for
   every class. Compare all 102 scores with legacy before the first gain.
   Ranger has only STR +2 and CON +2. Paladin has STR +2 and WIS +2 but
   retains WIS/INT growth. Check all six stats still start at 11 in play.
   Verify Ranger's `hunt` resolves to Hunt (334) at 75, never Track (333).
   Check Assassin's `backstab` resolves to Backstab (315) at 20. Keep Hunt planned.
   In a separate fixture disable the complete
   Backstab definition. Assassin still binds 315 at 20 and Backstab leaves
   play. Changing only Hunt’s status to disabled must still fail mechanics
   validation (intent 34). Rename each skill file and display name without
   changing the slug. Both references must still bind. Create, save,
   reload and rebuild characters against the existing behavior. Even an
   implemented starting skill must not be awarded by this migration.
   Start the real server once and run `--validate` on shipped content. Verify
   no new findings. Keep a reproducible check without a second live catalog.
2. **Wizard moves twice.** Create and save a Wizard with an eligible race.
   Move `wizard.json` to `rules/classes/arcane/schools/blue.json`, then rename
   it again. Reload after each move. The same menu letter selects Wizard,
   the saved character reconnects as Wizard and a level gain uses the same
   curve, gains with controlled inputs and title. Existing spell and skill
   references still resolve. A renamed race file still fails its old check.
   Move the Magic-user family file into a subdirectory and change its display
   name. Wizard and Illusionist still resolve to the same typed family.
   In a test copy add a fifth family by JSON alone and point Wizard at it.
   Verify the new reference, unchanged Illusionist and unchanged player
   behavior without changing registration, discovery or gameplay code.
3. **Neither copy wins.** Put another `wizard` in a different branch. Report
   both real paths, even if the second copy says version 99. With distinct
   IDs but the same menu key, name both files and the key. Break a moved
   class's `xpCurve` and verify the error identifies the moved file. Retain
   the reverse check when a valid curve omits a class that uses it.
   Repeat the duplicate test with family files. Remove the Cleric family
   while leaving the Cleric class. Paladin must fail at its own `family`
   field with the missing slug. Neither the class nor a filename repairs it.
   Refuse the snapshot on ambiguity, absence or failed family discovery.
4. **Errors are specific and collected.** In otherwise valid copies try
   missing version, `1.0`, `"1"`, `version` plus `Version`, a misspelled
   `strengthBonuss` beside valid `strengthBonus: false`, a null title row,
   a misspelled field in `titles[39]` and an invalid `primeStats[1]`.
   Test missing, null, misspelled and array-valued `family` references.
   Reject a family file with a blank name, unknown field or invalid version
   at its actual path. Check independent errors in both trees in one run.
   Remove `strengthBonus` from Warrior and from Wizard separately. Both
   must report the missing field. Reject a string `"false"` as well.
   Try `Wizard`, ` magic-user`, `magic--user` and `../wizard` as IDs in
   otherwise valid files. Assert slug errors at `id`, even if the filename
   is valid. Accept an empty modifier object and a single negative modifier.
   Reject a missing object, duplicate stat, unknown stat and a quoted or
   fractional amount at the actual path, e.g. `startingModifiers.str`.
   Reject the obsolete draft key `startingAttributes`. Try a duplicate skill, `sneek`,
   a spell-only slug, numeric 334 and the retired `legacySkillId` shape.
   Report the written key or `startingSkills[0].skill` as appropriate.
   Reject a proficiency above 100 at `startingSkills[0].proficiency`. Check malformed lists, wrong
   scalar types and invalid JSON. Put faults in
   separate files and in one document. Later readable entries still get checked.
5. **No unsafe fallback.** Test old only, both roots, missing or empty new
   root and a stale old copy with a colliding ID. With old JSON present,
   startup must refuse and `--validate` must exit nonzero even when the new
   tree is valid. Assert one migration message and no duplicate ID from
   the old copy. Empty the old folder and verify the valid new tree passes.
   A dot file is ignored. A link or failed inspection is reported at its path,
   never opened or treated as an empty successful scan. Bound any pipe test.
6. **Stage without overwriting.** Use two fresh destinations with the same
   copied configuration. In a separate legacy fixture omit a class from
   `improve_abilities`. Fail with the class and rule named instead of
   exporting empty prime stats and a false flag. Change `stradd = TRUE;` to
   `stradd=TRUE;` and verify the bonus survives. A commented assignment
   must not enable it. Run the same probes through CLI and direct import.
   Include minimal starting rules in the import fixture. Change the source
   STR baseline to 12 with Ranger STR still 13. Expect STR +1 and CON +2
   in that fixture. Remove the STR baseline and require an import error.
   Check `SKILL_PICK_LOCK` becomes `pick-lock`. A fixture with a different
   slug for the same ID must emit the supplied slug. Verify the input
   catalog stays unchanged. Drop a required source section, reference an
   undefined skill symbol or remove the corresponding skill definition. Report the source
   failure instead of emitting empty starting data.
   Compare generated definitions from the two clean runs, load them and verify
   the input config is unchanged. Include the family files in the comparison
   and destination protection checks. Check a moved `wizard` still loads after
   applying a selected change to its existing path. Through the CLI and direct
   importer, retry into a previous output and a disposable game tree with an
   edited Wizard at a nested path. Include a destination with only a preexisting
   log, a linked output folder and a failed inspection. Assert refusal before
   any output, no duplicate Wizard and identical file lists and bytes, including
   races, progression, metadata and link targets. Simulate a file appearing
   after the initial check and verify that the write fails without replacing it.
7. **Spell tests still exercise real class loading.** A temporary tree used by BuildRules
   must include usable copies of `rules/classes`, `rules/class-families`
   and `rules/skills` even with no spells. Standalone spell reader tests
   need no class tree. Pass the existing skill catalog in TestGame too. Compare the full identity catalog
   and playable subset separately against the job base. Mind Jab and Gravity
   Focus remain playable in the unmodified baseline. Check
   startup and validation against a clean baseline. Reuse intent 35’s
   inventory and availability tests (199 identities, 20 active, 179 planned).
   Keep both Ranger save cases green. A fresh Ranger has no stored Hunt.
   Existing opaque Hunt 334 and its gain time survive reconnect and resave. Change a nested class in
   the copy and put an old file beside it. Verify the throwaway source tree
   stays byte-for-byte unchanged, including on case-insensitive filesystems.

### Regression coverage

| Scenario | Tests |
| --- | --- |
| 1 | `LegacyRulesContentTests` checks the original field values with a checksum of the base revision, family membership, all 102 starting scores and all 15 grants. `ClassFileMigrationTests` checks planned Hunt, disabled Backstab and renamed skill files. `CharacterCreationRulesTests` exercises creation, save, reload and rebuild without awarding Backstab. Existing `ExperienceServiceTests` covers both exceptional Strength flag values. |
| 2 | `WizardCanMoveAndRenameWithoutChangingIdentity`, `SavedWizardReconnectsAndGainsTheSameLevelAfterBothMoves` and `NestedFamilyMovesAndAnotherCanBeAddedByContentAlone` cover movement, saved character selection, level gains and extension by file. `RulesContentLoaderTests.IdNotMatchingFileName_IsReported` covers the old race naming rule. |
| 3–5 | `ClassFileMigrationTests` covers duplicate claims, wrong versions, menu collisions, unresolved families, independent written-path errors, old trees, links and hidden files. `RulesContentLoaderTests` retains the reverse progression check. |
| 6 | `LegacyRulesImporterTests` covers direct and CLI imports, source failures, repeatability, renamed canonical skill definitions, occupied and linked destinations, and exclusive writes after inspection. |
| 7 | `SpellFixtureTests`, `FormulaConstraintTests`, `LegacyAbilityInventoryTests`, `CharacterCreationRulesTests` and `CharacterMapperPersistenceTests` exercise disposable content, the retained identity and playable catalogs and both Ranger save cases. |

## Not this time

- No family-based access checks or inheritance. No change to the shared creation baseline.
  No application of starting modifiers or skills, racial innates, remort
  mechanics or item enforcement. Report the coverage gaps for owner review.
- No `training` fields, movement or correction of spell or skill requirements,
  eligibility changes, guild practice, multiclass behavior or disciplines.
- No changes to character creation choices, class balance, leveling, title
  storage, saves, race or progression formats, spell versions or casting.
- No generic JSON framework, new shared project, live reload or unrelated
  importer fixes. Keep the known object importer test failure separate.

## What changed

- Class and family readers use the same recursive discovery as skills and
  spells. The class reader validates each written field, binds curves,
  profiles and families, and resolves starting grants with the catalog
  startup already reads. Character creation, progression, combat, and save
  callers still use the class slug and the existing rules. A new family
  takes a family document and a class reference.
- `LegacyRulesImporter` reads ordinary starting data from `roll_abilities`
  and `do_start`. The CLI uses the canonical skill files to turn IDs from
  `spells.h` into skill slugs. Imports stage definitions and write each
  output exclusively, including the log. The optional copied configuration
  keeps race availability decisions.
- A clean export from the frozen source matched the shipped JSON by slug
  across 17 classes, four families, 25 races, six XP curves and four
  level-up profiles. Before moving the files, the audit independently
  compared all 680 title pairs, all 680 XP rows and the 1,853 interpolated
  per-class thresholds for levels 1–109. It checked the original class
  numbers, menu letters and color codes, the prime stats and exceptional
  Strength flag, and the 91 single-class links across all 25 race masks.
  The export log records 14 omitted race links, the three unused class
  slots, the three deferred dual/multiclass slots and the missing Angel row.
  Psionicist is bit 4 and Ninja is class 19, bit 18, menu `s`.

- Review regressions check that a missing or empty grant-bearing C case,
  a duplicate starting case and an out-of-range attribute delta fail before
  export. Moved class paths and written fields appear in menu and progression
  diagnostics, including a menu collision on a class with a broken curve.
- The CLI and server compile the same skill document reader. Both accept
  UTF-8 with or without a BOM and reject UTF-16. The CLI reports every
  duplicate ID and slug claimant, including copies in other subdirectories,
  before writing an export.

## Different on purpose

- Stored stat deltas are the source's assigned score minus its base. The
  shipped data has two +2 modifiers per class. Applying a different base
  later can produce a different total. The current character creation and
  rebuild paths retain the shared base of 11, and they grant no starting skills.
- The clean cutover rejects old JSON at startup and in validation. Move each
  document to the new tree and supply the version, family and starting fields.
  Keeping a staged export separate preserves builder edits.
- The existing port caps exceptional Strength at 100 during growth, an
  explicitly documented and tested behavior in `ExperienceService` and
  `ExperienceServiceTests`. A legacy increase from 98 can run beyond 100.
  The class flag remains the same for every class.

## Left for later

- Class files carry progression references, titles, prime stats, exceptional
  Strength eligibility, THAC0 and ordinary starting modifiers and skill
  grants. Race innates, remort overrides and race changes belong to their
  own creation and administration paths (`act.wizard.c:2129–2141,2207–2371,4477–4506`).
  Dual/triple abbreviations have separate display logic (`utility.c:393–398`).
- The Thief family can use `peek` in the original (`utils.h:283–287`,
  `act.informative.c:590–600`). `guild_guard` checks all four families
  (`spec_procs.c:945–989`). Ordinary legacy guild practice delegates to
  `guild`, while the castle Training Master restricts practice to the Warrior
  family (`spec_procs.c:423–483`, `castle.c:490–495`). Specialized macros in
  `utils.h` that compare a modulo-four value to a class ID above 3 cannot match.
  The snapshot carries family membership for future access work.
- Equipment masks belong to items. Object 117 has mask `4369` for the four
  Magic-user classes. Those legacy numbers still bind and the object
  importer keeps nonzero masks as decimal strings. Runtime equipment class
  exclusions and walk-in guild guard rules remain deferred.
- [#121](https://github.com/xergon85/EliteMUD-CS/issues/121) remains open for
  the learning data and training changes described in the [plan](../plans/class-training.md).
