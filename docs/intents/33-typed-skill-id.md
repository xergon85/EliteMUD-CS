# Skills keep their legacy numbers without requiring an enum member

## Why

Hunt 334 should be a valid skill identity before it has gameplay. Today
SkillType lists only twelve skills and CharacterMapper reads keys through
that enum. Builders need to be able to add planned skills without editing C#.
Separate this refactor so any gameplay or save change is easy to spot.

## Shape

Follow SpellId in EliteMud.Game with `public readonly record struct SkillId(int Value);`.
Replace SkillType throughout game types, skill metadata, handlers, combat,
commands, character proficiency and gain times, persistence and tests.
Follow SpellRegistry and use the loaded definition's Id wherever available.
Where a C# handler must identify a fixed legacy skill before binding, construct
the typed ID at that boundary, e.g. `new SkillId(324)` for Bash. Keep the
existing availability checks. Representing an ID never makes it available.

## Choices

Remove SkillType entirely. Match spells. No named members on SkillId, separate
SkillIds class or exhaustive C# catalog.
CharacterMapper owns the compatibility mapping for historical save names,
independent of loaded content, display names and aliases. Preserve numeric
writes and existing unknown-key handling. Keep intent 31's reset intact.

## Tests

1. `SkillMetadataLoaderTests.ShippedContent_MatchesLegacy` checks the twelve
   names and numbers from [intent 31](31-legacy-skill-ids.md) and
   `spells.h:176–210`, including Track 333.
   `HuntHasAnIdentityWithoutGameplay_AndSetSkillStillSavesTumble` constructs
   Hunt 334 and checks availability and both handler registries.
2. `EverySkill_KeepsItsLegacyNumberAndGainTime_AcrossSqliteSaves` starts with
   all twelve historical names and checks both numeric fields through a second
   SQLite save. `LastRecognizedSkillKeyWinsInEachField` checks opposite key
   orders and preserves unknown, signed and padded keys. `LegacySkillResetTests`
   covers the one-time reset.
3. `HuntHasAnIdentityWithoutGameplay_AndSetSkillStillSavesTumble` grants
   Tumble through the admin command, verifies the exact saved key and value,
   reloads the character and checks that neither handler exists.
   `Defense_UsesDodgeAndParryAtTheirLegacyNumbers` covers its lack of defense.
4. `MissingSkills_AreNotGrantedOrUsed_AndDoNotDisableAvailableCombat` exercises
   missing Kick, Dodge and Second Attack alongside working skills.
   `MovingKickAndDodgeFiles_KeepsSavedPercentagesAndGainTimes_WhenUnavailableAndAfterUse`
   covers restoration. `ExtraAttacks_UseOnlyTheirLegacySkills` checks the
   available swings. Run the suite, startup and `--validate` with shipped files.
5. Search `src` and `tests` for `SkillType`. Inspect `EliteMud.Game/SkillId.cs`
   to verify that constructing an ID needs only its integer.

## What changed

The loader gives each usable definition a typed ID. Handlers bind by legacy
number and use the loaded definition's ID for proficiency and improvement.
Character state, commands and combat use the same type. Availability still
comes from the registry built from the files.

`CharacterMapper` recognizes the exact historical names and derives their
canonical decimal keys from that same mapping. The last recognized entry
wins independently in each field. Unknown entries survive without becoming
practice or gain times. The database and reset migration are unchanged.

## Different on purpose

A builder can identify a planned skill without adding C# or registering gameplay.
Unlike spell saves, unrecognized numeric skill keys stay opaque. For example,
a stored 334 cannot silently grant Hunt.

## Left for later

The ability catalog, slugs, statuses, grant policy and Tumble gameplay.
Recognizing additional save keys requires a separate compatibility decision.
