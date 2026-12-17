# A builder can bring back Mind Jab and Gravity Focus through spell content alone

## Why

A builder can change Magic Missile's damage in JSON today, but its class in C#
chooses the saving throw. Adding Mind Jab would mean writing another class just
to use a mental save. Gravity Focus needs no saving throw at all, yet magic
resistance must still stop it. A builder should be able to bring both spells
back by writing their files. That gives players two real legacy spells and
proves that the next one can use the same rules.

## Shape

Start from #185 (`2dde7cc`). Read docs/architecture.md and intents 06, 12, 19,
20 and 24–27. This advances #31. Keep the broader issue open.

1. Add one registered `damage` effect. Bind the required `amount` through the
   existing numeric field machinery (literal or Lua with level and dice). Require
   a finite, nonnegative result within Int32 range before truncation. Zero is valid.
   Require `save` to name an eligible saving throw or explicitly say `none`.
   Use the generated stat catalog and typed `ISavingThrow` contract. Keep the
   resolved choice, never look it up by string during a cast.
2. Bind one effect per spell at startup. Damage requires explicit `SingleEnemy`.
   Preserve existing ally and adapted self rules. Bind the required input with
   the effect. A hostile operation takes an `Attack` obtained through `Attack.Start`.
   Derive both participants from it. No alternate victim, nullable authorization
   or unrestricted direct application. Keep target selection in the existing
   command path. Generic targeting can distinguish authorization requirements
   once without switching on spell names, numbers or concrete effects.
3. Remove `ISpellHandler` from effect invocation. The bound owner supplies name
   and stable source. Activation supplies level and origin. Preserve cast wording,
   recipient and room messages, buff source and origin, and restoration before
   first cast. Keep presentation separate from changing HP.
4. Keep #183's preparation boundary. After concentration and the room check,
   resolve the amount once before spending mana. Apply the prepared operation
   once in this synchronous cast. Never store authorization for a later tick.
   After payment the magical damage rule checks magic resistance first. On
   resistance, tell all viewers and skip the save and damage. Otherwise roll the
   selected save once if present and halve on success, rounding down.
   Pass the checked attack and resolved amount to the existing combat path.
   Keep the underlying damage operation ignorant of spells and magic defenses.
   Preserve combat messages, final damage, death, XP and proficiency behavior.
5. Migrate Burning Hands (5), Lightning Bolt (30) and Magic Missile (32) in
   place. Keep their formulas, metadata, costs, waits and existing saves
   (physical, physical, magic respectively). Retire the three classes and
   damage-specific methods from casting and `ISpellHandler`. Remove obsolete
   discovery if no production handler still needs it. Keep #185's file and
   field diagnostics, current version 1 and existing non-damage adapters.
6. Add the two production files below through the same catalog. Neither may
   need a C# registration, per-ID rule or compatibility mapping. Keep fictional
   spells in disposable tests. Document the content contract and lasting
   boundaries and update the roadmap.

### The two new spells

Both use `SingleEnemy`. Use the legacy names and numbers from `spells.h:93,104`
and `spellconst.c:97,108`. The fragments show the complete effects.

**Mind Jab** — `content/rules/spells/mind-jab.json`, ID 79, mana 6,
minimum position Fighting. The current opponent is the default in combat.
Legacy `spell_parser.c:1000`, `magic.c:268–271`.

```json
{
  "kind": "damage",
  "amount": "return random(1, 6) + random(1, 6) + random(1, 6) + math.min(level, 20)",
  "save": "saving_mental"
}
```

**Gravity Focus** — `content/rules/spells/gravity-focus.json`, ID 90, mana 200,
minimum position Standing. Requires a target and cannot be cast while fighting.
Legacy `spell_parser.c:1054`, `magic.c:125–138,264–266,337–339`.

```json
{
  "kind": "damage",
  "amount": "return random(1, 100) + 100",
  "save": "none"
}
```

