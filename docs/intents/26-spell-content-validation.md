# A builder can find every rejected spell in one validation run

## Why

> It was something of a nightmare in MilMo where keywords could be misspelled breaking parts of the game

> A very vocal warning and a way to verify the content, like adding --verify to the parser could do the same job without making it hell to add all the functionality

Before splitting the seven spells into files, give builders a reliable baseline. At
`ead75cf` (#183), copying Bless without changing its ID silently replaces the original.
One wrong JSON type can lose the whole bundle. A spell rejected by the effect binder
can disappear from play while `--validate` still reports success.

## Shape

- Keep `content/spells/spells.json`. Read the envelope and each entry separately.
  Carry the relative file, array index, original field path and, when available, ID
  and name into each finding. Report syntax errors with the parser location.
  Continue checking independent entries and files.
- The reader checks document shape, types, unknown and repeated properties, including
  class restrictions and mechanics. Keep legacy mappings in the existing adapters.
  Effect declarations and binding own effect fields, stat compatibility and defaults.
  Reuse their reasons. Never parse log text or maintain a second list of effect keys.
- Collect ID claims before registration, including readable IDs on otherwise broken
  entries. Report every conflicting location. Neither file order nor entry order
  picks a winner. Isolate missing metadata for handwritten spells before construction.
  Preserve failures for actual programming errors such as duplicate handler registrations.
- Startup and the existing server `--validate` consume the same spell findings.
  At startup log details and a prominent summary of errors, warnings and disabled
  spells with the verification command. Continue with playable spells. Verification
  prints details, counts each error once in the summary and return value, and never
  starts the game. Missing grouped world data remains an error while rules checks run.
- Keep command dispatch, casting, effect execution and character persistence unchanged.
  Adding an effect field through its declaration must require no change to the reader,
  reporter or commands. Extend the existing architecture guard for this boundary.

## Choices

- Use the existing `--validate` command for the requested verification. Warnings alone
  pass. An invalid definition is an error even when startup can safely continue.
  Preserve current treatment of recognized legacy features and supported old formats.
- Disable the entire invalid spell. A misspelled optional field cannot silently
  activate its default. Preserve #178's distinction between knowledge and availability.
- Duplicate IDs: disable every claimant, including the original. Picking the first
  would let a reorder change what a saved spell does.
- Legacy registers spells in C (Magic Missile at `spell_parser.c:998`). The JSON
  diagnostics belong to the port. No changes to spell numbers or gameplay rules.

## Scenarios

Use disposable copies of real content. Run each bad input through the reader,
startup rules and `ServerBootstrap.ValidateContent`. Compare findings by path and
reason. Assert the exact error count against a clean baseline so a different error
cannot satisfy a test. Check the real server command once.

The tests are in `SpellValidationTests`. Each writes a copy of the content folder whose other folders, and the zones
beside it, link to the real ones, and whose spell file is changed. Its `Check` runs that copy through
`ContentLoader.ReadSpells`, `ServerBootstrap.BuildRules` and `StopOnBrokenRules` (which must not throw), startup's
`ReportSpells` and `ValidateContent`, and asserts: the rules' errors are exactly the expected `(path, reason)` pairs;
the reader's findings come first among them, unchanged; `--validate` returns exactly that many errors (plus one for
missing zones where there are none) and prints every finding's line; and startup's last log line is the summary, at
Error with that error count and the `--validate` command, at Warning for warnings alone, or Information when clean.

1. **Baseline.** All seven original spells still bind. Supported legacy spell
   formats retain their behavior and diagnostic paths. A known warning alone
   leaves verification at zero. Existing broken-formula tests still stop startup.
   - Tests: `TheContent_HasNoSpellFinding_AndEverySpellBinds` (no finding; spells 1, 3, 5, 15, 16, 30 and 32 cast;
     nothing disabled), `AKnownWarning_Alone_PassesVerification` (cure light without `minimumPosition`: one warning
     at `spells[4].minimumPosition`, `has no valid minimumPosition (''); using Standing.`, and `--validate` returns 0),
     `OldFormats_StillBind_AndKeepTheirDiagnostics` (armor by its old formulas, bless by its class numbers and cure
     light by a `healingFormula`: no finding, seven spells; armor with a `healingFormula` too is the error at
     `spells[0].mechanics.durationFormula`, in its old words), `FormulaConstraintTests` and
     `BuffContentTests.StartupAndValidate_TellAnErrorFromABrokenFormula`, unchanged and passing.
