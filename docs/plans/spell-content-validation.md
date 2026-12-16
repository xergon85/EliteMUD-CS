# A builder can find every rejected spell before moving files

Proposed first content reorganization job, based on `ead75cf`.

## Why start here

A builder copies Bless and forgets to change its ID. Today `ContentLoader.LoadSpells`
assigns by ID, so the last copy wins. A misspelled modifier can instead leave a
spell unavailable with only a log warning from `SpellRegistry`. Neither outcome
gives the builder a reliable check that splitting the file preserved every spell.

Keep the seven spells in `content/spells/spells.json` for this job. Make the current
bundle the baseline for the [new layout](../vision/content-tooling-and-export.md#organizing-content-for-builders).

## Scope

- The reader retains the source path and array index for each spell. Check individual
  entries in a syntactically valid bundle so one wrong JSON type cannot hide siblings.
  Report duplicate properties and unknown fields including nested restrictions,
  mechanics and effects. Respect the existing adapters and field declarations.
- Collect all sources for each ID before registration. Disable every conflicting
  definition. Keep spell binding responsible for effect compatibility. Surface its
  rejection reasons as findings without parsing logs or counting the same error twice.
  Missing or rejected metadata for a class-backed attack must not crash discovery.
- Startup and `--validate` consume the same spell findings. Show the file, indexed
  field path, ID and name where available, and reason. Log a prominent startup
  summary and the verification command. Count errors in the verification result.
  A missing grouped world still reports its own error and permits rules checks.
- Keep casting, save formats, class access and fatal configuration checks unchanged.
  No new spell mechanics, schema generator, world migration or file moves.

## Acceptance checks

Use disposable copies of production content. Compare startup with
`dotnet run --project src/EliteMud.Server -- --validate` for each example.

1. All seven original spells remain playable with no spell errors. A warning-only
   fixture allows verification to pass with otherwise clean content.
2. In separate entries misspell an optional field, repeat a key, give a numeric
   field an object and misspell a stat in the second modifier. Report all four in
   one run, including the last entry. Valid siblings still cast. No partial Bless.
3. Duplicate Bless, then reverse the entries. Both locations are reported and
   neither definition wins. Repeat with Magic Missile to cover class discovery.
4. Save a character who knows the unavailable spell. Repair the content and reload.
   The original proficiency and gain time survive. Check both `cast` and `setspell`.
5. Remove grouped world files from the fixture and repeat a bad spell. Verification
   reports both failures. For malformed JSON report the file and parser location,
   then continue with independent inputs.

## Follow-up

Once these checks are green, try one versioned document per spell under
`content/rules/spells/`. Compare all seven loaded definitions with the bundle,
move a spell into an arbitrary subdirectory, and repeat the duplicate test across
two files. Keep only one authoritative copy of each spell in production.
