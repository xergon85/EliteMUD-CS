# A timed affect can grant several typed bonuses and survive a logout with one timer

## Why

> I dont want to do a json dump of the current state of every spell in the game for every player

> yes, I think we should keep both, especially for debugging and telemetry

At `47bc266` (#180), Bless is two records. Each carries its own duration, numeric location,
amount and messages. The first record happens to carry the cast and wear-off text.
`CharacterMapper` saves both copies. A change to a fixed bonus then misses returning
characters. We also lose the distinction between the affect granting a bonus and what
applied it. This job advances #59 and prepares Armor and Bless for #31.

## Shape

Build on [Equipment Modifiers](22-equipment-modifiers.md). Reuse Game's `IStatModifier`
and Application's `StatModifier<T>` for active bonuses. Preserve `WornItems` and
`StatReader.Breakdown<T>`. Replace the active contribution path in `LegacyLocations` as
the last location-based callers move to typed reads.
The goal is one active Bless per recipient with two bonuses sharing one lifetime.

| Example | Source | Latest successful origin | Contributions | Remaining time |
|---|---|---|---|---|
| Armor | Spell 1 | Cast of Armor | −20 armor class | One timer |
| Bless | Spell 3 | Cast of Bless | +2 hitroll and +5 saving magic | One timer |

- Keep the existing Armor and Bless classes. Let a source definition supply its typed
  modifiers and messages to both a fresh application and a side-effect-free restore.
  Use the same rule for each amount in both paths. Cast permission, mana, delivery,
  proficiency and failure stay with the existing cast flow. Restoration never casts.
- One active instance owns the source, remaining duration and lightweight origin.
  The source identifies what is active on this recipient. The origin tells us what
  most recently applied it. Keep origin out of the replacement key. Use stable IDs
  with their kind where known. Old display text alone cannot identify a specific item.
  The source of a stat contribution must be traceable in a detailed breakdown.
- Keep one lifecycle for players and mobs. Preserve current successful replacement,
  explicit removal, expiry before regeneration, message recipients and command output.
  Project the two Bless rows for display. Own the messages once, independent of how
  the modifiers are ordered. Preserve existing hostile-affect checks and mob grouping
  by affected flags. Numeric Armor and Bless bonuses do not set those flags.
- Replace remaining gameplay uses of `AffectLocation` with typed stat reads and
  contributions. Migrate remaining save selectors such as `ISpellHandler.DamageSave`
  to a contract restricted to saving throws. Preserve chance calculations. Retire
  `AffectLocation` and obsolete runtime bridges. Keep the separate rules for old
  player JSON, item aliases and original C object indices at their own boundaries.
- Keep the existing character Affects field. Use a distinguishable versioned shape
  for new writes. One entry per active source holds its stable reference, remaining
  time, origin when known and only inputs needed to reconstruct the effect. Today's
  fixed bonuses and messages come from current definitions. Avoid a second copy of
  spell content or per-modifier timers. Preserve the current last tick at counter 0.
  If storing actual ticks left, counter 0 means 1 tick left. Keep display unchanged.
- Have the legacy save adapter read old arrays and group valid matching rows regardless
  of order. Map saved **type** 15 to Armor (SpellId 1) and 16 to Bless (SpellId 3).
  Map saved **location** 17 to armor class, 18 to hitroll and 22 to saving magic.
  Old flat armor location 15 also means AC. An old type is never a spell ID by cast.
  Keep expired entries expired and null or empty saves empty.
- Make the boundary executable. Adding a fixture affect using existing typed stats
  must leave the generic stat reader, equipment source, casting, tick loop, mapper
  and command formatting free of concrete spell branches. Keep source-specific
  restoration in definitions and old IDs in the compatibility reader. Extend the
  existing architecture guards using symbols or syntax. Keep Game independent of
  Application. A test-only source can exercise the path before spells move to content.

## Choices

- The owner chose current balance for fixed bonuses and the original remaining time.
  Legacy C copies affect rows in `db.c:2556–2566` and reapplies them at
  `db.c:2510–2517`. The current C# save also copies amounts. Recomputing a fixed
  bonus is an intentional change. A future accumulated Strength bonus would need
  its earned amount preserved. Leave that spell for later.
- The owner chose both source and origin. Each successful application updates the
  shared origin. Failure leaves it alone. An old save can have unknown origin.
  Keep event history out of the save.
- Follow [the shared affect lifecycle](15-mob-affects-wear-off.md) and
  `spell_parser.c:43–68`. Legacy `handler.c:421–449` joins by type and location.
  Keep the port's current recast replacement in this job. The next job introduces
  partial renewal for the whole affect and moves Armor and Bless to content.
- **Missing invocation level.** If the current formula requires a level absent
  from an old save, warn and preserve the saved amount for that modifier across
  logins until expiry or successful replacement. Never substitute the recipient's
  level. This narrow exception leaves fixed bonuses on current balance.
- **Agreed recovery rule (C).** If the source definition is unavailable,
  warn with the character and source, preserve the unresolved record across saves
  and grant no bonus. Freeze its remaining time until a load can resolve it. A
  missing origin alone must never disable a known affect. This extends the
  preservation principle of [SpellId](19-spell-id.md) to a timed record.

- **Malformed individual records.** When the collection is readable, isolate each
  malformed entry in either save format. Warn with the character, entry index and
  offending field or shape. Preserve its original data and format identity across
  saves. It grants no bonuses, never ticks and produces no expiry message. Continue
  processing valid siblings. Retry on load and restore once when safe. Keep the
  existing Bless repair and missing-level fallback for records those rules cover.

- **Unreadable collection (C).** If the whole Affects field is malformed and entries
  cannot be isolated, allow login, warn with the character and field, and start with
  no active affects. Preserve the exact original text separately from live entries
  in the versioned save, including when there are no active buffs. Keep it available
  for repair without applying it, ticking it or repeatedly wrapping it on save.
  New affects work and persist normally. Null and empty saves remain ordinary empty saves.

- **An affect's bonus is typed (owner's review).** `AffectBonus.Of<T>() where T : IModifiableStat` is the only way to
  make one: a sealed class with a private constructor and a get-only stat, not a record, so no constructor, object
  initializer or `with` can give it a read-only stat or any other type. Same principle as #179 and #180.
