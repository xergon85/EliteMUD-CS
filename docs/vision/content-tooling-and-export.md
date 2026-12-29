# Content Tooling and Legacy Export

_Status: idea · Added: Oct 11, 2026_

## The idea

Build tools to manage world content (zones, rooms, mobs, objects) instead of fixing legacy data by hand. Later, make
content created with those tools usable on the **live server**, which still runs the original C code.

The export is **targeted, not a full data dump**: for example, a zone made in a zone builder can be exported as legacy
files and added to the live game.

## Why

The legacy import work (see `docs/reports/legacy-import-audit-2026-10-10.md`) showed how much in the world data is
silently broken or ambiguous:
- old copies of zones
- files the original never loaded
- duplicate ids
- typos that drop mobs and rooms
- keys and portals that nothing creates

Tools that check content as it's made would stop this from happening again, and a builder would let us create new
content for both the rewrite and the live game.

## Shape

One validated content model in the middle, with adapters on either side:

```
legacy files ──> importer ──> content model (JSON) ──> exporter ──> legacy files for live
                                     │
                       validation, reports, builder tools
```

This matches the "prefer adapters instead of in-place format changes" rule in `AGENTS.md`.

## Tools to build on the content model

- **Reference checker and reachability report:** no broken references; warn about unreachable rooms and items nothing
  creates. Planned already (see the audit's suggested order).
- **Content validation:** reuse the server's `--validate` checks in CI and before publishing.
- **Generated reports:** replace hand-written audits and object lists.
- **Zone builder:** OLC in-game (on the roadmap) or a small web tool, working on the validated model so it can't produce
  broken content.

## Editing and publishing rules

The [local web editor](https://github.com/xergon85/EliteMUD-CS/issues/28) and
[rules reload](https://github.com/xergon85/EliteMUD-CS/issues/35) share these
design decisions. Publishing is planned work. Today the server loads rules at startup.

- Use the same C# model and content checks in the editor, server and CI.
  Generated schemas can document the model. Maintain validation in one place.
  Show the file, field path and likely intended ID for broken references.
  Distinguish invalid references from valid entries that nothing uses.
- Edit training on the [class definition](../plans/class-training.md). The editor can show the same data by ability
  or as a grid. Chart XP thresholds and allow regeneration from legacy rows.
  Preview formulas using their declared inputs and permitted helpers.
- Publish classes, races, XP curves, level-up profiles, progression rules,
  skills, spells and accepted findings together. Build and validate the entire
  replacement snapshot before swapping it in. On failure keep the current
  snapshot and report errors. Log reloads and announce them to online immortals.
- Before removing or renaming an ID, check online and saved characters. Report
  affected characters and require an explicit logged migration for a rename.
  Preserve earned gains. A learned skill lost from a class stays known but stops
  improving. Apply new curves at the next gain and new formulas at the next level.

World changes still require a restart. [Live world reload](https://github.com/xergon85/EliteMUD-CS/issues/30)
has separate questions about rooms, mobs and objects already in use.

## Organizing content for builders

**Agreed direction, 16 December 2026.** Separate game rules in `content/rules/`
from places and their inhabitants in `content/world/`. Discover definitions
recursively under each content type's root. Builders can add arbitrary subdirectories.
Names and nesting carry no gameplay meaning. Moving a file within its root must
preserve references and saved state.

For example, `rules/spells/armor.json` and `rules/spells/wards/armor.json` are
alternative homes for the same spell. If both declare ID 1, report both paths.
Keep schemas and import staging outside the directories scanned for definitions.

**Spell documents.** Use one flat JSON object per file under `content/rules/spells/`.
Keep the numeric ID. Class access is in the [class files](../plans/class-training.md#spell-and-skill-learning-data),
not in spells. Renaming a file must preserve learned spells and active affects. A generated schema can offer the
defensive stats that [the effect accepts](content-driven-spells.md#pick-up-here).

**Provisional versioning.** Try a required integer `version` beside `id`. Start at
1 for the individual document format. The existing bundle's version 2 describes
a different document. Change the version when an older document needs different
interpretation. Moving a file or tuning a spell leaves its version alone.

**Migration proposal after [#184](https://github.com/xergon85/EliteMUD-CS/pull/184).**
Split the seven spells once and compare their loaded definitions with the original
bundle, excluding source locations. Retire bundle loading if no deployment needs
it. Report a remaining `spells/spells.json` with migration instructions. Never
merge it or fall back to it. Preserve support for older spell fields independently
of this choice.

Keep the actual location through binding, for example
`rules/spells/wards/bless.json, effects[0].renewal`. Collect ID claims across the
whole input before registration, including a readable ID on an otherwise invalid
spell. Try a copy in a nested directory and report both paths for a repeated ID.

For world content, compare a directory per zone with its reset commands, rooms,
mobs and objects against the CLI's existing grouped files. Check a mob used by
two zones and an object absent from resets. Each definition needs one home and
references by ID wherever it is used. Stage imports separately so a new import
cannot overwrite builder edits.

## Per-zone export to the legacy format

What exporting one zone needs:
- **File writers** for `N.wld`, `N.mob`, `N.obj`, `N.zon` and optionally `N.shp`, plus the line to add to each folder's
  `index`. Legacy conventions: Latin-1 encoding, `~`-terminated strings, letter or number bit flags, C struct limits.
- **A reference check:** every room, mob, object and key the zone uses exists inside the zone or on the live server.
- **A number check:** room, mob, object and zone numbers must not clash with the live server. The zone's room range has
  to fit the legacy rule: a zone covers the rooms after the previous zone's top room, up to its own top room.
- **A strict boundary:** content using features the old engine lacks (Lua formulas, the new class and race data, new
  reset types) refuses to export instead of silently losing them.
- **A format test:** export a zone, import it again, and check the data is unchanged. This proves the writers produce
  files the legacy parser reads correctly.

Because exported zones are new content, the importer doesn't need to be byte-for-byte lossless for this.

## Open questions

- **The live baseline:** we need the live server's current world files (or at least its list of used numbers). Our
  source snapshot is older: New Thalos isn't in its index, and clans have been renamed since.
- **Builder:** in-game OLC, a web tool, or both?
- **Delivering exports:** how would an exported zone reach the live server, and who installs it there?