Use the current class restriction format for the eligible classes. The columns
below give minimum level, maximum proficiency and difficulty. Check the class
order against `spellconst.c:178` and the rows at 267, 278, 396, 407, 526, 537.

| Spell | Class | Level | Maximum | Difficulty |
|---|---|---:|---:|---:|
| Mind Jab | psionicist | 1 | 95 | 3 |
| Gravity Focus | magic-user | 90 | 85 | 2 |
| Gravity Focus | psionicist | 85 | 75 | 1 |
| Gravity Focus | wizard | 85 | 95 | 2 |
| Gravity Focus | illusionist | 95 | 95 | 1 |

Use 1 and 85 for the respective minimum levels. Do not introduce new learning
or cast restrictions beyond current behavior. Use `setspell` to exercise them.

## Choices

- Keep defensive behavior stable in game code. Builders choose a compatible
  stat. They cannot change roll order, resistance, or what success means.
  Reuse `EffectiveStats.MagicResists` and `Saves` with their existing comparisons
  and caps (`spell_parser.c:328–381`). A save of `none` skips only the second roll.
- Use typed preparation and a common single-use result. Introduce a union only
  if a real caller must carry both authorization cases. Avoid parallel execution
  frameworks. Adding another hostile effect must leave CastCommand, SpellCasting,
  EffectSpell, ISpellHandler and the shared field reader unchanged once the
  contract is in place. Extend architecture tests to guard the interfaces too.
- Keep the port's preparation order. Legacy checks resistance before damage dice
  (`magic.c:138`). The port must catch bad formulas before payment. Preserve the
  port's one-round wait for 12 beats and use one two-second round for 20 beats
  (intent 06 and CombatCalculator). No combat clock changes.
- Retire spell `mechanics.damageFormula` without a compatibility adapter.
  All three users migrate together. The old field omits the save, so adapting
  it would put spell-specific rules back into code. Remove `DamageFormula` from
  `SpellMechanics` and stop reading it in the spell loader. Let the existing
  unknown-field check reject it. Leave skill damage formulas and existing heal
  and buff adapters unchanged.
- Keep this as one pull request. The migration and the two new legacy spells
  provide complementary evidence that the architecture works.
- The owner's review priorities are typed authorization, effect independence
  from `ISpellHandler`, and failure behavior after preparation. Give each its
  own tests and point to them in the pull request.

## Scenarios

Use the real files and #185's disposable content helpers. For invalid content
compare reader, binding, startup and `--validate` at the stage each check applies.
Assert specific reasons and paths so unrelated errors cannot satisfy a test.

The tests are in `DamageSpellTests` (what players and builders meet) and `DamageUseTests` (other callers, and
failures) unless another class is named.

1. **Nine spells through one catalog.** Load all nine, grant and cast the new
   spells by number and name. Show a player and a mob using the same execution.
   Keep Magic Missile the winner for the prefix `m` while `mi` finds Mind Jab.
   Check the three migrated formulas, Bless's magic save bonus, Lightning Bolt
   below level 4, both cures, and buff origin and restoration. Prove a disposable
   copy with a fresh ID works and a registered poison save needs no spell changes.
   - Tests: `NineSpells_AreFound_ByNumberAndName`, `ANewSpell_IsGrantedAndCast`, `APlayerAndAMob_CastItTheSameWay`,
     `TheNewSpells_HaveLegacysNumbers`, `ACopyWithAFreshId_AndAPoisonSave_IsItsFileAlone`. The migrated spells:
     `CastCommandTests.Cast_ADamageSpell_DoesLegacysDamage_AndStartsTheFight` (lightning bolt at level 3 does 0),
     `ResistanceTests.ASave_HalvesTheDamage` and `Bless_HelpsAgainstMagic`. The cures, buff origin and restoration
     keep their tests in `CastCommandTests`, `ActiveAffectTests` and `ArmorAndBlessTests`.
