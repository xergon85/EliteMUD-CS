# An immortal can create Meadow Mend without writing a C# spell class

## Why

> we were talking about how to turn spells into these reusable behaviours built from data

> that makes sense to me and makes the daunting task of adding all skills and spells slightly less tedious.

At `f672730` (#177), copying Cure Light with a fresh number lets an immortal grant a spell nobody can cast.
Its definition loads, but no C# handler owns its number. Its formula misses the startup checks. The
character already remembers the number across saves. This job lets the content choose the mechanic.
It advances [#31](https://github.com/xergon85/EliteMUD-CS/issues/31). Leave that issue open.

## Shape

Copy the converted Cure Light into test content, keep its casting settings and edit these fields.
Only the relevant fields are shown. 999 belongs only in tests.

```json
{
  "id": 999,
  "name": "meadow mend",
  "targetType": "SingleAlly",
  "effects": [
    { "kind": "heal", "amount": "return 7" }
  ]
}
```

- Convert Cure Light (16) and Cure Critic (15) from `mechanics.healingFormula` to `effects[0].amount`
  with their existing formulas. Replace their two spell-specific implementations with one reusable
  heal. Keep the other five spells on their existing format and handlers. Document the versioned format
  and compatibility path in `docs/content-schema.md`. Prefer an adapter for old cure data.
- Support exactly one `heal` on a `SingleAlly` spell in the new format. The effect kind selects the
  mechanic. No list of healing spell numbers, special case for 999 or per-spell registration.
- Describe `heal` once with its purpose, required numeric `amount` formula and `LevelInputs`. Use the same
  declaration for validation and execution. Check formulas at load time. Evaluate once per successful
  cast at the supplied level so dice rolls stay fresh. Casting supplies the caster's level.
- The definition produces a concrete instruction such as `Heal(7)`. A typed handler applies it to an
  `ICombatant` within the effective HP cap and storage limit. Return the actual gain separately from
  text. The caller retains the spell, actor and target for today's messages. Put content names in
  `$t`. Preserve the checks, order, costs, wait and improvement in `SpellCasting`.
- Give `cast` and `setspell` the same playable definitions. Keep readable unsupported entries inspectable.
  Warn with number, name and reason, and continue loading. Check the entire effect list before binding.
  Never silently discard an unknown effect or fall back to an old handler for an unsupported definition.

## Choices

- **Explicit effects now.** We considered keeping `healingFormula` as the authoring format and translating
  internally. The owner chose the array so builders can use the new vocabulary immediately.
  “Yes go with b we can add new jobs for upcoming effects”. A list lets us express legacy Heal later,
  which removes blindness before restoring HP (`spell_parser.c:443–453`, `magic.c:848`).
- **Self-describing mechanics and typed handlers.** Keep the definition, concrete effect and behaviour
  easy to find together. Catch wiring mistakes at compile time where possible. Simple typed registration
  is enough for one effect. The discovery mechanism can evolve independently of the content.
- **Supply the level.** Legacy casting supplies the character level and items supply their own
  (`spell_parser.c:875–876,619–620,638–639`). Both enter shared magic rules at `call_magic` (401–412).
  Legacy `mag_points` uses that level and caps healing (`magic.c:415–462`). The handler needs neither Lua
  nor a caster level. A skill can eventually supply an amount directly.
- **Separate availability from knowledge.** Follow `docs/intents/19-spell-id.md`. Leave `spells` as a
  knowledge display. A broken formula on a supported spell still fails validation and startup as today.
  An unsupported effect makes only its spell unavailable.
- **Effects stay out of casting.** In the owner's words: "Spellcasting should understand casting. Effect execution
  should understand how to execute effects. Individual effect implementations should understand their own mechanics,
  parameters, formulas and validation." A kind of effect is four pieces: its definition (`HealEffect`: kind, purpose,
  fields, how one use resolves, what is told), the concrete effect (`Heal(7)`), its handler (`HealHandler`) and its
  result (`Healed(2)`). `SpellCasting`, `ISpellHandler`, `EffectSpell` and `CastCommand` know only the generic
  contracts, so a next effect changes none of them. A first version had `SpellCasting` depend on `HealHandler` and
  branch on a heal; that was taken out.
- **Typed registration.** "Please ensure the relationship between the effect, its handler and its result is
  compile-time checked wherever possible, including registration." `EffectCatalog.Add(kind, handler)` infers both
  types from both arguments, and the contracts are invariant, so a heal definition with a mark handler doesn't compile.
  One explicit line per effect, in `GameEffects`, which startup and `--validate` both use. A kind added twice throws.
- **Handlers bound at load.** Binding a content effect attaches its handler, so a cast only calls `Apply(use)`: no
  lookup by kind on the way. The handlers exist when the content loads, so `BuildRules` loads the rules first and makes
  the one `EffectiveStats`, which the services then share.
- **Structured outcomes.** "The structured effect result should remain available independently of its rendered
  messages. We will eventually want it for telemetry, combat reporting and potentially dependent effects." An effect
  returns `EffectOutcome<TResult>`, its result and its messages; `SkillResult.Effect` carries it, and only tests read
  it yet.
- **Old format adapted at the content boundary.** `ContentLoader` turns a version 1 `mechanics.healingFormula` into one
  heal effect, marked as adapted and located at `healingFormula`. A spell with both ways keeps both as written and gets
  a content problem, so no winner is picked and nothing is dropped. The generic machinery knows nothing of heals.

## Scenarios

The tests in `MeadowMendTests` load the real seven spells plus a copy of the converted cure light, numbered 999 and
called meadow mend, through `ContentLoader.LoadSpells`, from a temporary folder. Every die shows 1.

1. **A content-only eighth spell.** Load the real seven plus the test copy through the normal loader.
   Grant 999 at 80% with `setspell`. Control the roll for a successful `cast 'meadow mend'`. With no
   target, 50/100 HP becomes 57, eight mana is spent and the caster waits one round. Change only
   `amount` to `return 12` and load again without recompiling. From 50 the same cast reaches 62.
   - Tests: `MeadowMendTests.MeadowMend_IsMadeInTheContent_AndHealsWhatItsAmountSays` (`return 7` gives 57,
     `return 12` gives 62; `setspell 999 80` is typed through the router by an admin)
2. **The outcome drives the message.** Cast by number at an ally with 98/100 HP. The ally ends at 100.
   The handler reports two restored. Existing messages name Meadow Mend and report two where they
   show an amount. At full HP the gain is zero. Test the handler independently of Lua and show that
   evaluating `return level` with supplied levels 5 and 20 produces amounts 5 and 20.
   - Tests: `MeadowMendTests.MeadowMend_ByNumber_AtAnAlly_SaysWhatItRestored` (caster, ally and onlooker lines),
     `MeadowMendTests.AHeal_RestoresUpToTheMaximum_AndSaysHowMuch` (`HealHandler` with `Heal(7)`: 50 to 57 restores 7,
     98 to 100 restores 2, 100 stays 100 and restores 0, 110 stays 110 and restores 0),
     `MeadowMendTests.MeadowMend_AtAnAllyAboveTheirMaximum_LeavesThemThere` (an ally at 110/100 stays at 110, the
     messages say 0 hit points, and the outcome is `Healed(0)`),
     `MeadowMendTests.AHeal_BelowNothingOrBeyondCounting_StaysBetweenWhereItWasAndTheMaximum` (`Heal(-5)` leaves 50,
     `Heal(int.MaxValue)` stops at 100),
     `MeadowMendTests.TheAmount_IsWorkedOutAtTheLevelSupplied` (with a handler that only notes what it is asked,
     using the spell at level 5 asks for `Heal(5)`, at 20 for `Heal(20)`)
3. **Unsupported means unavailable.** Try an unknown kind, a heal plus an unsupported effect, then
   two heals. Each time retain 999, diagnose the reason and keep Cure Light usable. Neither command
   accepts 999 by name or number. No partial healing, mana cost, wait or proficiency changes.
   Omit it from the grant list. A lower-numbered unavailable prefix match cannot hide a playable one.
   - Tests: `MeadowMendTests.AnEffectTheEngineCantRun_LeavesTheSpellOut_AndCureLightWorks`, for the three cases and
     three more: a heal without `amount`, one with `"amount": null`, and a heal with a field it doesn't take. Each checks the one warning, word for
     word; `setspell 999`, `setspell 'meadow mend'` and `setspell meadow` answering `Unknown spell` and listing the
     seven; `cast 'meadow mend'`, `cast 999` and `cast 999 caster` answering `Sim Sala Bim Bam Bom???`; hit points,
     mana, wait, the 80% and the gain times unchanged; `spells` still listing meadow mend; and cure light still healing.
   - `MeadowMendTests.ASpellNobodyCanCast_DoesntHideTheNextOneByItsName`: with a spell 2 called cure blindness whose
     effect is unknown, `setspell cure 100` and `cast 'cure'` are cure critic.
   - `MeadowMendTests.EffectsAndAnotherWayToCast_LeaveTheSpellOut`: a spell with both `effects` and a
     `healingFormula`, and magic missile given `effects` while it has a class, are left out with a warning.
4. **Knowledge survives.** Separately save 999 at 80% with a known last gain time. Load and save while
   unsupported, then while absent. Restore the supported definition under 999. Check both values before
   casting successfully without granting it again.
   - Tests: `MeadowMendTests.KnowledgeOfMeadowMend_OutlastsItBeingUnsupported_AndGone` (a `Character` row through
     `CharacterMapper`, into a game where 999 has an unknown effect and then into one without 999; `cast 999` is
     refused in both, and each save still holds `{"999":80}` and the gain time; then 80% and the time are checked and
     `cast 'meadow mend'` heals 7)
5. **The new formula is checked.** Break the Lua syntax of Meadow Mend's sole heal. Both `--validate`
   and startup identify the broken formula. The same validation covers the converted cures.
   - Tests: `MeadowMendTests.ABrokenAmount_StopsTheServer_NamingIt` (`return level +` in 999, 16 and 15 in turn, through
     `ServerBootstrap.BuildRules` and `CheckFormulas`, which startup and `--validate` both run: one error naming
     `meadow mend.effects[0].amount`, `cure light.effects[0].amount` or `cure critic.effects[0].amount`).
     `FormulaCheckerTests.ContentFormulaFields_AllReachTheirSlots` now also checks that every `amount` in the content
     reaches a slot.
   - Checked by hand with 999 broken and a spell 998 with an unknown kind added to the content: `--validate` exits 1
     with `Error	Broken formula	Lua syntax error in formula meadow mend.effects[0].amount ("return level +")` and the
     warning for 998; startup logs the same warning and stops with
     `Server not started: 1 content formula(s) are broken: Lua syntax error in formula meadow mend.effects[0].amount`.
   - Content written before effects: `MeadowMendTests.AHealingFormula_TheOldWay_IsAHealOfThatAmount` (a copy with
     `mechanics.healingFormula` and `targetType` `Self` heals 7).
6. **Existing play stays the same.** Verify all seven spells retain their numbers, name and prefix
   lookup, targeting, formulas, messages, costs, failure paths and proficiency behaviour. Cover players
   and mobs, concentration failure and no-magic rooms. Run the full suite against the baseline and
   start the server once in the worktree to verify registration.
   - Tests, unchanged but for how the spells and `setspell` are built: all of `CastCommandTests` (among them `ASpell_HasLegacysNumber`,
     `Cast_AHealingSpell_HealsAsMuchAsLegacy`, `Cast_AHealingSpell_OnAMob_HealsIt_UpToItsMaximum`,
     `Cast_AHealingSpell_LosingConcentration_HealsNobody_AndRoundsTheManaDown`,
     `Cast_InARoomWithoutMagic_Fizzles_AndCostsNoMana`, `Cast_BySeveralNamesThatFit_TakesTheLowestNumber`,
     `SetSpell_TakesTheSameNamesAndNumbers_AndListsWhatThereIs`, `Cast_Improves_WithPractice`,
     `Cast_ASpellRenamedInTheContent_IsTheSameSpell`), `CastDamageTests`, `ResistanceTests`, `MagicWordsTests`,
     `AffectTickTests`, `SpellsAndSkillsCommandTests`, `FormulaCheckerTests`. New:
     `CastCommandTests.Cast_AHealingSpell_ByAMob_HealsAtItsLevel` (a level 16 mob's cure light heals 3).
   - The full suite: 1294 tests, all passing but `LegacyImporterTests.ImportAsync_WritesObjectData`, which fails at
     `f672730` too (1257 of 1258 there). Build warnings are the same nine as at `f672730`.
   - The server started in the worktree, loaded 7 spell definitions without a warning and listened; `--validate` on
     the real content finds no spell or formula problem.

7. **A second effect needs no machinery change.** An effect only the tests have, `test-mark` (`Mark`, `Marked`,
   `MarkEffect`, `MarkHandler`), is added with one line and cast from the content.
   - Tests: `EffectCatalogTests.ASecondKindOfEffect_IsCast_AndItsResultIsKept` (spell 998 with
     `{"kind": "test-mark", "value": "return level"}` is cast by a level 10 player, and `SpellCasting.Help`'s result
     holds `EffectOutcome<Marked>` with `Marked(10)`), `EffectCatalogTests.AKindAddedTwice_IsRefused`,
     `EffectCatalogTests.AnUnknownKind_IsToldEveryKindThereIs`.
   - `EffectRuleTests.Casting_KnowsNoKindOfEffect`: `SpellCasting`, `ISpellHandler`, `EffectSpell` and `CastCommand`
     depend on no concrete effect, handler or result. Those are found as the types that close `EffectKind<,>` or
     `IEffectHandler<,>`, and their type arguments, in the game and the tests, not by name. Checked by hand that a
     `HealEffect` field in `SpellCasting` fails it.
8. **Old-format Self healing, and where its formula is.** A version 1 heal keeps its target and is named at its own
   field.
   - Tests: `MeadowMendTests.AHealingFormula_TheOldWay_IsAHealOfThatAmount` (a `Self` spell with
     `mechanics.healingFormula` heals 7, and its formula is checked as `meadow mend.healingFormula`),
     `MeadowMendTests.TheLoader_AdaptsAHealingFormula_AndKeepsBothWhenThereAreTwoWays` (the adapted effect is `heal` at
     `healingFormula`; a spell with both keeps its effects and its `healingFormula` and has the content problem),
     `MeadowMendTests.AnEffect_ForATargetItCantBeUsedOn_LeavesTheSpellOut` (written effects on `SingleEnemy` or `Self`,
     and an old-way heal on `SingleEnemy` or a misspelled target, are warned about and left out).

Players keep their existing spells and saves. Builders can add and rebalance a simple heal in content.
An immortal can no longer grant an unsupported definition.

## Not this time

- Shipping Meadow Mend or reserving 999, multi-effect execution, new targeting or any other effect.
- Skills, item activation, affect redesign, class learning, save or database changes, retiring IDs.
- Custom message sets, combat numbers, telemetry, an editor, hot reload or a source generator.

## What changed

- `content/spells/spells.json` is at version 2. Cure light and cure critic have
  `"effects": [{ "kind": "heal", "amount": ... }]` with their old formulas; their `mechanics` keep only the note.
- Game: `SpellMetadata.Effects` holds a spell's effects as the content writes them. A `SpellEffect` is a kind, every
  other field, where it is (`At`: `effects[0]`) and whether the loader adapted it. `SpellMetadata.ContentProblems` holds
  what the content says that can't be read one way only.
- `ContentLoader` reads `effects` with every field as written (a null field counts as not written). A spell without
  `effects` but with `mechanics.healingFormula` gets one adapted heal effect at `healingFormula`; one with both keeps
  both and gets a content problem.
- Generic effects (Application, `Effects/`): `EffectKind<TEffect, TResult>` (kind, purpose, fields, `Resolve`, `Tell`),
  `IEffectHandler<TEffect, TResult>`, `IBoundEffect` (`Apply(EffectUse)`, and its formulas for the load-time check),
  `EffectUse` (spell, actor, target, level), `IEffectOutcome` and `EffectOutcome<TResult>`, `IEffectField` with
  `NumberFormula<TInputs>`, `BoundFields`, and `EffectCatalog` (`Add`, `Bind`). A kind checks the content's fields
  against its own (none unknown, none missing) and names its formulas `<spell>.<where>`, e.g.
  `meadow mend.effects[0].amount`.
- Heal (`Effects/Heal.cs`): `Heal(int Amount)`, `Healed(int Restored)`, `HealEffect` with
  `Amount = new NumberFormula<LevelInputs>("amount", "hit points to restore")` and today's heal messages word for word,
  and `HealHandler`, which heals up to the effective maximum, no further than hit points can hold, nothing below 0,
  and never takes hit points away from a target above their maximum.
- `GameEffects.Catalog(formulas, stats)` adds every kind the game has: `.Add(new HealEffect(), new HealHandler(stats))`.
- `EffectSpell` is an `ISpellHandler` the content makes, and only generic: it binds the effects through the catalog,
  allows one, and takes only a `SingleAlly` spell for effects written as `effects`, or a `Self` or `SingleAlly` one for
  effects the loader adapted. `CureLightWoundsSpell`
  and `CureCriticSpell` are gone.
- `ISpellHandler.Effect` (an `IBoundEffect`, null for class spells) replaces `CalculateHealing(caster, target)`.
  `SpellCasting.Help` applies it with the caster's level once the cast has worked and shows its messages; otherwise it
  gives the class spell's affects as before. The checks, their order, the costs, the wait and the improvement are
  unchanged, and so is the harmful path. `SkillResult.Effect` carries the outcome.
- `SpellRegistry` takes the catalog and holds the spells that can be cast: the five classes, found as before, and an
  `EffectSpell` for every other definition that binds. It warns about the rest (content problems, effects on a class
  spell, effects that don't bind) and leaves them out:
  `Spell 999 'meadow mend' can't be cast: effects[0] has unknown kind 'sparkle' (there is: heal, restores hit points,
  up to the target's maximum). Neither cast nor setspell offers it.` `SpellRegistry.Find` is the lookup by number or
  start of name, among those spells only; it moved there from `SpellMetadataRegistry`. `cast` and `setspell` both use
  it, and `setspell` lists `GetAllSpells()`.
- `spells` still reads `SpellMetadataRegistry`, so it shows a spell the character knows even when it can't be cast.
- `ServerBootstrap.BuildRules` loads the rules, makes the one `EffectiveStats` and the catalog, and returns them with
  the registries; the services register that `EffectiveStats`. `BuildRules` and `CheckFormulas` are internal, for the
  test of scenario 5.
- `TestGame` takes `admin: true` to let its players use admin commands, and `effects:` to add kinds for a test;
  `Service<T>()` gives one of its services. `TestConnection.Account` names the players' account.
- `docs/content-schema.md`: `effects`, the `heal` kind, what leaves a spell out, and how version 1 content is read.

## Different on purpose

- A spell the content defines but nothing can cast used to be granted by `setspell` and listed there, and `cast`
  answered `The spell 'x' is not implemented yet.` Now it is warned about at startup and left out:
  `setspell` says `Unknown spell` and doesn't list it, and `cast` says `Sim Sala Bim Bam Bom???`. No spell in the
  content is like that.
- The start of a name finds the lowest-numbered spell that can be cast, not the lowest-numbered defined one.
- A formula error in a cure is named `cure light.effects[0].amount` instead of `cure light.healingFormula`.
- A spell with a class of its own and `effects` in the content is left out; before, the class ignored `effects`. So is
  one with a class and a `healingFormula`, which the loader now reads as a heal effect.
- A version 1 heal on a `SingleEnemy` spell, or one whose `targetType` can't be read, is left out with a warning.
  Before, the first spent mana and healed nobody, and the second threw when cast.
- A heal never lowers hit points. A target above their maximum (e.g. 110/100) keeps them and is told 0 healed. The
  surviving legacy source clamps current hit points to the maximum (magic.c:461,
  `GET_HIT(victim) = MIN(GET_MAX_HIT(victim), GET_HIT(victim) + hit)`), and so did the cures before this change. But the
  owner remembers the live game's equipment swapping, regeneration gear on during the tick and fighting gear after, so
  110/100 was a normal state, and decided healing preserves the excess: "The maximum limits how much healing can be
  received. Healing must never remove existing hit points."
- A heal whose amount comes out below 0 restores nothing. Before, a cure formula that did so took hit points away
  without an attack; none of the content's can.
- A field of an effect that is `null` counts as not written, so `"amount": null` leaves the spell out like a missing
  amount.

## Left for later

- Every other effect (damage, giving and removing affects), and more than one effect per spell, which legacy Heal needs.
- How kinds are found: one explicit line each in `GameEffects` for now. Scanning or generating them can come later
  without changing the content or the contracts.
- `EffectUse` names a spell as the source; generalise it beyond spells when skill effects arrive.
- The five other spells still have classes and `mechanics` formulas.
- Items supplying their own level (`EffectUse` already takes it), and a skill healing by an amount it works out.
- Legacy's healing messages (self or other, partial or full, `lib/misc/messages:762–771`): the messages are still the
  ones this game had.
- An `amount` written as a number (`"amount": 7`) is read as the formula `7`, which isn't Lua, so the server stops and
  names it rather than reading it as `return 7`.
