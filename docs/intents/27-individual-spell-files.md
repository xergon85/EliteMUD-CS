# A builder can copy, move and validate individual spell files

## Why

Today a builder adding a ward based on Bless has to edit the same JSON array that
holds every spell. A missing comma in that copy can make the whole file unreadable,
taking unrelated spells out of play. A builder should be able to copy Bless into a
folder of wards, fix a mistake in the new spell while the originals still work,
and reorganize the folder without players losing learned spells or active buffs.

## Shape

- Move the seven shipped entries to `content/rules/spells/`, initially flat, with
  readable names such as `magic-missile.json`. Each file is one JSON object. Add
  `"version": 1` alongside `id`, keeping all existing spell fields and values.
  Remove the bundle's envelope and keep the individual descriptions.
- Shared discovery takes a content root and a caller-selected subtree. Return JSON
  file locations in stable ordinal order by content-relative path, preserving nested
  directories. Surface enumeration failures with their path and continue independent
  branches. Stay inside the selected tree and avoid link cycles. No spell names,
  IDs, JSON parsing, version policy or registration in discovery.
- The spell reader selects `rules/spells`, checks each document's version and shape,
  and uses #184's field checks and adapters. Collect ID claims across the entire tree
  before registration. Keep the actual relative file and written field path through
  binding, startup and `--validate`. No synthetic array index or leading dot.
- Keep the existing binding, registry, cast, grant, tick and save paths independent
  of filenames. A second content type should supply its own root and reader without
  editing discovery. Prove this with a second test tree through the same interface.
  Extend the architecture guard to keep spell and parsing dependencies out of discovery.
  Leave the class and race filename rules in their existing reader.
- Update the schema, roadmap and architecture notes to reflect what ships. Document
  the migration from the bundle with one real example. Preserve the earlier intent
  records as history. This does not close the broader content work in #121.

## Choices

- Numeric IDs remain authoritative. Folders and filenames are for builders. File
  order controls diagnostics only. A copy needs a fresh positive ID.
- Version policy. Require integer 1 per document. The previous version 2 described
  a bundle. Reject unsupported versions locally with the given and supported versions.
  No silent defaults or guessing from the shape.
- Migration. Split the seven entries once and retire bundle loading. If
  `spells/spells.json` remains, report one actionable migration error naming the new
  directory. Never merge it, claim its IDs or fall back to it. Report a missing or
  empty new tree clearly, avoiding redundant errors for the same old-only installation.
  Keep old spell-field adapters and save compatibility.
- Retain #184's error isolation, warning behavior and fatal configuration checks.
  A malformed file cannot hide valid siblings. Preserve the existing rules for
  unambiguous readable ID claims on invalid entries.

## Scenarios

Use disposable content trees. Exercise the reader, startup rules and
`ServerBootstrap.ValidateContent` with the same inputs. Assert paths, reasons and
counts against a clean baseline. Run the real server startup and `--validate` too.

The spell tests share two helpers. `SpellTree` holds a content folder's spell files by path under `rules/spells`:
`SpellTree.Shipped()` reads the content's own and throws if it finds none, so no test can pass on an empty scan.
`SpellContent` writes a copy of the content with those files (its other folders and the zones linked to the real
ones, the old `spells/spells.json` when asked), and its `Check` is #184's: the same input through
`ContentLoader.ReadSpells`, `ServerBootstrap.BuildRules` and `StopOnBrokenRules` (which must not throw), startup's
`ReportSpells` and `ValidateContent`, asserting the exact errors, now by file and path
(`rules/spells/cure-light.json, manaCost`), the exact `--validate` count, every finding printed once and logged once,
and startup's summary line.