2. **Mind Jab.** Fix the three dice at 1, 2 and 4. At levels 19, 20 and 21 raw
   damage is 26, 27 and 27. At 20 a guaranteed mental save gives 13. Guaranteed
   magic and physical saves alone leave 27. Verify three dice draws, current
   opponent targeting, mana 6, wait and damage reported to viewers.
   - Test: `MindJab_IsThreeDiceAndALevel_AndAMentalSaveHalvesIt`.
3. **Gravity Focus.** At 199 mana refuse without cost. At 200 mana while standing
   hit for 101 or 200 at the dice bounds against an unmitigated victim, even with
   every ordinary save at 100. Assert no saving throw roll. Refuse in combat
   and without a target. Force magic resistance on a valid cast. Spend 200,
   wait and show resistance messages without damage or a new fight.
   - Tests: `GravityFocus_CannotBeSavedAgainst`, `GravityFocus_Refused_CostsNothing`,
     `GravityFocus_Resisted_IsPaidFor_WithoutAFight`.
4. **Permission and combat.** Refuse a protected target before spending or rolling.
   A direct call cannot prepare damage with only a character or swap victims.
   Contrast resistance with a saved hit of 1 reduced to 0 that still enters combat.
   Keep the lethal hit, XP, no-magic room and failed concentration tests.
   Try applying a prepared operation twice. HP changes once.
   - Tests: `AProtectedTarget_IsRefused_BeforeAnythingIsSpentOrRolled`,
     `AHitSavedDownTo0_StillStartsTheFight_AndAResistedOneDoesnt`, `DamageUseTests.ASpell_IsntCast_WithTheWrongUse`,
     `TheVictim_IsTheAttacks`, `PreparedDamage_HurtsOnce`, and `EffectAuthorizationTests.TheWaysAroundAnAttack_DontCompile`.
     `EffectAuthorizationTests.ThereAreTwoUses` finds a third use in any assembly of the game, whatever kind of type it
     is: it is shown a class, a record, a struct, a readonly record struct and a generic one.
     Lethal hits and experience: `CastDamageTests`. No-magic rooms and lost concentration: `CastCommandTests`.
5. **Catch invalid declarations.** Try omitted, null, blank, numeric, unknown,
   `hitroll` and `magic_resistance` saves, a misspelled field beside a valid
   save, a second effect and ally, self or missing target. Each bad definition
   is unavailable. Report its actual nested file and field. Never default an
   error to `none`. Try #185's Magic Missile with only `mechanics.damageFormula`,
   then with that field alongside a valid damage effect. Both must report an
   unknown field at `mechanics.damageFormula` in the actual file at startup and
   in `--validate`. Verification must fail and neither form may be cast or granted.
   Unaffected siblings remain playable. Save a known disabled spell, repair and
   reload with proficiency and gain time intact.
   - Tests: `ABadDamage_LeavesTheSpellOut_AtItsField`, `ABadListOfEffects_LeavesTheSpellOut`,
     `ASecondEffect_WithABadSave_IsToldToo`, `Damage_AtAnyoneButAnEnemy_LeavesTheSpellOut`,
     `TheOldDamageFormula_IsAnUnknownField`, `ASpellBrokenAndRepaired_IsKnownAsBefore`, and
     `SpellValidationTests.ADamageSpell_TakesOnlyItsTarget` for the five shipped ones. No stat can be named `none`:
     `StatGeneratorTests.AStatCalledNone_FailsTheBuild_AtItsKey` and `AKeyMuchLikeNone_Builds`, and
     `EffectCatalogTests.AStatCalledNone_IsRefused` for a list of stats given to the catalog.