- **Retired kept records (owner's review).** A preserved record never reactivates an affect whose lifetime has ended.
  A kept entry whose source has an affect on (restored beside it, or given later) belongs to that affect and is
  retired at once: written back verbatim in a separate `Retired` part of the save, in its format's list, never
  restored. The load that retires it warns about the entry's problem and once per affect that it was retired; later
  loads warn once that the save holds retired entries. Whatever then ends the affect (expiry, removal, replacement followed by expiry),
  repairing the record brings nothing back. A kept entry with no live counterpart keeps the agreed recovery: a missing
  definition stays frozen and is restored once it exists, a malformed entry once it is repaired. An entry whose source
  couldn't be read can't be matched and stays recoverable. Malformed records never make other affects disappear.

## Scenarios

1. **One Bless, two bonuses.** Apply Bless to a player and a mob. Each gets one timer,
   +2 hitroll and +5 saving magic. Preserve two name-only Bless entries with duration
   in the ordinary stat display, and both detailed modifiers in `affects` where
   applicable. Preserve existing cast text exactly once per intended viewer. Reverse
   modifier order and prove bonuses, lifetime and messages agree.
   - Tests: `ActiveAffectTests.Bless_IsOneAffect_WithBothBonuses_OnAPlayerAndAMob` (cast on a player and on a mob:
     one affect each, both bonuses, two `bless` lines in `stat`, both `Modifies:` in `affects`, the cast text once to
     each viewer) and `ActiveAffectTests.Bless_WithItsBonusesTheOtherWayRound_IsTheSame` (a test definition with bless's
     bonuses reversed: the same bonuses, lifetime, cast text and one wear-off line).
   - `InformationCommandTests` and `StatCommandTests` keep their exact output.
2. **Replacement and removal.** Start with hitroll 1, a +3 ring, Armor and Bless.
   Hitroll is 6. Recast Bless successfully from another caster. Both bonuses share
   one fresh timer without stacking or disturbing Armor. Remove Bless and get 4.
   In a separate run remove the ring first and get 3. Check source subtotals and
   effective reads agree. No permanent value changes.
   - Tests: `ActiveAffectTests.BlessCastAgain_IsOneFreshBless_AndArmorStays(removeBless: true|false)`: 6, one bless
     with a fresh timer for both bonuses after another caster's cast, armor untouched, then 4 without bless or 3 without
     the ring; the breakdown's gear and affect subtotals agree with `Read<Hitroll>`, and the base hitroll is still 1.
   - `ResistanceTests.Bless_CastAgain_ReplacesBoth` now asserts one affect.
3. **Expiry.** Start at displayed counter 1. One game-hour tick leaves 0 with both
   bonuses active. Save and reload at 0. The next tick removes both before regeneration.
   The player gets one wear-off line and a mob expires silently. Neither repeats on
   the next tick. An old counter below 0 stays expired.
   - Tests: `ActiveAffectTests.ABlessAt1Hour_LastsOneMoreTick_ThenEndsOnce` (the tick service: 0 with both bonuses,
     then gone for the player and the mob, one `You feel less righteous.` to the player only, nothing at the next tick);
     `SavedAffectsTests.ABlessSavedAt0Hours_LoadsWhole_AndEndsAtTheNextTick`;
     `SavedAffectsTests.AnAffectBelow0Hours_StaysWornOff` (old and new format, no warning, saved as nothing).
   - `AffectTickTests.Bless_WearsOffWhole_OnAMobToo` now asserts one affect with two bonuses; the existing tick tests
     (expiry before regeneration) are unchanged and pass.
4. **Read real old shapes.** Use literal pre-migration JSON independent of the new writer.
   Include Armor and both Bless rows in reversed order, with missing or null Source.
   Type 16 must load Bless even though spell 16 is Cure Light. Verify type 15 similarly
   avoids Cure Critic. Check both effects after load, save, reload and a tick. Inspect
   the new JSON for one timer per source and no copied message strings or fixed values.
   If either old Bless bonus is active, restore one complete Bless with the longest
   surviving counter. Warn on an incomplete pair or unequal active counters. Test
   2 and 5 hours in both orders, then each bonus alone at 5. All give both bonuses
   at 5 hours. A lone row at zero restores both for one final tick. Cover an expired
   sibling and verify that no active rows means no Bless. No migration warning
   should recur on the next new-format load.
   - Tests: `SavedAffectsTests.AnOldSave_LoadsOneAffectPerSpell_AndSavesOneTimerEach` (literal old JSON: bless's rows
     reversed, one without `Source`, one with `null`, then armor; loads spells 3 and 1, never 15 or 16; the next save is
     exactly `{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5},{"Source":{"Kind":"spell","Id":1},"Hours":12}]}`;
     reload, tick, save, reload).
   - `SavedAffectsTests.OldBlessRows_ComeBackAsOneWholeBless`: 2/5 and 5/2 (5 hours, warning about different times),
     each row alone at 5 (warning about an incomplete pair), a lone row at 0, an expired sibling (−1 and 3), both expired
     (no bless, no warning); every case then saves and reloads with no warning.
   - `SavedAffectsTests.ALoneOldBlessRowAt0_IsAWholeBlessForOneLastTick`, `SavedAffectsTests.OldFlatArmor_IsArmorClass`.
5. **Current balance.** Save Armor at −20 with 12 actual ticks left. Change its test
   definition to −30 and change its starting duration. Reload to −30 for exactly those
   12 ticks, then expire once. No duration reset, mana cost, proficiency gain, new cast
   message or dependency on the original caster being online.
   In a separate level-dependent test fixture, load an old +7 bonus with no
   invocation level. Require a warning and +7 even if the recipient is level 20.
   Tick, save and reload. Keep +7 and the reduced time. A failed cast changes
   neither. Verify expiry clears the fallback. In a second run, successfully
   replace it before expiry with a level 40 cast using a test formula that returns
   the invocation level. Expect +40 and the actual level saved, with no stale +7.
   - Tests: `SavedAffectsTests.ArmorComesBack_AtTodaysBalance_ForTheTicksItHadLeft` (spell metadata changed to
     `return -30` and a duration of 99: −30 for 12 ticks, gone at the 12th, once; mana 100, no spells learned).
   - `SavedAffectsTests.ALevelDependentBonus_WithoutItsLevel_KeepsItsSavedAmount_UntilItEndsOrIsCastAgain(castAgain)`:
     armor's formula `return level`, an old +7 row, a level 20 recipient: warning, +7; tick, save (the amount is kept as
     `"Amounts":[{"Stat":"armor_class","Amount":7}]`), reload, a failed cast through the game changes neither; then
     either expiry clears it, or a level 40 cast gives +40, saved with `"Level":40` and no `Amounts`.
