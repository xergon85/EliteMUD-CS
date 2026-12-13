# A character remembers a spell by number even when its definition is missing

## Why

> "it shouldnt be an enum really" (about `SpellType`)

> "we also talked about skill ids being stored as enums"

A new spell needs a new enum member, a class and an entry in `spells.json`, and the number is written in two places (the enum
and the json `id`). This is the first step of spells as data (#31): which spells exist should come from the content.

## Shape

Today a character can have spell 999 at 80%, save it, and reload with zero proficiency in memory. The row still
holds the number. CharacterMapper.ReadSpell recognizes only SpellType members. The test number is illustrative.

Separate three questions. Can we identify a spell by this number? Does content define it? Can the engine run it?
This job answers the first. A spell number can survive a missing definition. Remembering it grants no ability to cast it.

- In Game, introduce `public readonly record struct SpellId(int Value);`. It knows nothing about content or registries.
  At input boundaries accept positive Int32 spell numbers in canonical decimal form, including 999 in the spell field.
  Do not mint IDs for malformed keys. Keep unknown text as before.
- Use SpellId for proficiency and last gain time on characters, the ICombatant contract, mob implementations,
  handler identity and spell lookups. Keep persisted numbers and JSON content unchanged. Convert at the boundaries.
- Keep the seven handlers and their existing numeric bindings for now. No new master list of spell IDs.
  Keep a small, explicit compatibility mapping for old saved enum names, including CureSeriousWounds → 15.
  Keep this mapping at the save boundary. Renaming a spell in content must not change its identity.
- Preserve the existing checks in the casting path. The next catalog job owns which definitions are playable,
  builder diagnostics and filtering unsupported entries out of setspell. No new spell becomes playable in this job.

## Choices

- **Store the number independently of the definition.** A dictionary keyed by a full Spell would couple saved
  knowledge to editable data. The owner agreed to separate identity, definition and availability.
- **Longer-term direction.** The owner wants builders to define ordinary spells through content and reuse
  mechanics. We considered code-only spells and keeping a class plus JSON for each spell. As the owner put it,
  "im starting to wonder about the wisdom of having the json and the class". Composition is a later decision:
  "If we start to add lists and shit everywhere that kind of defeats the purpose. Unless there is a very good
  reason for it." See #31 and #28. Legacy spell numbers are reserved (spells.h:30, 46).
- **Effects are shared by spells, skills and items**, built for spells first. In legacy potions, scrolls, wands and staves cast
  spells (`mag_objectmagic`), kick is damage plus a wait (#71), and sneak gives an affect with only a state (`AFF_SNEAK`,
  act.other.c:252). So an effect knows a source, a target and a level, not "a spell". The owner chose this, after: "we also
  have hide and sneak and stuff i guess". Not: spell effects only, which risks a second set later.
- **The same spell twice in a save stays as it was.** A field holding a spell by its number and by an old name
  (`{"16":80,"CureLightWounds":50}`), or by both old names of 15, loads the last one in the field, and the next save writes
  only `"16":50`. That was so before this change, and only a save edited by hand can hold both. The owner: "Accept the
  existing duplicate-alias behaviour for this job and record it as an owner decision. Keep the persistence follow-up
  parked." The follow-up, rewriting old saves keyed by name and a typed `Character` row, stays parked.
- **Spells first, skills later.** `SpellType` has 106 uses in 30 files, `SkillType` 220 in 49. #11 already found both together
  too big to review. `SkillId`, and the typed `Character` row, stay parked.

## Scenarios

1. **A missing definition loses no knowledge.** With no definition or enum member for 999, load a row holding
   spell 999 at 80% with a last gain time. Verify both in memory. Save and reload, verify both again and check
   the numeric keys. No placeholder spell appears in the list. Casting 999 fails without spending mana or wait.
   - Tests: `CharacterMapperPersistenceTests.ASpellTheContentDoesntDefine_IsRemembered_AndSavedByItsNumber`,
     `SpellsAndSkillsCommandTests.Spells_ASpellTheContentDoesntDefine_IsNotListed`,
     `CastCommandTests.Cast_ASpellTheContentDoesntDefine_IsUnknown_AndCostsNothing`
   - A key that isn't a number as a save writes it (`0`, `-5`, `+16`, `016`, ` 16`, `16.0`, `2147483648`) is no spell:
     `CharacterMapperPersistenceTests.ASpellKeyThatIsNoNumberAsSaved_IsWarnedAbout_AndKeptAsItWas`
   - A spell in the content numbered 0 or below is left out with a warning, so `setspell` and `cast` can't find it and no
     character can know it: `CastCommandTests.ASpellNumberedBelow1InTheContent_IsLeftOut_AndNeverKnown`
   - A save holding a spell above 100% (`"999":150`, and `"32":150` the same) loads as 100, which the next save writes,
     with a warning that says so: `CharacterMapperPersistenceTests.ASpellSavedAbove100_IsWarnedAbout_AndLoadedAs100`
2. **Identity survives a rename.** Change only the displayed name of spell 16 in test content. The new name
   resolves to the same ID. The character retains proficiency, and casting by number still heals.
   - Tests: `CastCommandTests.Cast_ASpellRenamedInTheContent_IsTheSameSpell` (spell 16 called "mend": `cast 'mend'` and
     `cast 16 caster` both heal as cure light, cost what it costs, and the caster still knows 16 at 100)
3. **Old saves survive.** CureLightWounds and CureSeriousWounds load as 16 and 15 and save by number, including
   gain times. Unknown text such as Fireball is warned about and preserved. Keep the existing damaged JSON tests.
   - Tests: `CharacterMapperPersistenceTests.Load_AnOldSpellName_IsItsNumber_AndIsSavedByIt` (each of the eight old names,
     with its gain time), and, unchanged, `Load_ASaveByName_LoadsAsBefore_AndIsSavedByNumber`,
     `WhatTheGameDoesntKnow_IsWarnedAbout_AndSavedBackAsItWas`,
     `Skills_ThatCantBeRead_AreInTheWarning_AndTheNextSaveWritesWhatTheCharacterKnows`,
     `Load_AFieldThatCantBeRead_IsReported_AndLoadsAsNone`, `Load_AnEquippedItemThatCantBeRead_IsReported_AndLoadsAsNew`
4. **Existing play stays the same.** All seven spells keep their numbers, order, name and prefix lookup, costs,
   messages and effects. The normal setspell, spells, proficiency improvement and mob tests still pass. Skills
   retain their own enum and unknown-key handling.
   - Tests, with `SpellType.X` replaced by the `SpellId` of the same number and nothing else changed: all of
     `CastCommandTests` (among them `ASpell_HasLegacysNumber`, `Cast_BySeveralNamesThatFit_TakesTheLowestNumber`,
     `SetSpell_TakesTheSameNamesAndNumbers_AndListsWhatThereIs`, `Cast_Improves_WithPractice`, `Cast_ByAMob_HurtsThePlayer`),
     `CastDamageTests`, `ResistanceTests`, `MagicWordsTests`, `AffectTickTests`, `SpellsAndSkillsCommandTests`,
     `ChainedCommandsTests`, `AliasCommandTests`, `ContentInActMessagesTests`, `AttackTests`. `ResistanceTests` named its
     spells by walking the enum; it now holds the seven numbers and names itself.
5. **No enum controls spell identity.** Production code has no SpellType membership check or replacement list
   of known numbers. Compare build warnings and tests with the baseline. Reference #31 without closing it.
   - Checked by hand: no `SpellType` anywhere in `src` or `tests`. The only list of spell numbers in `src` is the old
     names in `CharacterMapper`; each spell class names its own number. `CharacterRuleTests` passes and
     `player-only-types.json` is unchanged.
   - Warnings, `dotnet build --no-incremental`: the same nine before and after, all in the tests (xUnit2029/xUnit2030 in
     `MobAiServiceTests.cs`, CS8604 in `CombatTickTests.cs` and `EffectiveStatsTests.cs`, CS8602 in
     `CharacterMapperPersistenceTests.cs`, whose lines moved from 581-582 to 671-672 with the new tests).

What players notice: nothing for current spells. Stored knowledge survives a missing definition.

## Not this time

- New spell catalog or effects, changing class progression, item casting, SpellId retirement rules or a new spell.
- SkillId, database schema changes, rewriting existing JSON or adding a new save format.

## What changed

- `SpellId` (Game) is a spell's number and nothing more. `SpellType` is gone.
- `PlayerState` keeps proficiency and last gain time by `SpellId`; `ICombatant.GetSpell` and `TryImproveSpell` take one, and
  so does the mob's (`MobInstance`), which still knows every spell at 100.
- Each spell class names its number (`public SpellId Id => new(16);`) instead of an enum member; `SpellRegistry` finds a
  class by `SpellId`, and `SpellMetadataRegistry.Get(SpellId)` and `HasSpell(SpellId)` replace `GetById(int)`,
  `GetBySpellType` and the two `HasSpell`s.
- The content stays keyed by its `id`, an `int`: `SpellMetadata.Id` is unchanged, and `cast`, `spells` and `setspell` turn
  it into a `SpellId` where they look up the class or the character's proficiency.
- `CharacterMapper.ReadSpell` reads a save key as a spell when it is a positive number written as a save writes it, whether
  or not the content has that spell, or when it is one of the eight names spells were saved under before #11
  (`SpellsByOldName`: the seven enum names, and `CureSeriousWounds` for 15). Anything else is warned about and kept as it
  was, as before. `SaveByNumber` takes how to write a key, since its keys are no longer all enums.
- What players type is read as before: `cast 016` is still spell 16. Only save keys are read strictly.
- `ContentLoader.LoadSpells` leaves out a spell whose `id` is 0 or below, with a warning:
  `Spell 'nought' has id 0; spells are numbered from 1. Left out.` So such a number can't reach a character through
  `setspell` or `cast`. `SpellId` itself takes any number.
- A spell saved above 100% loads as 100, with a warning, and the next save writes 100:
  `[Load] Character 7 'TestPlayer': Spells has spell 999 at 150; loaded as 100`. The mapper compares what it gave
  `PlayerState.SetSpell` with what `GetSpell` then gives, so `PlayerState` keeps its one rule (at most 100) and the
  warning follows it. Not chosen: keeping 150 in the save, which would need `PlayerState` or the mapper to hold a value
  no character can have. Known and unknown spells are treated the same, as the mapper doesn't know which spells the
  content defines.
- `docs/content-schema.md`: a spell's `id` no longer has to match an enum; renaming a spell keeps it.

## Different on purpose

- A spell number in a save that the game had no enum member for, such as `"999":80`, was warned about and kept aside;
  now it is a spell the character knows, loaded with no warning and saved by its number with the spells the game has.
  Skills are as before: `"999"` among the skills is still warned about and kept aside.
- A spell in the content numbered 0 or below used to load like any other; now it is left out with a warning. No spell in
  `spells.json` has such a number.
- A spell saved above 100% now loads as 100, with a warning, and is saved as 100. Before, a spell the game knew became 100
  without a word, and one it didn't know, such as `"999":150`, wasn't loaded: it was warned about and kept in the save at
  150.

## Left for later

- Rewriting old saves keyed by name, and a typed `Character` row (parked).
- Skills saved above 100% are still loaded as 100 without a warning.
- A spell the content doesn't define stays in the save, unseen in `spells`, until someone removes it; `setspell 999` says
  there is no such spell. Which definitions are playable, and what `setspell` offers, is the catalog job's.
- `SpellMetadata.Id` and the content's dictionaries are still `int`; the catalog job can make them `SpellId`.
- `SkillId` (parked).