6. **A formula fails after concentration.** In a copied spell use a formula
   that passes startup but fails only at the tested level. Try a negative
   fraction, nonfinite value, overflow and invalid random bounds. The caster
   receives the broken-spell message and keeps the wait, mana, proficiency and
   gain time. No defense roll, damage or combat. The connection survives.
   Check a bad sample separately through startup and verification with the
   actual file and `effects[0].amount`. Preserve existing fatal formula policy.
   - Tests: `AFormulaThatFailsAtTheCast_CostsOnlyTheWait`, `ZeroAndAFraction_AreDamage`,
     `ABadSample_StopsStartup_AndFailsVerification_AtItsFileAndField`. All three try the edge of an int: 2147483647
     is an amount, 2147483647.5 isn't. Both ends are in `WholeNumberTests`, as damage stops at 0 first, and a duration's
     in `BuffFailureTests.ADurationThatIsNoNumberOfHours_ChangesNothing_AndKeepsTheCasterConnected`. Which failures
     this covers, and the two it doesn't, is under "After the amount is worked out".
7. **Review the boundary.** Prove the generic path with a second, test-only
   hostile operation that requires an attack without inflicting damage.
   Guard against a missing authorization check, a failed save binding and a
   new stat needing a central switch. Run the full suite, start the real server
   and run `--validate` on shipped content and a broken copy. Compare with
   #185's known `LegacyImporterTests.ImportAsync_WritesObjectData` failure.
   - Tests: `AnotherHostileKind_TakesAnEnemy_AndAnAttack_WithoutAnyChange` and
     `CastCommandTests.AHarmfulSpellThatDoesNoDamage_LandsWithoutAFight`, both with the tests' own `CurseEffect`;
     `OneFileStatTests.ASavingThrowInOneFile_IsOneDamageCanName` (a save the game doesn't have);
     `EffectAuthorizationTests`, `EffectRuleTests` and `SpellRuleTests`.

## Not this time

No item activation, self-harm authorization, production debuffs, multiple effects,
area spells, defense profiles, new stats, stacking, Sanctuary, attack-specific
mitigation, schema generation, practice changes, save migrations or balance pass.
The black vial (14007) is a future design example. Keep the self-attack refusal.

## What changed

| Rule | Owner |
|---|---|
| What an effect is used with | `FriendlyUse` (actor, target) or `HostileUse` (an `Attack`), with the level and the origin (`Effects/Effect.cs`) |
| An effect's fields, its use, its numbers and its words | Its `EffectKind<TUse, TEffect, TResult>` |
| What magic resistance and a save do to damage | `DamageHandler` (`Effects/Damage.cs`) |
| The hit, the fight, death and experience | `CombatDamage`, unchanged |
| Which target a spell's effect can have | `EffectSpell.TryBind`, by the effect's use |
| What a cast costs, and the order it happens in | `SpellCasting`, one path for every spell |

- A bound effect is an `IBoundEffect<FriendlyUse>` or an `IBoundEffect<HostileUse>`. `SpellCasting.Harm` takes an
  `Attack` and `Help` two characters, and each refuses a spell whose effect takes the other use, before anything is
  spent. `CastCommand` is unchanged.
- An effect is told by its owner's name (`EffectOwner`) and gives its use's origin. Nothing under `Effects` names a spell
  handler any more.
- `save` is a `SavingThrowField`. The stat generator lists each `ISavingThrow` as a `SavingThrowInfo<T>`, which makes
  the typed `SavingThrow<T>`, so there is no table of saves. The field binds to `SaveChoice.None` or
  `SaveChoice.Against(save)`.
- `none` is reserved: a stat with that key, whatever it is, is the build error ESTAT010 at the key, and `EffectCatalog`
  refuses a list of stats that has one. Before, a saving throw with that key silently meant no save. The generator
  can't use the game's code, so it has its own copy of the word; the test gives it `SavingThrowField.NoSave`, the one
  the field reads, so they can't drift apart.
- A number is checked against an int's limits itself, before its fraction is dropped. Before, 2147483647.5 passed as
  2147483647, and -2147483648.5 as -2147483648. The check is `WholeNumber`, which a buff's duration and modifiers
  share, so they get the same rule. That is intended. A heal's amount and a skill's formulas have no `WholeNumber`
  and are as before.
- Combat is made after the content is checked, so `GameEffects.Catalog` takes a function that gives it at the hit.
- `BurningHandsSpell`, `LightningBoltSpell`, `MagicMissileSpell`, `IWrittenSpell`, the search for spell classes,
  `CalculateDamage`, `DamageSave`, `SpellMetadataRegistry.HasSpell`, the unused `SpellCastResult` and spell
  `DamageFormula` are gone. `EffectSpell` is the only spell handler.

## After the amount is worked out

| What happens | Mana and wait | The victim | Who is told | The caster's connection |
|---|---|---|---|---|
| The formula gives an error or an amount that isn't allowed (below) | The wait only | Nothing, and nothing is rolled | The caster: the broken-spell line. The log: the error. | Stays |
| Magic resistance | Both | No damage, no save, no fight | Caster, victim and room | Stays |
| A save | Both | Half, rounded down; the fight starts, even for 0 | Caster, victim and room | Stays |
| A fault in the game's own code, in a roll or in combat | Both | Whatever was done before the fault stays | Nobody. The log: the error. | Ends |
| A second `Apply`, after success or a fault | Nothing more | Nothing more | It throws to its caller | As for a fault |

The first row covers what `FormulaEvaluator` reports as a `FormulaEvaluationException`: an error Lua gives, such as an
unknown name, arithmetic on nothing or bounds `random` can't use; a result that is no number; and a number below 0,
not finite or beyond an int. Two failures aren't covered. Both were there before this change, and any formula can
do them, a skill's included. In a damage spell:

- **Recursion without end**, such as `if level < 15 then return 3 end local function f() return f() + 1 end return f()`
  at level 20. It overruns the Lua interpreter, which throws something else, so the caster is disconnected and told
  nothing. No mana is spent and no damage done.
- **A loop without end**, such as `if level < 15 then return 3 end while true do end`. It never returns, and the game
  stops for everyone.

The fault row is how every command behaves (`InputPulse`). This change keeps it and doesn't undo anything: a fault
while the kill is told can leave a mob at or below 0 hit points with its death unfinished. Tests:
`AFaultAfterThePrice_EndsTheSession_AndIsntTriedAgain`, `DamageThatFailedHalfway_IsntAppliedAgain`.

## Different on purpose

- Legacy checks magic resistance before it rolls the damage (`magic.c:138`). The port rolls the damage first, so a
  broken formula is caught before the caster pays. It did so before this change too.
- A damage formula that comes to a negative number, no number or one beyond a whole number now fails the cast, or
  startup when the sample shows it. Before, it was made whole and combat did at least 0
  (`AFormulaThatFailsAtTheCast_CostsOnlyTheWait`).
- A spell `mechanics.damageFormula` is an unknown field, with no adapter (`TheOldDamageFormula_IsAnUnknownField`).
- A damage spell with the wrong target is told `damage is for targetType SingleEnemy`; before, it named the class, as in
  `MagicMissileSpell is written for SingleEnemy`.
- Removing a damage spell's file is no finding. Before, its class told a warning that its definition was missing. The
  other spells never did (`MagicMissile_TwiceOrMissing_StaysOut`).
- Gravity Focus waits one two-second round for legacy's 20 beats, as the choices say.

## Left for later

The owner decided these three:

- One execution limit for all formulas, skills included, is the next job. It is for the two failures the table doesn't
  cover.
- A fault during a kill, which can leave a mob at or below 0 hit points with its death unfinished, is accepted for this
  change and tracked separately.
- An authorization gap, deferred to hostile affects: `apply_affect` on a `SingleAlly` spell can give another player a
  harmful modifier without passing the attack rules. No shipped spell does. A negative modifier isn't always harmful
  (armor gives -20 armor class), so closing it takes knowing what better means for each stat, not a check of the sign.

Also:

- `docs/vision/content-driven-spells.md` still proposes this job as the next one.
- A hostile effect that gives a lasting affect. The tests' `CurseEffect` shows one lands, with no renewal of its own.
- An `Attack`, and so a `HostileUse`, could be kept by a caller past the action it was for. As before, only its
  documentation forbids it.