2. **One run, several mistakes.** In different entries give manaCost an object,
   repeat a JSON key in raw text, misspell a class restriction field and write
   `saving_magci` in Bless's second modifier in the last entry. Report all four
   with indexed paths. Valid siblings still cast. Bless gives neither bonus.
   - Tests: `FourMistakes_AreAllFound_AndTheirSiblingsStillCast` (bless moved last; exactly
     `spells[1].school` written twice, `spells[3].manaCost` `is an object; it takes a whole number`,
     `spells[4].classRestrictions[0].minLevle` `isn't a field of a class restriction` and
     `spells[6].effects[0].modifiers[1].stat` `... is 'saving_magci', which is no stat`; 4 disabled; armor, cure
     critic and magic missile cast; `cast 'bless'` is the unknown spell's words, and hitroll and saving magic from
     affects are 0).
3. **A typo that looks valid.** In an otherwise valid copy of Bless replace
   `renewal` with `renewel`. Require an unknown-property error at
   `spells[i].effects[0].renewel`. Omitting renewal entirely still selects average.
   Try an unknown property at the spell and mechanics levels too.
   - Tests: `AMisspelledRenewal_IsAnError_AtTheMisspelling` (`spells[7].effects[0].renewel`, `effects[0]
     (apply_affect) has 'renewel', which apply_affect doesn't take`; 990 can't be cast),
     `RenewalLeftOut_IsAverage` (no finding; 2 hours left and a recast make 4),
     `AnUnknownField_OfASpellOrItsMechanics_IsAnError` (`spells[7].manaCots`, `isn't a field of a spell`;
     `spells[7].mechanics.nte`, `isn't a field of mechanics`).
4. **Conflicting IDs.** Duplicate Bless (3), reverse the entries, then try a
   duplicate with a malformed non-ID field. Both locations appear and neither
   definition wins. Repeat with Magic Missile (32). Also remove its metadata.
   Startup stays up and unrelated spells work, without a constructor exception.
   - Tests: `TwoBlesses_AreBothOut_AndBothTold` (a copy after bless, before it, and after it with `"manaCost": "8"`:
     each `.id` is `is 3, as at spells[n]; no spell with this id counts until only one has it`, at both places,
     plus the copy's `manaCost` when broken; neither 3 is cast nor defined, the other six cast),
     `MagicMissile_TwiceOrMissing_StaysOut_WithoutAConstructorException` (two 32s: both `.id` errors; none: no
     error; either way one warning, `MagicMissileSpell is written for it in code, and the content has no definition
     of it to use`, 32 isn't cast, and armor is).
5. **What survives.** Teach a valid copy at 80%, save its gain time, then break
   its stat and restart. Neither cast nor setspell can use it. Save again, repair
   the definition and reload. The same ID, proficiency and gain time return and
   the spell works. Existing unavailable-spell display behavior stays intact.
   - Tests: `ASpellBrokenAndRepaired_ComesBackAsItWas` (990 at 80% with a gain time, saved; with `hitrol` it is the
     error at `spells[7].effects[0].modifiers[0].stat`, `cast` gives the unknown spell's words, `setspell` `Unknown
     spell: test blessing`, and `spells` still lists it; saved again and loaded with the repaired file: 80%, the same
     gain time, and a cast gives the affect). `CastCommandTests.ASpellNumberedBelow1InTheContent_IsLeftOut_AndNeverKnown`
     and `MissingArmorTests` pass.
6. **Independent checks.** With grouped zones absent and a bad spell, verification
   reports both errors. With a malformed bundle, report the file and parser
   location. With a wrong-shaped spells collection, report its path. In both
   cases continue checking independent inputs and avoid cascades of constructor errors.
   - Tests: `NoZones_AndABadSpell_AreBothTold` (`--validate` returns 2: `No world content` and the spell's
     `Malformed spell` line), `AFileThatIsNotJson_IsToldWithItsLine_AndTheRestIsChecked` (a trailing comma: one error
     at the file, `isn't JSON at line 4, column 16: The JSON object contains a trailing comma ...`; the three spell
     classes are warnings, not exceptions; the world's findings are still printed),
     `SpellsThatAreNotAList_AreToldAtSpells` (`spells`, `is an object; it takes a list of spells`),
     `NoZones_NoSkills_AndABadSpell_AreAllTold` (no world, no `skills/skills.json` and cure light's `manaCost` an
     object: `--validate` returns 3, the skills as one `Broken rules content` line instead of the first skill class's
     exception).

Every level the reader reads, through startup and `--validate`, each with exactly its one error:
`TheFile_IsChecked` (a list for the file, no `spells`, `spells` null, `version` as text, `description` a number,
an unknown `spels`, `spells` written twice), `EachValue_IsChecked` (on a copy of bless, each field of a spell, of a
class restriction and of `mechanics` given a value of the wrong type, plus an entry of `classRestrictions` that
isn't an object, a restriction's unknown `level`, and `effects` as an object or text; the copy is out and the seven
cast), `EachEntry_IsChecked` (an entry that isn't an object, one without `id`, one with `name` twice),
`AFieldInAnotherCase_IsToldAsWritten` (`ManaCost`, `mechanics.DamageFormula`, a restriction's `MaxProficiency`,
and `ManaCost` beside `manaCost`: one error each, at the field as written),
`AClassRestrictedTwice_IsAnError_AndTheSpellIsOut` (a second `cleric` restriction on bless is an error at
`spells[1].classRestrictions[3].class`; bless is out, six cast) and
`AClassRestrictedTwice_InAnotherCase_IsAClassThatDoesNotExist` (classes are looked up as written, so `Cleric` is no
repeat; the existing class check refuses it, one error),
`TextThatIsNotUnicode_IsAnError_AtIt` (an escaped lone surrogate as a name, a field's name, inside an effect, or
the envelope's description), `ABrokenEntry_StillClaimsItsId` (such an entry with id 3, or with `id` and `Id` both 3, leaves bless out too),
`AFileThatCantBeRead_IsAnError` (a folder in the file's place; bytes that aren't UTF-8) and
`AnUnreadableId_IsNoId_InTheFinding` (a finding never makes up an id or a name) and
`TheReport_StaysOneLineEach_AndShort` (a tab or line break in a name is escaped in the report; a duplicate names at
most three other places, `and 2 more`).

From the owner's review, each seen failing first:
`ATargetTypeThatIsNone_IsAnError_AtIt` (`SingleEnmey`, `999`, `""` on magic missile, written in code, and
`SingleEnmey`, `2` on cure light, made of effects: one error at `spells[i].targetType`, the spell out, six cast),
`ASpellWithATargetTypeThatIsNone_CantBeCast_AndThePlayerStays` (`cast 32` and `cast 'magic missile'` give the
unknown spell's words, the player stays, and armor still casts; before, the cast threw in `Enum.Parse` and the player
saw nothing), `AnOldHeal_OnASpellWrittenInCode_IsToldAtTheHealingFormula` (`spells[6].mechanics.healingFormula`, not
`spells[6].effects`, which the file doesn't have), `AnOldFormula_IsToldWhereItIsWritten` (a broken
`mechanics.durationFormula` or `armorClassBonusFormula` on armor written the old way, and `healingFormula` on cure
light: `--validate`'s formula line names `armor.mechanics.durationFormula`),
`AClassRestriction_WithoutAClass_IsAnError` (missing, null, `""` or blank: one error at
`spells[1].classRestrictions[1].class`, bless out), `TheRegistry_TellsByFindingsOnly` (the registry takes no logger)
and `NoZones_NoSkills_AndABadSpell_AreAllTold`. From the eighth Codex review, also seen failing first:
`EmptyEffects_OnASpellWrittenInCode_IsAnError` (`"effects": []` on magic missile is still an error at
`spells[6].effects`) and `ADuplicateId_IsToldAsWritten` (a copy of bless with `Id` is told at `spells[7].Id`); from
the ninth, `PathsInAnotherCase_AreToldAsWritten_AllTheWayDown` (`Spells`, `Effects`, `MinimumPosition`,
`ClassRestrictions` and `Class`: every path as written, `Spells[1].Effects[0].modifiers[0].stat`).

From the owner's final review, each seen failing first: `ASpellWrittenInCode_TakesOnlyItsTarget` (burning hands,
lightning bolt and magic missile, each with `targetType` missing, `null`, `Self`, `SingleAlly`, `AreaEnemy`,
`AreaAlly` or `Room`: one error at `spells[i].targetType`, such as `is null; LightningBoltSpell is written for
SingleEnemy`, the spell out, six cast, one disabled, through the reader, startup's `ReportSpells` and
`ValidateContent` with the exact count), `ASpellsTarget_IsToldAsWritten_AndReadWithoutRegardToCase` (`TargetType`
told as written; `singleenemy` is SingleEnemy), `ASpellWithTheWrongTarget_CantBeGrantedOrCast` (magic missile written
`Self`: `cast` by number and by name, at the guard or none, gives the unknown spell's words, `setspell` `Unknown
spell: magic missile`; mana, wait and proficiency unchanged, no fight, the player stays; before, it spent mana and
helped the caster) and `WrittenSpellRuleTests.EachWrittenSpell_DeclaresItsTarget`.
`WrittenSpellRuleTests.TheSharedCode_NamesNoWrittenSpell` (the reader, `SpellCasting` and `CastCommand` name no
written spell class or number) passed from the start, as a guard. The SingleEnemy spells' own tests are unchanged.
From the tenth Codex review: `WhatBindingFinds_IsToldAsWritten` (on cure light, `TargetType` effects can't be used at,
and `Effects` with two: told at `spells[4].TargetType` and `spells[4].Effects`). The real
server command was run once on a broken copy (see the pull request).

## Not this time

File moves, recursive discovery, generated schemas, new CLI flags, class access
redesign, damage migration, world loader parity, or changing fatal formula and
class/race/progression checks. Keep the existing spell file as the migration baseline.

## What changed

Who owns each rule:

| Rule | Owner |
|---|---|
| Document shape, JSON types, unknown and repeated fields of the file, of each spell, of its class restrictions and of its mechanics | The reader, `ContentLoader.ReadSpells` (`src/EliteMud.Server/ContentLoader.Spells.cs`) |
| Version 1 heals and buffs, and their conflicts with `effects` | The adapters, `AdaptHealingFormula` and `ContentLoader.OldBuffs.cs`, unchanged but for where they say their parts are: the `mechanics` field each came from |
| An effect's fields, stats and defaults, unknown and repeated fields inside an effect | The kind's declaration and `FieldReader`, through `EffectCatalog.Bind` |
| Duplicate ids | The reader, before anything is registered |
| Whether a read spell can be cast | `SpellRegistry`, by `EffectSpell.TryBind` or a written class |
| The target a spell written in code takes | The spell, `IWrittenSpell.Target`, checked by `SpellRegistry` against the definition before the class is made; the reader only records whether `targetType` was left out (`SpellMetadata.TargetTypeLeftOut`) and each field's name as written (`FieldNames`, `WrittenAs`) |
| How findings are told | `SpellFinding` and `ContentValidationReport`; startup's `ServerBootstrap.ReportSpells`, `--validate`'s `ValidateContent` |

- Game, `SpellMetadata.cs`: `ContentProblem(Path, Message)`, a problem at its path inside a definition, replaces the
  strings of `SpellMetadata.ContentProblems`, `EffectBinding.Problems` and `FieldReader.Problems`. The message is the
  same text as before; the path is where the builder wrote it. For a field a kind doesn't take, or one written
  twice, that is the field (`effects[0].renewel`), while the message still names the object, as it did.
  `ContentSource(File, Path)` on `SpellMetadata.Source` says where an entry was read. `ContentProblem.Written(value)`
  is the one wording of a JSON value of the wrong type (`an object`, `a list`, `text`, or the value), which
  `FieldReader.Malformed` and the reader share.
- Server, `ContentLoader.Spells.cs`: `ReadSpells(contentRoot)` returns a `SpellFile` (the usable spells, every
  finding, how many entries are left out) and logs nothing; `LoadSpells(contentRoot, log)` logs it, for tests and
  tools. The reader uses `JsonDocument`, so a syntax error has its line and column, and reads every entry on its own
  through a small `JsonFields`: each field by name, once (case is ignored, as before, and a path is spelled as the
  field is written: `spells[2].ManaCost`), with its JSON type checked;
  then `Unknown()` tells each field nothing read. Effects are kept as written (`ReadEffects`, moved here unchanged)
  for their kinds; the reader names no effect field. An entry with any error is left out. Every readable id is a
  claim, broken entries included; an id with two or more claims is an error at each, listing the others, and none of
  them is kept. A file that can't be read is an error at the file; only one that isn't there is the old warning.
  The file is parsed from its bytes, so UTF-8 that isn't valid isn't read as a replacement character. Text no string
  can hold (bytes that aren't UTF-8, or an escaped lone surrogate, `"\uD800"`), as a value or a field's name, is an
  error at it and the rest of the object is still checked; inside effects it is found before their kinds read them.
  An entry claims its id whatever else is wrong with it, as long as every field named id gives the same number.
  A finding names the id and name only as written: one that can't be read is left out, not made 0 or blank.
  `targetType` must name a target (names only, as for `minimumPosition`), and a class restriction must name its class.
- Application, `Spells/SpellFinding.cs`: a finding's severity, category, file, path, id, name and message, its
  `Location` (`spells/spells.json, spells[1].effects[0].renewel (spell 3 'bless')`) and `ToContentFinding()`, so
  `--validate` prints, sorts, summarizes and counts it with the world's findings.
- A spell class declares its target, `static abstract SpellTargetType Target`, beside its `Number`: burning hands,
  lightning bolt and magic missile `SingleEnemy`. Before the class is made, the registry checks it against the
  definition: `targetType` missing, `null` or another target is a `Spell can't be cast` error at `targetType` as
  written, and the spell is left out. Effect spells keep their rules, and a missing `targetType` there is still
  `Self`. Legacy agrees: all three are `TAR_CHAR_ROOM | TAR_FIGHT_VICT`, offensive (spell_parser.c:998, 1010, 1016).
- `SpellRegistry` tells a spell it refuses only as a `SpellFinding` per problem (`Findings`, `Refused`): it takes no
  logger, so startup logs each problem once (`ReportSpells`) and every other caller, such as the tests' `TestGame`,
  reads the findings. An adapted effect on a spell written in code is told at the field it came from
  (`spells[6].mechanics.healingFormula`). A spell class is now an `IWrittenSpell` with a static `Number`: the registry
  reads it before making the class, and a class without a usable definition is a warning and isn't made. Two classes
  for one number still throw, before either is made, as does a spell class that isn't an `IWrittenSpell`.

```csharp
public interface IWrittenSpell : ISpellHandler
{
    static abstract SpellId Number { get; }
}

// SpellRegistry.DiscoverSpells
var number = Number(type);
if (!numbers.TryAdd(number, type))
{
    throw new InvalidOperationException(
        $"Duplicate spell registration for spell {number.Value}: {numbers[number].Name} and {type.Name}");
}

if (!metadataRegistry.HasSpell(number))
{
    // a warning finding, and the class isn't made
    continue;
}
```

- `ServerBootstrap`: `LoadedRules` carries the `SpellFile`, `SpellFindings` (the file's, then the registry's, once
  each) and `DisabledSpells`. Startup calls `ReportSpells` before `StopOnBrokenRules`: every spell finding, the
  file's and the registry's, one line each at its severity, then the summary, at Error when there are errors:
  `*** Spell content: 4 error(s), 2 warning(s), 4 spell(s) disabled. The game starts with the 3 it can use. For
  every detail run: dotnet run --project src/EliteMud.Server -- --validate ***`. `ValidateContent` no longer stops
  when there is no grouped world: that is an error finding (`No world content`) and the rules are still checked.
  `BuildRules` takes a `skillsFailed` handler, which only `ValidateContent` passes: a skill class that finds no
  metadata is then one `Broken rules content` error and `LoadedRules.SkillRegistry` is null; startup still stops.
  Spell findings are printed and summarized with the world's and counted in the exit code.
- `EffectRuleTests`: the types that must know no kind of effect now include `SpellRegistry`, `SpellFinding`,
  `ContentValidationReport`, `SpellsCommand` and `SetSpellCommandHandler`; the sources that may name no kind or field
  include those, `ServerBootstrap.cs`, and the reader's effect methods and `JsonFields`. A new effect field is its
  declaration alone.
- `docs/content-schema.md`: Checking the spell file. `docs/architecture.md` says the spell file follows the policy,
  and who owns which rule. The plan this job came from is retired; its follow-up, one file per spell, is in
  [the content tooling vision](../vision/content-tooling-and-export.md#organizing-content-for-builders).

## Different on purpose

- Two entries with one id: neither counts, and both are errors. Before, the last one won without a word.
- A value of the wrong JSON type, or `null` for a number, leaves out its entry with an error. Before, the whole file
  failed to load: no spell at all, and the first spell class then stopped startup with its constructor's exception.
- A field the file, a spell, a class restriction or `mechanics` doesn't take, or one written twice, is an error that
  leaves the entry out. Before, it was ignored, and of two copies the last counted. So is a class restricted twice
  in one spell (`is 'cleric', already restricted at classRestrictions[0]`), matched as written, as classes are
  looked up; before, the last restriction counted.
- A spell the effect binder refuses is an error in `--validate`'s summary and exit code. Before, `--validate` only
  printed the warning and passed.
- An entry without `id` is an error (`has no id`); before, it was id 0, left out with a warning. An id below 1 is
  still a warning.
- A spell class whose spell isn't defined, or isn't usable, is a warning and the game starts. Before, its constructor
  threw and the server didn't start.
- `--validate` without grouped zones reports that as an error and checks the rules too. Before, it stopped there,
  returning 1. Without skill metadata as well, it tells that as one error and goes on.
- A `targetType` that names no target (`SingleEnmey`, or `"999"`, which `Enum.Parse` would take) leaves the spell out
  with an error. Before, it passed, and casting the spell threw.
- The damage spells written in code (burning hands, lightning bolt, magic missile) now need `"targetType":
  "SingleEnemy"`, written out; anything else, or none, leaves the spell out with an error. Before, any target was
  accepted: with `Self`, magic missile spent mana, could improve, and said it worked, and did no damage.
- A class restriction without a class (missing, null, empty or blank) leaves the spell out with an error. Before, it
  was dropped without a word.
- Content written before effects is told at its `mechanics` field: findings at `spells[6].mechanics.healingFormula`,
  formula checks as `armor.mechanics.durationFormula`. Before, `spells[6].effects` and `armor.durationFormula`.
  `BuffContentTests` and `MeadowMendTests` expect the new names.
- The registry's own warning (`Spell 3 'bless' can't be cast: ...`) is gone, and so is its warning for a spell
  written in code without a definition: each is a finding, logged once at startup with its place. The tests that
  read those warnings read the registry's findings (`SpellRegistryFindings.Refusals`).
- The loader's log lines name the file and path: `spells/spells.json, spells[7].id (spell 0 'nought'): is 0; spells
  are numbered from 1. Left out.` and `... spells[0].minimumPosition (spell 1 'test spell'): has no valid
  minimumPosition ('Figthing'); using Standing.` `CastCommandTests` and `SpellMetadataLoaderTests` expect the new
  words; their behaviour is unchanged.
- `EffectBinding.Problems` and `SpellMetadata.ContentProblems` are `ContentProblem`s: `EffectCatalogTests`,
  `EffectFieldsTests` and `MeadowMendTests` compare the records (with paths) or their messages.
- An empty `spells` list is no finding of its own (the spell classes' warnings say what is missing); before, it was
  the warning `Spells file is empty or invalid`.

## Left for later

- Several independent mistakes in one spell can need several --validate runs, because an earlier rejection stops
  later binding checks.
- What the adapters for content written before effects find is told at `mechanics.<field>` as the adapter names it,
  even if the file writes `Mechanics` or `HealingFormula`: their paths are fixed strings, and carrying the written
  names through them would change the adapters for old content only (found by the tenth Codex review).
- A misspelled `minimumPosition` value (`Figthing`) is still a warning that selects `Standing`, as before. By the
  rule that a mistake never selects a default it could be an error; that is the owner's call.
- No `did you mean` for an unknown spell field, as item bonuses have.
- When the spell file can't be read at all, the three spell classes each add their warning.
- Skills, classes, races and the world are read as before; the same reader could serve them. A content folder
  without `skills/skills.json` still stops startup at the first skill class; `--validate` tells it as one error.