1. **Seven spells survive the split.** Compare all seven records with the bundle
   at `f497822`, excluding only source locations and document metadata. Record the
   comparison without shipping a second authoritative copy. IDs 1, 3, 5, 15, 16,
   30 and 32 bind. Keep casts, saves, class access, formulas and prefix order.
   Convert tests that open or rewrite the aggregate, including formula checks.
   Prove they still visit the shipped spells and cannot pass on an empty scan.
   - The comparison was run once, when the spells were split, so no copy of the bundle ships and the suite doesn't
     need the Git history: each entry of `git show f497822:content/spells/spells.json`, parsed, equals its file
     parsed without `version`, which is `1` (`7 of 7 bundle entries equal their files without version`):

     ```sh
     git show f497822:content/spells/spells.json | python3 -c '
     import json, sys, glob
     bundle = json.load(sys.stdin)["spells"]
     files = {}
     for path in glob.glob("content/rules/spells/**/*.json", recursive=True):
         spell = json.load(open(path)); assert spell.pop("version") == 1; files[spell["id"]] = spell
     assert sorted(files) == sorted(entry["id"] for entry in bundle)
     assert all(files[entry["id"]] == entry for entry in bundle)'
     ```
   - Tests: `SpellFileTests.TheShippedSpells_AreOneFileEach_AtVersion1` (each file named after its spell, at version
     1; the real content reads with no finding, the seven ids, each spell's source its own file). `APrefix_FindsTheLowestNumber_WhateverTheFileOrder`
     (cure critic moved to `z/cure-critic.json`: `cure` is still 15). `SpellValidationTests.TheContent_HasNoSpellFinding_AndEverySpellBinds`
     (no finding, the seven cast, none disabled). Every test that opened or rewrote the bundle now takes a
     `SpellTree`: the validation, buff, Meadow Mend, Meadow Ward, missing-armor, formula-constraint, effect-field,
     effect-catalog, cast-command and loader tests, unchanged in what they check but for the place a finding names.
     `FormulaCheckerTests.ContentFormulaFields_AllReachTheirSlots` walks the files under `rules/spells` and asserts it
     saw the seven ids.
2. **Move a learned buff.** Learn Bless at 80%, cast, tick and save. Move the file
   to `rules/spells/wards/divine/favor.json`, restart and restore before any cast.
   Check gain time, proficiency, remaining counter, both bonuses and expiry.
   Copy a spell under a fresh ID and name in a deeper folder. Grant and cast it
   by name and number without editing a manifest or C#.
   - Tests: `SpellFileTests.ALearnedBuff_SurvivesItsFileMoving` (bless known at 80% with a gain time, cast and one
     tick: 5 hours; saved, moved, a new game: the same proficiency and gain time, 5 hours, +2 hitroll and +5 saving
     magic, no line on login; still on after 5 ticks, off after the 6th with `You feel less righteous.`) and
     `ACopyInADeeperFolder_IsGrantedAndCast_ByNameAndNumber` (`wards/divine/lesser/minor-favor.json`, 991: `setspell
     'minor favor' 90`, `cast 'minor favor'` and `cast 991 friend`, each an affect of spell 991).
     `SpellValidationTests.RenewalLeftOut_IsAverage` now puts its copy in `wards/divine/`.
3. **Discover only the requested files.** Use two roots with identical basenames,
   nested folders and non-JSON neighbors. Prove stable results in reversed creation
   order, no leakage across roots and no parsing by discovery. Exercise a failed
   subtree and a link cycle where supported. Other branches remain discoverable.
   - Tests: `ContentDiscoveryTests.EachTree_FindsItsOwnJsonFiles_InOneOrder` (`rules/spells` and `world/notes` with a
     `bless.json` each, nested folders, `README.md`, `bless.json.bak`, `notes.txt` and a `rules/spellsextra` beside
     them, made in either order: each tree's JSON files only, `rules/spells/wards-old/armor.json` before
     `rules/spells/wards/bless.json`), `AFile_IsFound_WhateverItSays` (a file that isn't JSON, one that isn't UTF-8 and
     one nobody may read: found, nothing told), `ASecondContentType_BringsItsFolderAndReader` (a test reader of notes,
     through the same `Find`), `AFolderThatCantBeListed_IsTold_AndItsNeighboursAreFound` (a folder without
     permissions: `rules/spells/locked`, `can't be listed: ...`; skipped as root or on Windows),
     `ALink_IsNotFollowed_AndIsTold` (a link to the tree itself, to `world/notes` and to a JSON file outside: each
     `is a link, which isn't followed`; a link named `readme.txt` is no JSON file and isn't told),
     `AMissingTree_IsNotFound` and `ATreeOutsideTheContent_IsRefused` (`../elsewhere`, `/etc`). From the Codex review,
     each seen failing first: `ALinkOnTheWayToTheTree_IsNotFollowed` (`rules` or `rules/spells` a link elsewhere: told
     at the link, nothing found) and `AFolderOnTheWayThatCantBeListed_IsTold` (`rules` without permissions: `can't be
     listed` at `rules`, rather than a tree that isn't there and a warning).
     `ContentDiscoveryRuleTests.Discovery_KnowsNoSpell_NoGame_AndNoJson` (ArchUnit: the discovery types depend on
     nothing in `System.Text.Json`, `EliteMud.Game` or `EliteMud.Application`, no type named `*Spell*` and not
     `ContentLoader`; the same rule on `ContentLoader` fails, so the rule sees dependencies) and
     `Discovery_NamesNoSpell` (Roslyn: no text in `ContentDiscovery.cs` says spell).
4. **No winner across files.** Copy Bless with ID 3 into another directory under
   the same basename. Break a non-ID field on one copy. Both locations appear,
   neither is playable and unrelated spells work. Reverse path order and repeat
   with Magic Missile (32). Repair and verify saved knowledge survives.
   - Tests: `SpellFileTests.ACopyWithTheSameId_InAnotherFolder_LeavesBothOut` (bless and magic missile, the copy at
     `wards/<same name>` or the original moved there, the copy's `manaCost` `"8"` or not: each `id` is `is 3, as at
     rules/spells/wards/bless.json; no spell with this id counts until only one has it` at both files, plus the
     copy's `manaCost`; neither is defined, the other six cast; a character who knew it at 80% gets the unknown
     spell's words and still casts armor; with the copy gone, 80% and the gain time are back and the spell is
     found). `SpellValidationTests.TwoBlesses_AreBothOut_AndBothTold`, `ADuplicateId_IsToldAsWritten`,
     `ABrokenEntry_StillClaimsItsId` and `TheReport_StaysOneLineEach_AndShort` (five copies: `is 3, as at
     rules/spells/bless.json, rules/spells/copy-1.json, rules/spells/copy-2.json and 2 more`) as in #184, by file.
5. **Catch a typo that would otherwise default.** Replace only `renewal` with
   `renewel` in nested Bless. Require an unknown-field error at the actual file
   and `effects[0].renewel`. Omitting renewal entirely still averages. In sibling
   files try invalid JSON, a repeated key, an array root, missing version, string
   "1" and unsupported version 99. Report each independently in one run. Preserve
   parser locations and #184's disabled counts. No partial spells or double logging.
   - Tests: `SpellFileTests.EveryBrokenFile_IsToldInOneRun_AndTheOthersCast` (exactly seven errors:
     `rules/spells/wards/divine/bless.json, effects[0].renewel`; `broken/not-json.json` `isn't JSON at line 5,
     column 1: ...`; `broken/twice.json, manaCost` written twice, with its id 902 and name; `broken/list.json` `is a
     list; it takes an object, one spell`; `broken/no-version.json` `has no version; a spell file is version 1`;
     `broken/text-version.json, version` `is text; a spell file is version 1`; `broken/version-99.json, version`
     `is 99; a spell file is version 1`. Seven disabled; the six broken files give no spell, as the metadata has the
     seven shipped ids and no other; startup logs each finding once and its summary, bless gives the
     unknown spell's words and armor casts). `SpellValidationTests.TheFile_IsChecked` (each alone beside the seven:
     `5`, `[]`, no version, `"1"`, `99`, `2` with a `spells` list, `null`, version written twice, no id, a name
     written twice: one error each, one disabled, seven cast), `AMisspelledRenewal_IsAnError_AtTheMisspelling` and
     `RenewalLeftOut_IsAverage`.
6. **No accidental resurrection.** Try old bundle only, both layouts, neither,
   and an empty new directory. Check migration guidance and nonzero verification
   for invalid installations. With both present, remove one new spell and corrupt
   another. Neither returns from the bundle. Valid new files still work.
   - Tests: `SpellFileTests.TheOldFileAlone_IsOneError_AndNoSpell` (one error, `spells/spells.json: is no longer
     read: each spell is a file of its own under rules/spells/ now (docs/content-schema.md, Spells)`, `--validate`
     returns 1, no spell, and nothing else about spell files: the rest are the spell classes' warnings),
     `BothLayouts_ReadOnlyTheFiles` (the same error and the seven from their files; with armor's file gone and
     bless's `manaCost` `"8"`, neither is cast and the rest are), `NoSpellFiles_IsAWarning` (no folder: `rules/spells:
     isn't there, so the content defines no spell`; an empty one: `has no spell file`; `--validate` passes),
     `TheOldFile_AndAnEmptyFolder_AreOneError` and `WhatDiscoveryCantLookInto_IsAnError_AtItsPath` (a link inside
     `rules/spells`, an error at it, the seven read).

Seen failing first, against the bundle reader and a discovery that threw: every test in `SpellFileTests` and
`ContentDiscoveryTests`, and the converted tests (561 failing, with the files moved and the reader unchanged).
`ContentDiscoveryRuleTests` passed from the start, as a guard. `SpellValidationTests.AFileThatCantBeRead_IsAnError`
now locks a file (skipped as root or on Windows) where #184 put a folder in the file's place, since a folder is now
searched.

The real server started on the shipped content (`Spell content: 7 spells, no problems found.`), `--validate`
returned 0 on it and 4 on a copy with bless moved and misspelled, a cure light copy with id 3, a file without a
version and the old bundle (see the pull request).

## Not this time

No migration of other content types, shared document parser, generated schema,
new content project, live reload, field redesign, defensive mechanics, class
progression changes or new spell behavior.

## What changed

Who owns each rule:

| Rule | Owner |
|---|---|
| Which files a content type's folder holds, in what order, and which places couldn't be looked into | `ContentDiscovery.Find` (`src/EliteMud.Server/ContentDiscovery.cs`) |
| A spell file's version and shape, its fields' JSON types, unknown and repeated fields, id claims across the tree, and every finding | The reader, `ContentLoader.ReadSpells` (`src/EliteMud.Server/ContentLoader.Spells.cs`) |
| The old file of every spell | The reader: one error, never read |
| Content written before effects | The adapters, unchanged |
| An effect's fields, binding, whether a spell can be cast, casting, granting, ticks and saves | As before; none of them knows a file name |

```csharp
internal sealed record ContentFile(string Path, string FullPath);
internal sealed record DiscoveryFailure(string Path, string Reason);
internal sealed record DiscoveredFiles(bool Found, IReadOnlyList<ContentFile> Files, IReadOnlyList<DiscoveryFailure> Failures);

internal static class ContentDiscovery
{
    // "rules/spells": every *.json under it, by path from the content folder ("rules/spells/wards/bless.json"),
    // ordinal; links aren't followed and are failures, as is a folder that can't be listed
    public static DiscoveredFiles Find(string contentRoot, string tree);
}

// The spell reader's entry point, as before; startup and --validate call it through BuildRules
public static SpellFile ReadSpells(string contentRoot);
```

- Content: `content/spells/spells.json` is gone; `content/rules/spells/` has `armor.json`, `bless.json`,
  `burning-hands.json`, `cure-critic.json`, `cure-light.json`, `lightning-bolt.json` and `magic-missile.json`, each the
  bundle's entry with its own formatting and `"version": 1` before `id`.
- Server, `ContentDiscovery.cs`: new. A folder is listed entry by entry; one whose name starts with a dot is skipped
  (the owner's decision, below), and each other entry that is a folder or a `.json` file (any case) is a file found,
  a folder to search, or a failure: a link, or a `.json` name that isn't a regular file (told by `lstat`, without
  opening it). The tree must be inside the content folder (no rooted path, no `..`), and is found one part of its path at a time, so a link or a
  folder that can't be listed on the way is a failure there; a missing tree is `Found: false` with no failure, a file
  in its place a failure.
- Server, `ContentLoader.Spells.cs`: `ReadSpells` reports `spells/spells.json` if it is there (`Old spell file`),
  each discovery failure (`Malformed spell file`), and no spell file as a warning unless the old file says it
  already; then reads each file: bytes, JSON, an object, then `version` (`Version`, through the same `JsonFields`, so
  `Version` written in another case is read and `version` written twice is told once), then #184's `ReadSpell` with
  the path starting at the file (`manaCost`, `effects[0].renewel`). A file whose version isn't 1 is read no further.
  Every file whose fields name one id claims it, read or not; an id claimed twice is an error at each file and none
  counts. A file left out counts as one disabled spell. `LoadSpells` logs `Loaded 7 spell definitions from
  rules/spells`. The envelope's reading (`ReadEntries`) is gone.
- Game, `ContentSource(File)`: a definition's file; its `Path`, the array index, is gone, and `SpellRegistry` tells a
  problem at its path in the file without joining one.
- Application, `SpellFinding.OldSpellFile` (`Old spell file`); a finding's `File` is the spell's file or the
  folder told.
- Tests: `SpellTree` and `SpellContent` (above), `SpellFileTests`, `ContentDiscoveryTests` and
  `ContentDiscoveryRuleTests`; `BuffFixture` writes a `SpellTree`.
- Docs: `content-schema.md` (the spell files, their version, Moving from `spells/spells.json` with bless as the
  example, Checking the spell files), `architecture.md` (who owns discovery and the reader; a new content type is its
  folder and its reader), `roadmap.md`.

## Different on purpose

- `spells/spells.json` is an error and isn't read, even for a spell without a file of its own. Before, it was the
  only spell file. Owner's choice: one migration, no fallback (`TheOldFileAlone_IsOneError_AndNoSpell`,
  `BothLayouts_ReadOnlyTheFiles`).
- A finding names the spell's file and the field in it: `rules/spells/cure-light.json, manaCost (spell 16 'cure
  light')`. Before, `spells/spells.json, spells[4].manaCost`. A duplicate id lists the other files.
- A file that isn't JSON leaves out its own spell only, and counts as one disabled spell. Before, it left out every
  spell and counted none (`AFileThatIsNotJson_IsToldWithItsLine_AndTheRestIsChecked`).
- Each file must say `"version": 1`. Before, the bundle's `version` had to be a whole number and was otherwise
  ignored. A file without it or with another is left out without its other fields being checked.
- A link under `rules/spells`, to a folder or a JSON file, is an error and isn't followed, so nothing outside the
  folder is read and nothing is read twice (`ALink_IsNotFollowed_AndIsTold`).
- A file or folder under `rules/spells` whose name starts with a dot is skipped without a finding. Owner's choice,
  on review: copying content to another drive or unpacking an archive on macOS leaves an AppleDouble file such as
  `._bless.json` beside each file, which would otherwise be an "isn't JSON" error and fail `--validate`; no spell
  file starts with a dot (`HiddenFilesAndFolders_AreSkipped`, `AMacOsDotUnderscoreFile_IsSkipped`).
- A broken spell formula is named at its file and field, `rules/spells/magic-missile.json, mechanics.damageFormula
  (spell 32 'magic missile')`; before, `magic missile.damageFormula` (owner's review, finding 3,
  `ABrokenFormula_IsToldAtItsFileAndField`).
- A `.json` name under `rules/spells` that isn't a regular file, or whose type can't be looked at, is an error at its
  path and is never opened (owner's review, findings 2 and 5, `ANamedPipe_IsAnError_AndDoesntHoldUpTheCheck`). This
  calls the runtime's internal `SystemNative_LStat`; see [architecture](../architecture.md#organize-content-for-builders).
- With no spell file, the warning is at `rules/spells` (`isn't there` or `has no spell file`); before, at
  `spells/spells.json`. It is left out when the old file is there, whose error says where spells go.
- The envelope's checks (`spells` missing, not a list, `description`, `spels`) are gone with the envelope:
  `SpellsThatAreNotAList_AreToldAtSpells` is removed, and `TheFile_IsChecked`, `EachEntry_IsChecked` and the
  envelope half of `TextThatIsNotUnicode_IsAnError_AtIt` became the per-file checks above.

## Owner's review

Four findings on the pull request, each with its regression test written first and seen failing:

1. **Test copies could write into the real content.** `SpellContent.Folder` linked every content folder but `rules`,
   then wrote the old bundle to `spells/spells.json` in the copy, which went through a linked `spells` folder into the
   real file. It links neither `rules` nor `spells` now, and takes the repository to copy from, so the test runs on a
   throwaway one (`SpellFixtureTests.AnOldFileInTheCopy_LeavesTheRealOneAlone`; it failed with the real file
   overwritten).
2. **A named pipe held up startup and `--validate`.** The second Codex review had left it for later; the owner asked
   for regular files only. `ContentDiscovery` now looks at the type of each `.json` entry with `lstat`, which doesn't
   open it, and tells one that isn't a regular file (pipe, socket, device) as a failure at its path, `isn't a regular
   file`, which the spell reader reports as `Malformed spell file`. A failure rather than a silent skip: unlike a
   macOS `._` file, a pipe named `.json` is no accident of copying, so a builder should hear of it, and telling it
   needs no read. .NET gives no file type, so the check calls `SystemNative_LStat` in the runtime's own native
   library, whose mode is the same on every Unix; on Windows every entry is a regular file. A file that becomes a
   pipe between discovery and reading isn't guarded against. Tests: `ContentDiscoveryTests.WhatIsntARegularFile_IsTold_WithoutBeingOpened`
   (a pipe and a socket; both were found as files) and `SpellFileTests.ANamedPipe_IsAnError_AndDoesntHoldUpTheCheck`
   (beside the shipped spells, with a 60-second limit; it hit the limit), skipped where there is no `mkfifo`.
3. **A broken formula didn't say which file.** Startup and `--validate` named it `magic missile.damageFormula`. The
   formula check (`ServerBootstrap.CheckFormulas`) now names a spell's formula as a spell finding is located:
   `rules/spells/wards/divine/favor.json, mechanics.damageFormula (spell 32 'magic missile')`, or
   `..., effects[0].amount (spell 16 'cure light')`. The spells written in code (magic missile, burning hands,
   lightning bolt) name their formula `mechanics.damageFormula`, where it is written, not `damageFormula`; a skill's
   names are unchanged. Test: `SpellFileTests.ABrokenFormula_IsToldAtItsFileAndField`, both kinds, startup and
   `--validate`; eight older tests now expect the file too.
4. **Test readers found files their own way.** `SpellTree.Shipped` and `FormulaCheckerTests` listed every `.json`
   below `rules/spells`, hidden files and linked folders included. Both choose files with `ContentDiscovery.Find` now
   (`SpellFixtureTests.HiddenFilesBesideTheSpells_AreSkippedByTheTestReaders`; it failed on the `._bless.json`).

The owner's second look, through d5762a2, found two more:

5. **The file check failed open.** A failed `lstat` took the entry for a regular file. Now it is a failure at the
   entry's path, `can't be looked at: <the system's reason>`, and the entry isn't read. A runtime without
   `SystemNative_LStat` (`DllNotFoundException`, `EntryPointNotFoundException`) is told the same way, per entry; no
   other exception is caught, since any other would be a bug, not a file that can't be looked at. The look is a
   parameter of an internal `Find` overload, so a test can make it fail
   (`ContentDiscoveryTests.AFileThatCantBeLookedAt_IsTold_AndNotFound`, which passed once the parameter was there:
   it shows the wiring), and the real look is tested on a missing file
   (`TheLook_AtAFileThatIsntThere_SaysWhy`; it failed first, the look saying it was a file). The dependency on the
   runtime's internal entry point, and what to do if .NET changes it, is in
   [architecture](../architecture.md#organize-content-for-builders).
6. **The fixture's exclusion told case apart.** A content folder named `Spells` was linked, and on a file system
   that doesn't tell case apart (this machine's) the old bundle went through it into the real file. `rules` and
   `spells` are excluded in any case now (`SpellFixtureTests.FoldersNamedInAnotherCase_AreNotLinkedEither`, with
   `Spells` and `Rules` in a throwaway repository; it failed with the real bundle overwritten). Where case counts,
   the test still checks neither is linked.

## Left for later

- As in #184, a spell left out when read isn't bound, so its binding mistakes show once the first is fixed: bless
  misspelled and claimed twice tells the duplicate only.
- With no spell file at all, the three spell classes still add a warning each.
- The vision note's [Organizing content for builders](../vision/content-tooling-and-export.md#organizing-content-for-builders)
  still describes one file per spell as an experiment to try.
- Skills, classes, races, progression and the world keep their readers; the next to move brings its folder and a
  reader to `ContentDiscovery` ([#121](https://github.com/xergon85/EliteMUD-CS/issues/121)).
