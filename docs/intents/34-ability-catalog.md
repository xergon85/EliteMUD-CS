# Builders can reference abilities independently of playability

## Why

Ranger starts with Hunt 75 in legacy (act.wizard.c:2201). Hunt is skill 334,
distinct from Track 333. A builder needs to reference Hunt while its gameplay
is still missing. A typo such as `hnut` should fail validation. A valid
reference must never grant the ability by itself.

## Shape

Build on #192 (intent 33). Update docs/plans/spell-jobs.md to show the
split after these 21 files. The remaining 178 belong to complete-ability-catalog.

- The existing spell and skill files are the catalog. Use test fixtures for
  Hunt and Cure Blind until complete-ability-catalog adds them to content.
- Keep version 1. Require id, slug, name and status. Update all 9 existing
  spells and 12 skills together. Report missing fields by file and field.
- Resolve stable slugs within each kind to typed IDs (SpellId and SkillId).
  Keep numeric IDs for gameplay and saves. Expose reverse lookup for the
  later class importer. File paths and display names never supply slugs.
- Read identities once. Reject duplicate IDs or slugs across statuses within
  a kind, identifying both files. Build playable lookups from valid active
  entries only. Keep spell and skill mechanics in their existing loaders.
- Planned entries carry identity only. Active and disabled entries require
  the same full validation, including mechanics and an executable implementation.
  Only active entries participate in play. Missing fields never imply planned.
- Count Second, Third and Fourth Attack and Dual Wield as implemented by
  CombatRound (intent 32, fight.c:1673–1676). Preserve its rolls and equipment
  checks. Do not require separate handlers or start executing unused formulas.
- Keep historical save keys in the existing persistence mapping. Builder
  slugs must not change command aliases or become a dependency of save loading.

## Choices

An architecture test should prove a new planned ID resolves from content
without changing command registration, handlers, persistence or game types.

Planned files accept exactly `version`, `id`, `slug`, `name` and `status`.
Reject extra fields, including descriptive metadata. The 21 files leave
20 active entries and one planned skill, Tumble.

Change version 1 in place. The game is pre-release with no running deployment.
Older files must be updated. No compatibility reader or inferred defaults.

Validate disabled abilities just like active ones so builders can re-enable
them by changing only status. Disabling cannot hide broken mechanics.

Tumble 338 becomes planned. Legacy uses it in fight.c:1541–1543.
Intents 31 and 32 preserved admin grants and saves without combat. End new
grants and preserve stored proficiency. This keeps active reserved for
implemented abilities without adding a grant-only exception or porting combat.

During development, seeing retained proficiency helps us check unavailable
abilities. In both `skills` and `spells`, append a red `*` directly to each
planned or disabled name with positive proficiency. Names already use bright
red (#r), so use standard red (#R) for the star and restore the surrounding
formatting. Count the star as one visible column. Keep this display choice
out of stored names and revisit it before release.

## Tests

1. `AbilityCatalogRuleTests.AnIdentityAddedOnlyInContentCanMoveAndChangeItsDisplayNameWithoutGrantingPractice`
   loads Hunt 334 alongside the 21 shipped files. It resolves the slug both
   ways, refuses `hnut`, moves and renames Hunt, and compares command
   registration with the original content. Hunt has no handler and an
   opaque saved key for 334 stays opaque after saving.
2. `AbilityCatalogTests.DuplicateIdentityLeavesNeitherClaimAvailable` copies
   only an ID or slug and reverses the order of the files. It checks startup,
   `--validate`, and the availability of the original and a sibling.
3. `AbilityCatalogTests.CureBlindCanKeepItsNumberWithoutTakingTheCurePrefix`
   checks lookup. `AddingPlannedCureBlindPreservesEveryShippedCast` casts all
   nine spells and checks that planned Cure Blind cannot be selected by ID,
   full name, prefix or admin grant. The prefix `cure` casts Cure Critic.
4. `AbilityCatalogTests.ActivatedIdentityNeedsMechanics` changes the status
   before adding the mechanics for Kick, then rebuilds the registry and
   finds the original ID and slug with its handler.
   `ExistingVersionOneFilesRequireEveryIdentityField` checks missing slug and
   status. The existing skill command tests exercise Kick through the router.
5. `SkillAvailabilityTests.DisabledAbilitiesStayInTheSaveAndResumePlayAfterRestart`
   loads, saves and reloads a character with Second Attack, Dodge, Kick and
   Armor. Second Attack changes the number of swings with fixed dice.
   The player retains spell and skill proficiency and gain times. Disabled
   casting, grants, Kick and Dodge stay unavailable while Bless casts.
   Both practice lists show the marker in standard red and occupy the same
   columns as the plain rendering. The lists still omit zero proficiency.
   `SavesPreservePlannedTumble_AndSetSkillCannotGrantIt` checks Tumble at 75%
   before and after a save, along with grant help and the rejection message.
6. `AbilityCatalogTests.DisabledFormulasGetTheSameValidationAsActiveFormulas`
   compares startup and `--validate` for the same broken Dodge formula with
   both statuses. Fixing the formula clears validation while Dodge stays
   unavailable. Restoring active status restores its handler.
7. `AbilityCatalogTests.PlannedFilesRejectFieldsBeyondTheirIdentity` rejects
   description and mechanics on planned Hunt. Removing the extra field
   succeeds. `StatusMustBeAnExplicitName` rejects unknown, blank and numeric
   status values at their field.

## What changed

Both file readers use the shared identity checks and collect claims before
building the catalogs. The available skills and spells come from their
validated implementations. Disabled entries go through the same checks as
active entries, including the validation runs for their formulas. CombatRound
exposes the four skills it already implements from the same attack table it
uses for rolls. It still checks the held item for Dual Wield.

Loading identities adds builder lookups by exact slug and by typed ID.
Moving or renaming a file preserves both. The persistence mapping continues
to own historical keys. Twenty shipped entries are active, and Tumble is
planned.

## Different on purpose

Tumble 338 is unused in combat in the port. The surviving legacy C code uses
it to reduce damage and improve proficiency (`fight.c:1541–1543`). This change
ends new admin grants and keeps existing proficiency. During development,
both practice lists place a standard-red `*` after learned planned or disabled
abilities.

## Left for later

Add the remaining 178 legacy identities in `complete-ability-catalog` before
migrating class files. Training, starting grants, Tumble gameplay, skill
composition and hot reload stay on the plan. Revisit the practice marker
before release.