6. **Origin and recovery.** Apply Bless using a test potion origin. A failed cast keeps
   that origin and remaining time. A successful cast replaces the origin for both
   contributions. Round-trip it without storing a live object or connection. Verify
   Bless still works if its origin is unknown. Alongside Bless, load Armor with 12 ticks
   left while its definition is missing. Assert a warning and no AC bonus. Advance three
   online ticks and save again. Bless counts down normally while Armor still has 12 ticks.
   Restore the definition and log in again. Armor resumes once at −20 AC for exactly
   12 ticks with no cast message, then expires once.
   Repeat with a malformed Armor duration (`"invalid"`) alongside valid Bless in
   literal old and new saves. Test both orders. Assert the specific diagnostic,
   no AC bonus and Bless counting down from displayed 5 to 4. Save, reload and
   save again. Verify the malformed data survives unchanged exactly once, including
   through format migration. Correct only its duration in the fixture, reload and
   verify one active Armor without replaying the cast or retaining a duplicate.
   Also try an entry of the wrong shape, such as a number among valid records.
   For the whole field, try truncated JSON and a valid JSON scalar in place of
   a collection. Check login, warning and no bonuses. Save and reload immediately
   with no active affects. Then grant Bless, tick, save and reload. Verify one Bless
   at the reduced duration. After expiry, save and reload again. At each round trip
   verify the original text survives exactly once and stays separate from live entries.
   - Tests: `SavedAffectsTests.TheOrigin_IsWhatLastGaveIt` (a `potion 3050` origin survives a failed cast, with its
     time, and a save; a successful cast makes it `cast 3`; an old save's affects have none and work).
   - `SavedAffectsTests.AnAffectTheGameDoesntHave_IsKept_WithItsTimeFrozen_UntilItDoes` (armor's definition missing:
     warning, no AC, three ticks, saved unchanged beside bless at 2; with it back, −20 for exactly 12 ticks,
     gone once, no warning).
   - `SavedAffectsTests.AnEntryThatCantBeRead_IsKeptAsItWas_AndTheOthersWork(newFormat, armorFirst)`: `"invalid"`
     duration in the old and new format, both orders: the warning at its index and field, no AC, bless 5 → 4, the entry
     exactly once after save, reload and save (an old row moves into `OldAffects`), then mended: one armor at −20, no
     warning, no `OldAffects`.
   - `SavedAffectsTests.ANewEntryThatCantBeRead_IsWarnedAboutAtItsField_AndKept` (13 shapes, a number among them) and
     `SavedAffectsTests.AnOldRowThatCantBeRead_IsWarnedAboutAtItsField_AndKept_InEitherPlace` (7, an unknown type
     among them).
   - `SavedAffectsTests.AFieldThatCantBeRead_IsKeptApart_AndNewAffectsWork`: truncated JSON, `42`, `"bless"` and new
     saves with a wrong version or list: login with no affects and one warning; the text kept once in `Unreadable`
     through an empty save, a bless given, ticked, saved and reloaded at 5, and its expiry.
   - `SavedAffectsTests.NothingSaved_IsNoAffects` (null, empty, `null`, `[]`).
   - Retired records, all through `CharacterMapper`, each failing first:
     - `SavedAffectsTests.AKeptSiblingOfAnAffectThatEnded_DoesntBringItBack(newFormat, brokenFirst)`: bless's hitroll
       row at 0 beside a saving magic row with `"DurationHours":"invalid"` (and the same in version 2): bless whole at
       0, ended by the next tick; the sibling, repaired to 5, brings no bless; it is retired once, warned about once.
     - `AKeptSiblingOfAnAffectRemoved_DoesntBringItBack(newFormat)`: explicit removal, then repair: no bless.
     - `AKeptEntryReplacedByANewAffectThatEnded_DoesntBringItBack`: a malformed armor (old row and version 2), and one
       whose definition was missing, replaced by a cast that then ends; repaired: no armor.
     - `AnUnrelatedKeptEntry_IsStillRestoredWhenMended`: beside bless's retired sibling, a malformed armor row repaired
       is armor again.
     - Unresolved records with no live counterpart keep their recovery:
       `AnAffectTheGameDoesntHave_IsKept_WithItsTimeFrozen_UntilItDoes` and
       `AnEntryThatCantBeRead_IsKeptAsItWas_AndTheOthersWork`. A `Retired` that isn't what a save writes makes the field
       unreadable (`AFieldThatCantBeRead_IsKeptApart_AndNewAffectsWork`, including a misspelled, repeated or undecodable list
       in it, a repeated top-level name, and an entry too deep to be retired), and a row as deep as an
       old list can be is still loadable once retired (`ADeepRetiredRow_IsKept_AndTheSaveStillLoads`).
   - From the review: `TwoOldRowsOfOneBonus_AreWarnedAboutAsOneBonusOfTwo`, `AnAffectWhoseFormulaFailsNow_IsKept_AndTheOthersLoad`,
     `AnOldRowWhoseFormulaFails_IsKept_NotTakenForAMissingLevel`, `ANameThatCantBeDecoded_IsAnEntryThatCantBeRead` and
     `AKeptTextThatCantBeDecoded_MakesTheFieldUnreadable`, `AFormulaReadingTheLevelBeforeItsOwnLocal_KeepsTheSavedAmount`,
     `ADeepOldRow_IsKept_AndTheSaveStillLoads`; a version 2 save without an `Affects` list is unreadable.
7. **Extension boundary.** A fixture source contributes to an existing stat without a
   numeric location. Exercise real application, breakdown, tick and removal. Compile
   a valid magic-save selection and an otherwise identical invalid Hitroll selection.
   Assert the latter fails specifically at the saving-throw type constraint. Keep
   equipment, melee, healing, spell saves, mob grouping and existing combat tests green.
   - Tests: `ActiveAffectTests.AnAffectOfAnyKind_GoesTheWholeWay_WithoutASpellOfItsOwn` (a test-only `ward 1` source,
     +3 damroll, cast through `SpellCasting` beside a +2 ring: breakdown gear 2, affects 3, value 5; `affects` shows it;
     saved as `{"Version":2,"Affects":[{"Source":{"Kind":"ward","Id":1},"Hours":6,"Level":10,"Origin":{"Kind":"cast","Id":3}}]}`;
     reloaded with only its definition; ends after 7 ticks with its own wear-off text).
   - `StatModifierCompilationTests.ASaveAgainstASavingThrow_Compiles_AndAgainstHitroll_DoesntCompile`: CS0311 naming
     `ISavingThrow`, at `Hitroll`.
   - `StatModifierCompilationTests.AnAffectBonusOfAModifiableStat_Compiles` (`AffectBonus.Of<Hitroll>`) and
     `AnAffectBonusOfAnythingElse_DoesntCompile`, each with its exact diagnostics: the constructor
     `new AffectBonus(new StatInfo("to_hit", typeof(ToHit)), _ => 3)` is CS1729; `Of<Hitroll>(...) with { Stat = ... }`
     is CS8858 and CS0200; `new AffectBonus { Stat = ... }` is CS1729 and CS0200; `Of<ToHit>` and `Of<string>` are
     CS0311 at `Of<...>`, naming `IModifiableStat`.
   - `AffectRuleTests.ThePath_DependsOnNoSpell_AndNotOnTheOldRows` (ArchUnit: the affect path, nested compiler types
     included, depends on neither `ArmorSpell` nor `BlessSpell`, and only `SavedAffects` on `OldAffectRows`),
     `AffectRuleTests.ThePath_NamesNoSpell` (Roslyn: no `Armor`, `Bless`, their classes or `SpellId` as identifiers,
     and no spell's content name as a string, in the path's files), `AffectRuleTests.NoLocationCodeOrAffectTypeIsLeft`.
     `StatRuleTests` covers `ActiveAffects`, `Affect` and the new files.
   - Checked by hand: `affect.Name == "bless"` in `GameTickService`, and a `BlessSpell` use in `ActiveAffects`, each
     fail the rules above.
   - Equipment, melee, healing, spell saves, mob grouping and combat tests pass unchanged apart from the API.
Run the suite against #180 (1,384 of 1,385 passed, known importer failure), `--validate` and a server startup
smoke test (here: 1,448 of 1,449, the same importer failure; `--validate` and startup clean). Include a sanitized old/new JSON pair and test evidence in the review.
Use disposable fixtures. Never modify real player saves to demonstrate migration.

## Not this time

- Content-driven Armor and Bless, a new apply-affect JSON effect, changed recast math,
  stacking groups, Strength, new status mechanics or a general condition framework.
- Potion or scroll activation, telemetry collection, new player output, new commands,
  a whole-character persistence redesign, or a bulk rewrite of the database.
- Reopening the equipment format, importer or generated stat design.

## What changed

- Game: an `Affect` is one source on its recipient: `Source` (`AffectSource`, a kind and an id; `spell 1` for armor),
  `Name`, its typed `Modifiers` (`IStatModifier`), one `DurationHours`, the `InvocationLevel` it was given at, its
  `Origin` (`AffectOrigin`, a kind and an id: `cast 3`, `potion 3050`), the `SavedAmounts` an old save kept, its `Flag`
  and wear-off text. `AffectList.Add` replaces the affect of the same source; `Remove` takes a source. `AddAffects`,
  `AffectType` and `AffectLocation` are gone. `PlayerState.KeptAffects` holds what a save had that couldn't be used,
  each entry with its source when it could be read (an old row's from its type); a new affect of that source retires
  it (`KeptAffects.Retire`).
- Application, `Affects/`: `IAffectDefinition` is what a source gives: its name, messages, duration and `AffectBonus`es
  (a stat and an amount by level). `Give` makes a fresh affect; `Restore` rebuilds a saved one, with no caster, from the
  same amount rule, and keeps the saved amount of a bonus that needs a level the save hasn't. `AffectDefinitions`
  finds a definition by source; the server builds it from the spells.
- `ArmorSpell` and `BlessSpell` are their own definitions (`ISpellHandler.Affect`), amounts from their formulas through
  `SpellFormula`; their messages are unchanged. `SpellCasting` gives `spell.Affect` with the caster's level and a cast
  origin; failing, paying and learning are as before.
- Stats: `ActiveAffects` is the affects' `IStatContributions`, beside `WornItems`, each modifier traced to its affect in
  `Breakdown<T>`. `LegacyLocations`, `EffectiveStats.Get`, `AffectBonus` and `GearBonus` are gone; every caller reads
  `Read<T>`. Saving throws are `ISavingThrow`; `ISpellHandler.DamageSave` and `Saves` take a `SavingThrow<T>` with
  `T : ISavingThrow`.
- `affects` and `stat` show an affect's lines from its modifiers and name, one per bonus as before; the tick service
  tells an affect's own wear-off text, or `The <name> spell wears off.`. Mob grouping reads affect flags.
- Saving (`Session/SavedAffects`, `CharacterMapper`): the `Affects` field is written as
  `{"Version":2,"Affects":[...],"OldAffects":[...],"Unreadable":"...","Retired":{"Affects":[...],"OldAffects":[...]}}`,
  one entry per source with `Source`, `Hours`, and `Level`, `Origin` and `Amounts` only when it has them; the other
  parts only when they hold something, and nothing when there is nothing to keep. Old lists of rows
  are read by `Session/OldAffectRows` alone. Every problem is a `[Load] Character <id> '<name>': ...` warning.
- `docs/content-schema.md`: a saved affect's bonuses come from today's formulas.

## Different on purpose

- A returning character's fixed bonuses are today's, for the time they had left (scenario 5). Before, the save copied
  them.
- A cast of bless is one affect, so `affects` and `stat` list it from that affect; the output is the same. An affect
  with no wear-off text says `The <name> spell wears off.` from its name, not its type.
- `stat` no longer has the `from item` and `innate` labels: no affect had those sources.
- Old saves are repaired as agreed: bless's rows are one bless with the longest time, warned about when they weren't a
  pair or differed.
- A save field that can't be used is kept, and warned about at every load until it is mended by hand. Before, a broken
  field was warned about once and lost at the next save.

## Left for later

- Armor and bless in content, an apply-affect effect, partial renewal on recast (the next job, toward #31).
- Origins other than casts: nothing in the game gives an affect from an object yet, so `object`/`potion` kinds are only
  in tests.
- A kept amount warns at each load until the affect ends or is cast again.
- A level-dependent bonus of an old save that also lost its amount can't be rebuilt: it is kept and grants nothing,
  warned about (no real save has one).
- `ArmorSpell` still fails to start without its content entry, as before.
- A bonus formula with `random` would roll again at each login, since a save keeps no amounts. Armor and bless are
  constants; content validation doesn't forbid it yet.
- Whether an old save's bonus needs the level is read from the formula's names, and from running it without one.
