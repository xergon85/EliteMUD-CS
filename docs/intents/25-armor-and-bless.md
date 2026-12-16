# A builder can create a timed buff by editing a copy of Armor or Bless

## Why

> we were talking about how to turn spells into these reusable behaviours built from data

> Might aswell make it reusable, i prefer generic system than special case stuff all over the place.

At `776d587` (#182), a builder can write a cure in JSON. Armor and Bless still require
dedicated classes. Removing Armor from content can prevent startup. Recasting either
spell restores the full duration, losing the choice between renewing before a fight
and waiting for expiry. Give builders one reusable effect and restore partial renewal.
This advances #31 and #59. Leave the broader issues open.

## Shape

Keep IDs 1 and 3, names, targets, costs, waits, teaching and proficiency rules. Replace
the old duration and bonus formulas with one effect on each spell in
`content/spells/spells.json`. These fragments show only the changed parts.

**Armor**

```json
{
  "effects": [{
    "kind": "apply_affect",
    "duration": 24,
    "modifiers": [{ "stat": "armor_class", "modifier": -20 }],
    "messages": {
      "recipient": "You feel someone protecting you.",
      "wearOff": "You feel {less protected^little exposed^less armored}."
    }
  }]
}
```

**Bless**

```json
{
  "effects": [{
    "kind": "apply_affect",
    "duration": 6,
    "renewal": "average",
    "modifiers": [
      { "stat": "hitroll", "modifier": 2 },
      { "stat": "saving_magic", "modifier": 5 }
    ],
    "messages": {
      "recipient": "You feel righteous.",
      "wearOff": "You feel less righteous."
    }
  }]
}
```

- Register one typed effect kind and handler through the #178 catalog. Delete
  `ArmorSpell` and `BlessSpell`. Reuse #182's immutable declarations, typed bound
  fields and indexed diagnostics. A spell provides identity and display name. One
  successful use produces one affect on the target, one timer, one latest origin and
  a typed outcome. Keep player and mob behaviour on the same path.
- Bind **one definition per spell** at load time. Supply that same validated definition
  to both the effect handler and #181's `AffectDefinitions` lookup. Today `EffectSpell`
  exposes its bound effect and the lookup reads `spell.Affect`. Bridge those generically.
  Login must work before the first cast, without a caster, a second JSON parser or
  executing an effect. Keep source identity based on spell ID.
- Use `StatField` and the generated catalog for a nonempty list of modifiable stats.
  Bridge a validated stat to `AffectBonus` while keeping the read-only restriction
  intact. No unchecked public constructor or per-stat switch. Reuse the number
  field's integer and Lua forms. Duration can roll once per successful application.
  Modifier formulas use deterministic helpers and the supplied invocation level.
  Preserve the old-save fallback when a level is missing. Reject negative fresh
  counters and guard against invalid runtime results before changing the target.
- Bind renewal by name against a registry. Implement only `average` in production.
  Use it by default and when explicit. A successful same-source recast computes
  floor((remaining counter + fresh counter) / 2) once, using safe arithmetic.
  Apply the freshly resolved modifiers once with the latest successful level and
  origin. Renewal decides time only. Fresh application, failure, removal, expiry
  and restore never invoke renewal. Preserve the final active tick at counter 0.
- Support optional recipient, room and wear-off templates with current fallbacks.
  Reuse `ActMessenger` choice handling for all effect messages, including expiry,
  once per viewer at delivery before ordinary substitutions. Treat dynamic names
  as data. Keep existing self/other feedback, magic words, generic expiry fallback
  and silent mob expiry. Never render a choice on load or save.
- Keep concrete spells, stat keys and renewal policies out of `SpellCasting`,
  `ISpellHandler`, `EffectSpell`, `CastCommand`, the shared field reader, stat
  resolver, tick loop and save code. Preserve harmful spell and healing paths.
  Extend the existing architecture guards. A new buff needs only content. A new
  renewal policy needs its implementation and registration without edits to
  `ApplyAffect`, casting, ticking or persistence.

## Choices

- The owner remembers refreshing a short buff before a fight. Legacy `magic.c:526–544`
  requests averaging. `handler.c:421–449` mutates the incoming counter on each join.
  Bless reuses it, so two old counters of 2 become 4 and 3. We deliberately
  renew the whole affect once to 4. Both bonuses always share the lifetime.
  Preserve the port's displayed counters. Legacy `spell_parser.c:43–68` removes at
  the tick after reaching zero.
- Keep duration renewal separate from magnitude. Armor remains −20 at every level.
  Bless remains +2 hitroll and +5 saving magic. Different spell IDs coexist even
  if they change the same stat. Leave Strength accumulation and shared groups for later.
- Restore all three Armor expiry phrases exactly as in `spell_parser.c:1082`.
  Bless uses the fixed line at 1084. The owner wants the same choice syntax for
  all effect messages. The separate legacy score line is outside this job.
- Compatibility assumption for review — adapt old class-backed Armor and Bless
  mechanics at the content boundary into the same validated representation. Preserve
  old defaults and diagnostic paths. Reject conflicting old bonus/duration fields
  alongside explicit effects. Keep legacy knowledge and save IDs unchanged.

## Scenarios

The tests copy the real content's spell file to a temporary folder, change it there, and read it with
`ContentLoader.LoadSpells` or start the rules from it with `ServerBootstrap.BuildRules`, as startup and `--validate`
do (`BuffFixture`).

1. **A builder adds a third spell.** In disposable content copy Bless to an unused
   positive ID and call it Meadow Ward. Keep one modifier, +3 damroll, change the
   messages and duration, and omit renewal. Load, validate, grant, cast by name and
   number, recast, save, reload and expire through real game paths. It coexists with
   Bless. Verify the same behaviour on a mob where applicable. No third C# class,
   hard-coded ID, new registration or fixture-only hook in production.
   - Tests: `MeadowWardTests.MeadowWard_IsCheckedGrantedCastRenewedSavedAndWornOff_BesideBless` (spell 998, written
     only in the test's copy: `BuildRules` finds it and `CheckFormulas` finds nothing; `setspell 998 100`; `cast
     'meadow ward'` gives `You feel the meadow guarding you.`, 4 hours and +3 damroll for 8 mana; beside bless, both
     count; `cast 998 guard` gives the guard the same; two ticks later `cast 998` renews 2 to 3 and leaves bless as it
     was; the save is `{"Source":{"Kind":"spell","Id":998},"Hours":3,"Level":10,"Origin":{"Kind":"cast","Id":998}}`
     beside bless's, word for word; reloaded through `AffectDefinitions.Of`, it gives +3 again; it ends with `The
     meadow forgets you.` after its ticks, and the guard's ends without a line),
     `MeadowWardTests.NoSpellClass_IsWrittenForABuff` (the only spell classes are burning hands, lightning bolt, magic
     missile and `EffectSpell`, and no hand-written source has the number 998 or the text meadow ward, read as
     syntax, so a commit hash in the build's files doesn't count).
2. **Fresh application and expiry.** Cast Armor and Bless on self, another player
   and a mob. Check the exact bonuses, recipients and unchanged costs. One Bless
   produces two ordinary name-and-duration rows, both detailed modifiers in
   `affects` and one expiry notice. Armor lasts 25 ticks and Bless 7. Control
   randomness to exercise each Armor ending and a custom application choice.
   No raw braces, duplicate lines, extra room broadcasts or message on restore.
   - Tests: `ArmorAndBlessTests.AFreshCast_GivesTheSameBonuses_ToSelfAPlayerAndAMob` (armor −20 for 12 mana, bless
     +2 hitroll and +5 saving magic for 8, a wait of 1, on oneself, on Ally and on a guard; the recipient's line to
     the recipient only, `You cast armor on Ally.` to the caster, the magic words alone to the others),
     `ActiveAffectTests.Bless_IsOneAffect_WithBothBonuses_OnAPlayerAndAMob` (unchanged and passing with bless as
     content: two `Magic: (6 hours)    bless` rows in `stat`, and in `affects` both modifiers with 6 hours each),
     `ArmorAndBlessTests.ArmorAndBless_LastTheirTicks_AndEndWithOneLine` (dice 0, 1 and 2: bless ends
     on tick 7 with `You feel less righteous.`, armor on tick 25 with `You feel less protected.`, `... little
     exposed.` or `... less armored.`, one line each, no brace), `ArmorAndBlessTests.AnApplicationLine_WithAChoice_IsOneOfItsChoices`
     (`You feel {warded^shielded}.` and `$n is {wrapped^wreathed} in light.`: `You feel shielded.` and `Hero is
     wreathed in light.`, chosen at delivery), `ArmorAndBlessTests.TheTarget_IsNamedInEveryLine` (`$N` in a
     recipient, room and wear-off line, cast on oneself: `A ward wraps around you.`, `The ward around you fades.`,
     and `A ward wraps around Caster.` to the room), `AffectTickTests.AMobAndAPlayer_GivenTheSameSpell_LoseItOnTheSameTick`
     (now `You feel little exposed.` with its dice of 1). No line on restore: `MissingArmorTests` and
     `BuffContentTests.ABalanceChange_ReachesTheSavesThatAreOut`.
3. **Renew once.** With remaining counter 2, Armor becomes 13 and Bless becomes
   4. With Bless at 1 or 0 it becomes 3. At 6 it stays 6. Reverse modifier order,
   recast from another caster, then fail a cast. Check origin, level, timer and
   both magnitudes. Other active sources and gear remain intact. Update #181's
   replacement test from Bless 4 → 6 to 4 → 5 with Armor still at 22.
   Register a test-only policy that returns the fresh counter and count calls.
   - Tests: `ArmorAndBlessTests.ARecast_RenewsTheTimeLeftOnce` (armor 2 to 13; bless 2 to 4, 1 to 3, 0 to 3, 6 to 6;
     the bonuses the fresh ones, never added up),
     `ArmorAndBlessTests.ARenewalFromSomeoneElse_KeepsTheOtherSources_AndAFailedCastChangesNothing` (bless's modifiers
     either way round: hitroll 1, a +3 ring, armor and bless at 22 and 4; a level 20 friend's bless makes 5, at level
     20, with hitroll 6, saving magic +5 and armor −20; the friend's failed cast leaves the same affect object),
     `ActiveAffectTests.BlessCastAgain_IsOneRenewedBless_AndArmorStays` (#181's test, now `[22, 5]`),
     `SavedAffectsTests.TheOrigin_IsWhatLastGaveIt` (6 to 5),
     `SavedAffectsTests.ALevelDependentBonus_WithoutItsLevel_KeepsItsSavedAmount_UntilItEndsOrIsCastAgain` (armor's
     recast saves 14 hours, not 24), `BuffContentTests.TheRenewalTheContentNames_IsAskedOnce_AndOnlyByARecast` (a
     test policy `fresh`, added with `TestGame(renewals: ...)` and named by a copy of bless: asked 0 times by a fresh
     cast, a failed cast, a restore, a removal, a cast after it and its expiry; once by a recast, which then has the
     fresh 6), `BuffContentTests.Average_RoundsDown_WithoutOverflow` (`int.MaxValue` twice is `int.MaxValue`),
     `BuffContentTests.APolicyAddedTwice_IsRefused`.
4. **Formulas.** Test a copy with duration `return 4 + div(level, 2)` and one
   modifier `return 1 + div(level, 10)`. At invocation level 20 expect 14 and +3.
   Restore on a level 10 recipient and keep +3 with the saved time. Separately
   verify a random duration rolls once on application, once on renewal and never
   on restore. A conditional random modifier fails the deterministic checks.
   - Tests: `ArmorAndBlessTests.FormulasByLevel_AreWorkedOutAtTheCastersLevel_AndRestoredAtIt` (a level 20 caster: 14
     hours and +3; saved with 9 left and restored on a level 10 character: 9 hours and +3),
     `ArmorAndBlessTests.ARandomDuration_RollsOncePerCast_AndNeverOnRestore` (`random(1, 20)`: one roll for the cast,
     one for the recast, none for the restore),
     `ArmorAndBlessTests.ARandomBonus_FailsTheCheck_AtItsPath` (`if level > 10 then return random(1, 6) end return 2`:
     one error, `formula test blessing.effects[0].modifiers[0].modifier (`, `uses random, which it can't`).
5. **Compatibility and balance.** Exercise old mechanics and the new shapes. Load
   literal old and version 2 saves before any cast. Preserve repaired Bless pairs,
   saved origin, missing-level fallback and the last tick at zero. Change Armor
   to −30 in a test fixture only. A save with 12 actual ticks left gets −30 for
   exactly 12 ticks, silently. No new save schema or copied definition.
   - Tests: `BuffContentTests.TheOldWay_GivesTheSame` (armor and bless without effects, with the old formulas and with
     none: the same lines, hours and bonuses, the formulas named `armor.durationFormula`,
     `armor.armorClassBonusFormula`, `bless.hitrollBonusFormula` and so on, and bless's old wear-off line),
     `BuffContentTests.ABrokenOldFormula_StopsTheServer_NamingItsField` (`armor.armorClassBonusFormula`, `syntax
     error`), `BuffContentTests.EffectsAndAnOldFormula_LeaveArmorOut` (`it has effects and a
     mechanics.durationFormula, the old way to write a timed affect; keep one`, and the same for
     `armorClassBonusFormula`), `BuffContentTests.ABalanceChange_ReachesTheSavesThatAreOut` (armor −30 in the copy; a
     version 2 save with 11 hours: no warning and no line on login, −30 for 11 ticks, still on at 0, gone on the 12th
     with `You feel less armored.`), `BuffContentTests.TheCastAndTheSave_ShareOneDefinition` (for armor and bless,
     `Assert.Same` of the spell's affect and `AffectDefinitions.Of(registry).Find(source)`). Old rows and version 2
     saves load before any cast, with the real content, unchanged and passing: `SavedAffectsTests` (among them
     `AnOldSave_LoadsOneAffectPerSpell_AndSavesOneTimerEach`, `OldBlessRows_ComeBackAsOneWholeBless`,
     `ALoneOldBlessRowAt0_IsAWholeBlessForOneLastTick`, `OldFlatArmor_IsArmorClass`,
     `ArmorComesBack_AtTodaysBalance_ForTheTicksItHadLeft`, `ABlessSavedAt0Hours_LoadsWhole_AndEndsAtTheNextTick`,
     and the missing-level ones). The save format is unchanged.
6. **Missing definition through real startup.** Remove Armor from a test copy of
   the spell file. Build the actual rules, spell registry and definition lookup.
   Startup succeeds. A saved Armor grants nothing and stays frozen with a warning.
   Let the last other buff expire, save, reload, restore the content and log in.
   Armor resumes once with its original time. No mana, roll, cast message or
   proficiency gain. Retired entries must stay retired.
   - Tests: `MissingArmorTests.WithoutArmor_TheGameStarts_AndASavedArmorWaits_UntilItIsBack` (`BuildRules` on the copy
     succeeds; loading warns `[Load] Character 7 'Hero': Affects[1] (spell 1) is an affect the game doesn't have now;
     kept as it was, granting nothing, with its 11 hours`; bless ends after its ticks; the save keeps only armor's
     entry, as it was; with the real content back, armor is on with 11 hours and −20, mana full, proficiency still 80,
     no spellgain time and no line), `MissingArmorTests.ARetiredArmor_StaysRetired_WhenArmorIsBack`.
7. **Builder errors and boundaries.** Test a bad list shape, empty list, null entry,
   duplicate field, unknown stat, read-only `to_hit`, unknown renewal policy,
   invalid duration and mixed formats. A valid first modifier beside a bad second
   one grants nothing. Require a diagnostic such as `effects[0].modifiers[1].stat`
   identifying the spell and reason. Verify startup and `--validate` use the same
   checks. Preserve #182's distinction between unavailable content and broken
   formulas. Check an invalid policy default even when overridden, and ensure the
   policy used is the one validated. Keep the existing cure and attack tests green.
   - Tests: `BuffContentTests.ABuilderError_LeavesArmorOut_AndSaysWhereAndWhy` (12 cases, each the one warning word
     for word, e.g. `Spell 1 'armor' can't be cast: effects[0].modifiers[1].stat (apply_affect) is 'luck', which is
     no stat. Neither cast nor setspell offers it.`: modifiers as an object, an empty list, a `null` entry beside a
     good one, `duration` twice, `luck` and `to_hit` beside a good bonus, renewal `sum`, duration −1 and 2.5, no
     duration, a bonus without its modifier, a number for a recipient; `cast 'armor'` and `setspell armor` don't know
     it, bless still casts, and nothing is on but bless), `BuffContentTests.EffectsAndAnOldFormula_LeaveArmorOut`
     (mixed formats), `BuffContentTests.StartupAndValidate_TellAnErrorFromABrokenFormula` (through `BuildRules`: an
     unknown stat leaves armor out with no formula error, `return level +` keeps it and is one formula error at
     `armor.effects[0].duration`), `BuffContentTests.ADefaultPolicyTheGameHasnt_StopsTheCatalog_EvenWhenContentNamesAnother`
     (`Effect kind 'apply_affect' has a default content couldn't have: renewal (apply_affect) is 'average'; it takes
     one of: fresh`), `BuffContentTests.TheRenewalTheContentNames_IsAskedOnce_AndOnlyByARecast` (the policy asked is
     the one named and checked). The cures' and attacks' tests pass unchanged, but for the list of kinds in the
     unknown-kind warnings (`MeadowMendTests`, `EffectCatalogTests`) and the two harmful-affect tests in
     `CastCommandTests` (see Different on purpose).

8. **From the owner's review.** A duration that comes to no number of hours when it is cast must not end the
   caster's connection or charge them; a stat written twice in one effect must not make a save's amount count twice;
   a duration must be checked before it is made whole.
   - Tests: `BuffFailureTests.ADurationThatIsNoNumberOfHours_ChangesNothing_AndKeepsTheCasterConnected` (12 cases: a
     duration of `-5`, `-0.5`, `1e12`, `-1e12`, `2147483648`, `1/0`, `-1/0`, `0/0` and `random(level, 10)`, at the level 20 friend's cast,
     fresh and renewing the hero's bless copy: `Something is wrong with that spell, and nothing happens.`, mana 100,
     proficiency 90 and no spellgain time, the hero's affect the same object with the same hours, level, origin and
     bonuses, one error logged with the `FormulaEvaluationException` naming `test blessing.effects[0].duration`, and
     the friend still connected and typing), `BuffFailureTests.APositiveFraction_IsItsWholeHours` (`3.7` is 3),
     `BuffFailureTests.ARandomDuration_RollsOnce` (one `random(1, 20)` roll, the check before it is given included),
     `BuffFailureTests.AStatWrittenTwice_LeavesTheSpellOut` (`armor_class` twice, one of them by level, and `hitroll`
     at 0 and 2 around a `damroll`: `effects[0].modifiers[1].stat (apply_affect) is 'armor_class' a second time; an
     effect changes each stat once`, and the spell is left out), `BuffFailureTests.TheSameStat_FromTwoSpells_Stacks`
     (armor's −20 and a copy's −10 make −30), `BuffFailureTests.AModifierThatIsNoWholeNumber_ChangesNothing`
     (`1 / (level - 20)`, `0 / (level - 20)`, `1e12` and `-1e12` at level 20 fail as a duration does, at
     `test blessing.effects[0].modifiers[0].modifier`; `-2` and `-3.7` give −2 and −3),
     `BuffContentTests.AnOldBuff_WithAHealingFormula_LeavesArmorOut` (armor without effects, with its old formulas and a
     `healingFormula`: `it has a mechanics.healingFormula and a mechanics.durationFormula, two ways to write what it
     does; keep one`). Concentration, no-magic rooms and ordinary casts keep their tests
     (`CastCommandTests`, `CastDamageTests`), unchanged and passing.

9. **From the owner's second review.** `math.random` must fail as `random` does, and the formula check must hold a
   number to its field's limits, as a cast does.
   - Tests: `BuffFailureTests.ADurationThatIsNoNumberOfHours_ChangesNothing_AndKeepsTheCasterConnected` (now also
     `math.random(1, 2147483647)` fresh and renewing, the owner's reproduction, and `math.random(level, 10)`
     renewing; and for every case the caster's wait of 1, as after lost concentration),
     `FormulaEvaluatorTests.ARangeTheDiceCantRoll_IsAFormulaError` (`math.random(1, 2147483647)`, `(10, 1)`, `(0)`,
     `(1e12)`, `(1, 0/0)`, `(1, "2147483647")`, `("10", 1)`, `random(1, 2147483647)`, `random(10, 1)`,
     `random(0/0, 6)` and `random(2.8, 2.1)`: a `FormulaEvaluationException` naming the formula and `random: no
     number from`), `FormulaEvaluatorTests.ABoundThatIsntANumber_IsAFormulaError`,
     `FormulaEvaluatorTests.ARangeTheDiceCanRoll_Rolls` (`math.random(1, 6)`, `(6)`, `(3, 3)`, `()`, `(1, "6")`,
     `random(1, 6)` and `random(2.1, 2.8)`, as before), `FormulaConstraintTests.Startup_RefusesEachFormulaItsFieldWouldRefuse`
     and `FormulaConstraintTests.Validate_TellsEachFormulaItsFieldWouldRefuse` (ten copies of bless in one copy of the
     content, through `ServerBootstrap.StopOnBrokenRules` and `ServerBootstrap.ValidateContent`: a duration of
     `return -1`, `-0.5`, `0/0`, `1/0` and `1e12` and a modifier of `return 1e12` refused, each by its path and
     reason, such as `Formula case 2.effects[0].duration (return -0.5) came to -0.5, below the least it takes, 0.`;
     a duration of `return 0` and `3.7` and a modifier of `return -20` and `-3.7` accepted),
     `FormulaConstraintTests.WhatIsAccepted_IsCastAsChecked` (0 hours, 3 hours, −20 and −3). A formula that passes at
     the sample level and fails at the caster's stays covered by the `if level < 15 then return 3 end ...` cases above.

The engine stays generic: `AffectRuleTests.ThePath_DependsOnNoSpell_AndNotOnTheOldRows` (the affect path depends on
no `apply_affect` type and no renewal policy), `AffectRuleTests.ThePath_NamesNoSpell` (read as syntax: no
`ArmorSpell`, `BlessSpell`, `Armor`, `Bless`, `AverageRenewal`, spell name or policy name in the affect path,
`AffectMessages`, the tick loop and save code, nor in `EffectSpell` and `CastCommand`),
`EffectRuleTests.TheMachinery_NamesNoKindOrField` (now also `apply_affect`'s fields and `average`),
`StatRuleTests.OnlyAStatAndTheOldVocabularies_NameAStatByItsKey` (`armor_class`, `hitroll` and `saving_magic` appear
only in the stats' own files and the content adapter's old vocabularies, now with `ContentLoader.OldBuffs.cs`), and
`CharacterRuleTests` (no new player-only type).

Written before the code, against `776d587`: the tests of scenarios 1, 2, 3, 4 and 6 (20 cases), of which 15 failed
and 5 passed (the two fresh casts, bless's expiry and armor's first phrase with dice 0, bless 6 staying 6, and a
retired armor staying retired), as they should: the classes did that already. `BuffContentTests` was written once
`apply_affect` existed. Scenario 8's tests were written before their fixes: the 11 duration cases and the 2
repeated-stat cases failed (an exception through the input pulse, which ended the connection, a one-tick affect for
`-0.5`, or the spell bound), and the fraction, the one roll and the stacking passed, as they should. The second Codex review's two findings
got their tests first too: 4 modifier cases and the heal beside an old buff failed, and the two valid modifiers
passed. The third found `random(level, 10)` above level 10 thrown as the CLR's error, past the cast's handling, and a
prepared effect that could be applied twice: `random(level, 10)` and
`BuffFailureTests.APreparedEffect_AppliesOnce` (`This effect was applied already; prepare it again for another use.`)
failed first. The owner's second review's tests were written first too: the three `math.random` cast cases, five
`math.random` ranges in `FormulaEvaluatorTests` and both `FormulaConstraintTests` checks failed; the accepted casts
and the `random` ranges, fixed already, passed. The next Codex review found two ways past the range check, a bound
written as text (`math.random(1, "2147483647")`) and `random`'s bounds made whole before the check (`random(0/0, 6)`,
`random(2.8, 2.1)`); those four cases failed first.

The full suite: 1,677 tests, all passing but `LegacyImporterTests.ImportAsync_WritesObjectData`, which fails at
`776d587` too (1,571 of 1,572 there). `--validate` on the real content finds no spell or formula problem and exits 0,
and the server starts with the seven spells and no warning.

## Not this time

- Strength, Sanctuary tiers, additional production renewal policies, shared stacking
  groups, permanent effects, item activation, harmful affects or multiple effects per cast.
- Random persistent bonuses, telemetry collection, a new score line, content editor,
  class progression changes, save redesign or a new message language.

## What changed

- Application, `Effects/ApplyAffect.cs`: the kind `ApplyAffectEffect` (`apply_affect`), its handler
  `ApplyAffectHandler`, and `ContentAffect`, the `IAffectDefinition` the content makes. Its fields are declared once:
  `duration` (`NumberField<LevelInputs>`, random allowed, at least 0), `renewal` (a `NamedField` of the renewal
  policies, `.Or("average")`), `modifiers` (a `ListField` of at least one `{stat, modifier}`, the stat a `StatField`
  and the modifier a number without random) and `messages` (an object of three optional `TextField`s).
- One definition per spell: `EffectKind` has a hook, `Affect(fields, owner)`, that a kind which gives an affect
  overrides. `Bind` calls it once, with the bound fields and the spell (`EffectOwner`: its `AffectSource` and name),
  and the bound effect keeps it as `IBoundEffect.Affect`. `EffectSpell.Affect` is that, so `AffectDefinitions.Of`
  reads it unchanged: a login restores by the very object casting gives by, made before any cast, with no caster.
  `Resolve` gets it too, so the cast's `ApplyAffect` carries it.

```csharp
public abstract class EffectKind<TEffect, TResult>
{
    /// <summary>The affect this effect gives, made once per spell from its bound fields; null for none.</summary>
    protected virtual IAffectDefinition? Affect(BoundFields fields, EffectOwner owner) => null;

    protected virtual TEffect Resolve(BoundFields fields, EffectUse use, IAffectDefinition affect) =>
        Resolve(fields, use);
    ...
}

public sealed class ApplyAffectHandler : IEffectHandler<ApplyAffect, AffectGiven>
{
    public AffectGiven Apply(ApplyAffect apply, ICombatant target)
    {
        var affect = ((IAffectDefinition)apply.Affect).Give(apply.Level, apply.Origin);
        int? left = target.Affects.FirstOrDefault(on => on.Source == affect.Source)?.DurationHours;
        if (left is { } hours)
        {
            affect.DurationHours = apply.Affect.Renew(hours, affect.DurationHours);
        }

        target.AddAffect(affect);
        return new AffectGiven(apply.Affect, affect.DurationHours, left);
    }
}
```

- A stat to a bonus: `StatInfo.Bonus(amount)` is internal and null; `ModifiableStatInfo<T>` overrides it with
  `AffectBonus.Of<T>`. So a bonus is made only for a stat the catalog says can be changed, with no switch on stats
  and no new public constructor.
- Renewal, `Affects/Renewal.cs`: `IRenewalPolicy.Renew(left, fresh)`, `AverageRenewal` (floor of the sum over 2, in
  `long`) and `RenewalPolicies`, a name to a policy, which refuses a name added twice. `GameEffects.Renewals()` is
  the game's, one line; `GameEffects.Catalog` takes another for tests. `NamedField` copies the names when it is made,
  so the policy a spell uses is the one checked. `ContentAffect.Renew` refuses a result below 0 before the target
  changes.
- `NumberField.AtLeast` refuses a smaller number in the content and, worked out, at use
  (`FormulaEvaluationException`). `ListField.AtLeastOne` refuses an empty list. `BoundNumber.WithoutInputs()` is what
  a formula that reads no input comes to, for a saved affect without its level (from `SpellFormula`, now gone).
- Messages: what casting an affect tells (the recipient's line, or that it was cast; the room's) moved from
  `SpellCasting.GiveAffect` to `Affects/AffectMessages.cs`, which `apply_affect`'s `Tell` uses too, unchanged.
  `GameTickService` tells a wear-off line through `ActMessenger.ToChar`, the name as `$t` text, so a choice in it is
  made when it is told, for that character; a mob is told nothing, as before.
- Server, `ContentLoader.OldBuffs.cs`: armor (1) and bless (3) without `effects` are read as the same
  `apply_affect`, from their old formulas or the classes' numbers, located at the old fields
  (`SpellEffect.From`, a map from the effect's path to the field it was read from). With `effects` and an old formula
  they are left out.
- `content/spells/spells.json`: armor and bless are the JSON above. `ArmorSpell`, `BlessSpell` and `SpellFormula` are
  gone.
- A bound effect is prepared, then applied: `IBoundEffect.Prepare(use)` works out the concrete effect, every formula
  included, and changes nothing; the `PreparedEffect` it returns applies it once (`Apply(use)` does both).
  `apply_affect`'s `Resolve` makes the fresh `Affect`, hours and bonuses worked out, and its handler only renews the
  time and adds it. `SpellCasting.Cast` prepares after the concentration roll and the no-magic check and before the
  mana: a `FormulaEvaluationException` there is logged (`[Cast] Friend cast test blessing (998), whose formula
  failed: nothing happened`) and the caster is told `SpellCasting.BrokenSpell`, with no mana spent and no
  improvement. A damage spell's damage and a class spell's affect are worked out in the same step. It knows no kind.
- `FormulaEvaluator.EvaluateNumber` gives a formula's number as Lua has it. A `NumberField` with `AtLeast` checks it
  before making it whole: below the least, no number, or beyond an int fails with `FormulaEvaluationException`; a
  positive fraction is truncated, as `EvaluateInt` always did. `NumberField.Whole` checks the same without a least:
  `apply_affect`'s `modifier` has it, so a bonus that comes to no number or beyond an int fails rather than being
  made one. A heal's amount has neither and is read as before.
- A number formula's limits are declared once, by its field, and carried on its `FormulaSlot` as a `WholeNumber`
  (the least, if any; always finite and within an int). `FormulaEvaluator.EvaluateInt(slot, inputs)` is the one
  check, used by `FormulaChecker`'s sample run and by every use (`BoundNumber`), so startup and `--validate` refuse a
  formula that a cast at the sample level would. `FormulaChecker` knows no field or kind; a slot without limits is
  checked as before.
- `math.random` is checked as `random` is before it rolls: `math.random(m)` as 1 to m, `math.random(m, n)` as m to n;
  a range the dice can't roll is a Lua runtime error. Each bound is read as Lua reads it (`"6"` is 6) and checked as
  it is, before it is made whole; one that isn't a number is an error too. `random`'s bounds are checked before they
  are made whole, toward 0, as they always were. `math.random()` and valid ranges roll as before.
- `ServerBootstrap.StopOnBrokenRules(rules)` is startup's gate, moved out of `CreateServer` unchanged, and
  `ValidateContent(contentRoot, output)` is `--validate` for a content folder, so tests run both on a copy.
- `random(min, max)` with a range it can't roll is a Lua runtime error, so a `FormulaEvaluationException`, for every
  formula: before, it was the CLR's `ArgumentOutOfRangeException`. A `PreparedEffect` applies once and throws after.
- Armor or bless without `effects`, with a `healingFormula` beside an old buff formula, is left out, as it was when
  they were classes; before this, the heal won.
- `ListField.UniqueBy` (a part and a key): an entry whose key repeats an earlier one's is a problem at that part.
  `apply_affect`'s `modifiers` are unique by stat.
- Tests: `TestGame(renewals: ...)`; `BuffFixture`; `CastCommandTests`' curse is a test handler on armor's definition.
- `docs/content-schema.md`: `apply_affect`, timed affects, messages and the old way to write armor and bless.

## Different on purpose

- A recast renews: bless with 2 hours left is 4, not 6, and armor 13, not 24. Both bonuses share one renewed timer,
  worked out once, so two of bless's old counters of 2 make 4, not legacy's 4 and 3. The bonuses are the fresh ones:
  legacy's `affect_join` averaged the modifiers too, which armor's and bless's fixed numbers never showed.
- Armor's wear-off is one of `You feel less protected.`, `... little exposed.` and `... less armored.`
  (`spell_parser.c:1082`); it was always the first.
- A test of a harmful spell that only gives an affect made armor harmful by its `targetType`. A spell with effects is
  for allies, so it is now a test `ISpellHandler` with armor's definition, cast through `SpellCasting.Harm`, and the
  lawful-room test asks `Attack.Start`. What they check is the same.
- `FormulaCheckerTests.Check_AllContentFormulas_AreValid` expects at least 17 formula slots, not 22: armor and bless
  write numbers, which are no formula.
- A field's missing-value warning reads `has no modifier, the amount it changes the stat by, at the level it is given
  at`: `apply_affect`'s purposes are nouns, as `has no X, the ...` needs.

- A cast whose formula fails is a failed cast the caster pays nothing for, but its wait. Before, it threw: the mana
  was spent and the input pulse ended the caster's connection.

## Left for later

- Parked by the owner at review: `WithoutInputs()` telling a missing input by its error message rather than a typed
  exception; the two `Resolve` overloads and the `UnreachableException`; the legacy 999 cap, affect order and the
  `--validate` summary below.
- Two affects whose bonuses to one stat add up beyond an int (1,500,000,000 hitroll each) overflow the stat's sum,
  and `stat` throws. Each bonus is checked; their sum isn't, nor an item's, whose modifiers were never bounded.
  Found by the fourth Codex review; it belongs to the stat sums, not to this job.
- A wear-off line can't name who cast the affect: a saved affect doesn't keep them. `$n` and `$N` in `wearOff` are
  the one it was on; `docs/content-schema.md` says so.
- A renewal policy that gives fewer than 0 hours throws in the handler, after the mana: `average` can't, and a
  policy is code, not content.

- Legacy caps a joined duration at 999; nothing here reaches it, and a policy that could would declare it.
- An affect given without an effect (a class spell's `Affect`, or a harmful spell's, through `SpellCasting.GiveAffect`)
  is replaced, not renewed. No spell of the game is one now.
- A renewed affect moves to the end of the character's list (`AffectList.Add` replaces), so `affects` shows it last.
- `SpellMechanics` still has `DurationFormula` and the three bonus formulas; only the adapter reads them.
- `--validate` prints a spell left out by its warning but doesn't count it in its summary or exit code; that was so
  before this job.
