# A builder can use numbers, formulas and structured fields in one effect

## Why

> yes, we do need some kind of validator/syntax check for builders

> yes i think so, unless it makes the job too big

At `b2a0a05` (#181), `ContentLoader.ReadEffect` flattens JSON into strings and skips
nulls. A builder writing `"amount": 7` accidentally supplies invalid Lua. Every
`EffectKind` expects required formula strings. Bless needs a duration, two modifiers
and optional messages. Prove the field model independently before moving Armor and
Bless to content. This advances #31. Leave that issue open.

## Shape

Give numeric effect fields two forms, a JSON integer or a Lua formula string.
The existing heal effect is the production example. Use a test-only effect for the
richer shape below. It returns the resolved values for assertions without applying a buff.

```json
{
  "kind": "test-fields",
  "duration": "return 4 + div(level, 2)",
  "modifiers": [
    { "stat": "hitroll", "modifier": 2 },
    { "stat": "saving_magic", "modifier": "return 1 + div(level, 10)" }
  ],
  "messages": { "recipient": "You feel {ready^steady}." }
}
```

- Preserve JSON types through binding. Distinguish an absent field from a malformed
  supplied value. Keep the existing missing/null required heal diagnostic. Resolve
  literals directly. Formula strings retain the existing Lua syntax and integer
  evaluation semantics. Never treat a JSON string containing serialized JSON as a
  nested object or array.
- The effect declares names, purposes, required fields, optional fields and defaults,
  nested shapes, numeric inputs and permitted helpers once. Use that declaration for
  binding, diagnostics, inspection and execution. Provide typed values to effect
  code. Bind structure and stat identity at load time. Evaluate a formula only when
  its inputs are available, apart from isolated validation checks.
- Support only the shapes demonstrated here. Use the generated stat catalog for
  modifier eligibility. Keep negative modifiers legal. Treat messages as literal
  template text. The fixture can declare an optional text field with a default to
  demonstrate omission. Keep production renewal policy and message delivery out.
- Give numeric fields a declared choice of random-enabled or deterministic evaluation.
  The fixture's duration and existing heal amount permit randomness. Its modifier
  amounts allow level and deterministic arithmetic including `div`. Restrict access
  to random helpers at execution as well as validation. Keep the existing sandbox
  and other Lua consumers working. A sample at level 1 alone cannot prove this.
- Preserve the existing distinction between an unsupported definition (report and
  leave uncastable) and a broken formula on a supported spell (fail formula checks).
  Carry full indexed field paths through startup, `--validate` and runtime errors.
  A partially valid effect never executes.
- Keep the generic loader, field machinery, effect catalog, `EffectSpell`,
  `ISpellHandler`, `SpellCasting` and `CastCommand` independent of the test kind
  and its field names. Keep the existing legacy healing adapter at the content
  boundary. Adding another effect using these shapes needs its declaration,
  handler and registration only. Extend `EffectRuleTests` with syntax or symbol
  checks and prove registration through the test catalog.

## Choices

- The owner wants both literals and Lua if the scope stays small. Split this work
  from the actual spell conversions. Legacy `magic.c:526–544` gives Armor and
  Bless fixed numbers while `magic.c:721–726` uses levels for Strength. Leave
  all three spells' behaviour alone.
- Reuse the field contracts and formula evaluator from #178. Reuse #180's typed
  stat identity and eligibility. Equipment stays integer-only. At #181 restore
  recalculates a bonus at the saved level, so a random bonus could reroll on
  login. Duration is saved separately. Random message choices belong to delivery.
- Keep JSON numbers distinct from Lua source. As a deliberate extension to #178,
  numeric heal amounts work. A quoted `"7"` remains invalid Lua.

## Scenarios

The tests load the real spells plus a test spell through `ContentLoader.LoadSpells`, from a temporary folder: Meadow
Mend (999, a copy of cure light) in `MeadowMendTests`, and test ward (997, a `SingleAlly` spell made of
`test-fields`) in `EffectFieldsTests`. `test-fields` is `FieldsEffect` with `FieldsHandler`, in the tests only.

1. **Meadow Mend.** With 50/100 HP, cast the test spell with numeric 7 and with
   `"return 7"`. Both yield 57/100 and the same outcome and messages. Also cover
   98/100 and 110/100. Keep both shipped cures, old `healingFormula`, its diagnostic
   path and the mixed-definition guard working. A bare string `"7"` must fail
   specifically as a broken amount formula.
   - Tests: `MeadowMendTests.MeadowMend_WithANumberOrAFormula_HealsTheSame` (`7` and `"return 7"`: 50 to 57 with
     `You cast meadow mend and heal yourself for 7 hit points.`, an ally at 98 to 100 and at 110 staying 110, with the
     caster's and ally's lines word for word, and `Healed(7)` from `SpellCasting.Help`),
     `MeadowMendTests.AnAmountOfQuotedDigits_IsABrokenFormula` (through `ServerBootstrap.BuildRules` and
     `CheckFormulas`: one error, starting `Lua syntax error in formula meadow mend.effects[0].amount ("7")`).
   - Unchanged and passing: `AnEffectTheEngineCantRun_LeavesTheSpellOut_AndCureLightWorks` (a missing and a `null`
     amount keep `effects[0] (heal) has no amount, the hit points to restore`),
     `AHealingFormula_TheOldWay_IsAHealOfThatAmount` (checked as `meadow mend.healingFormula`),
     `TheLoader_AdaptsAHealingFormula_AndKeepsBothWhenThereAreTwoWays` (now reads the adapted amount as JSON text),
     `EffectsAndAnotherWayToCast_LeaveTheSpellOut`, `ABrokenAmount_StopsTheServer_NamingIt`, all of
     `CastCommandTests` with both cures, and `FormulaCheckerTests`.
2. **One declaration.** Load the fixture through the real spell loader and bind it
   through the catalog. At level 20 get duration 14, hitroll +2 and saving magic +3.
   Reuse that binding at level 10 and get 9, +2 and +2. Confirm typed stat identity
   and unchanged message text. Omit messages, exercise an optional default, and
   prove the declaration exposes the builder-facing field purposes. No test kind
   in production.
   - Tests: `EffectFieldsTests.OneBinding_GivesEveryFieldItsValue_AtEachLevel` (the loaded effect binds with no
     problem; the registry's one `IBoundEffect`, used at 20 and then 10, gives 14 with `StatModifier<Hitroll>(2)` and
     `StatModifier<SavingMagic>(3)`, then 9, +2 and +2, and `You feel {ready^steady}.` as written),
     `EffectFieldsTests.AFieldLeftOut_HasItsDefault` (no `messages`: the kind's default; `messages` without `room`:
     `room` is `""`), `EffectFieldsTests.TheDeclaration_TellsBuildersEveryField` (each field's path, purpose, whether
     it is required and what it takes, nested ones included, read from `FieldsEffect.Fields` alone),
     `EffectFieldsTests.TheGame_HasNoTestKind` (`GameEffects.Catalog` answers `unknown kind 'test-fields'`, and
     `content/spells/spells.json` has no test kind), `EffectFieldsTests.TheTestKind_IsCastThroughTheGame` (added with
     `TestGame(effects: ...)`, its one line, and cast with `cast 'test ward'`: `EffectOutcome<Fielded>` with 14).
3. **Nested validation.** Test wrong collection shape, a null entry, a stringified
   object, missing or extra nested keys, a non-text recipient, a boolean, a
   fractional literal and an out-of-range integer. Check the precise failing path,
   e.g. `test ward.effects[0].modifiers[1].modifier`. A valid sibling cannot
   partially apply. Another valid spell still binds after a shape error.
   - Tests: `EffectFieldsTests.AValueOfTheWrongShape_LeavesTheSpellOut_NamingItsPath` (12 cases, each beside a valid
     `modifiers[0]`: an object for the list, `null`, text holding an object and text holding the list, a missing and a
     `null` modifier, an extra `amount`, `true`, `2.5`, `7.0`, `3000000000`, a number for a stat; each the one warning
     word for word, e.g. `Spell 997 'test ward' can't be cast: effects[0].modifiers[1].modifier (test-fields) is true;
     it takes a whole number, or a formula of level without random. Neither cast nor setspell offers it.`; test ward
     is left out, cure light binds, and the handler is never asked),
     `EffectFieldsTests.AMessageOfTheWrongShape_LeavesTheSpellOut_NamingItsPath` (a number and a boolean for text, no
     recipient, a list, an object as text), `EffectFieldsTests.EveryProblem_IsToldAtOnce` (an unknown field, a
     fractional duration and an unknown stat, in one warning, in declaration order),
     `EffectFieldsTests.ANullField_IsNotWritten_AtAnyDepth` (an extra `null` in a modifier and a `null` room bind,
     the room taking its default), `EffectFieldsTests.ANameWrittenTwice_LeavesTheSpellOut` (a modifier, a duration
     and a heal's amount each written twice, one copy broken or random: the one warning word for word, no formula
     checked), `EffectFieldsTests.AHealWithItsAmountTwice_IsLeftOut_AtStartupAndValidation`,
     `EffectFieldsTests.AKindWrittenTwice_LeavesTheSpellOut` (`sparkle` then `heal`, `heal` then `sparkle`, and a
     `null` copy before and after: `Spell 997 'test ward' can't be cast: effects[0] has kind twice. ...`),
     `EffectFieldsTests.ReadingAFieldThatIsntDeclared_Throws_NamingIt` (a test kind that declares `note` with `.Or`
     and reads the field it was made from: `Field 'note' (what it notes) isn't one of the effect's declared fields.
     .Or() returns a new field: read the one .Or() returned.`),
     `EffectFieldsTests.ADefaultContentCouldntHave_StopsTheKindsRegistration` (a `test-defaults` kind with one field
     each: a read-only and an unknown stat, a number for text, random in a no-random number, `2.5`, a blank formula, an
     object default with `recipient: 5`, an object part's `true` default, a list default holding `to_hit`, and a list
     entry's part with random: each the exact exception at `catalog.Add`, naming its path, e.g. `messages.recipient`
     or `modifiers[0].stat`), `EffectFieldsTests.ABadDefault_StopsTheGame_ThoughEverySpellWritesTheField`,
     `EffectFieldsTests.ADefault_CantBeNothing` (`Or(null)` throws `ArgumentNullException`),
     `EffectFieldsTests.AGoodDefault_IsUsed_WhenTheContentLeavesTheFieldOut` (`Or("hitroll")`, `Or(5)` and
     `Or("return level")`: hitroll, 5 and 20 when left out; what the content writes when it does),
     `EffectFieldsTests.ChangingAKindsFieldsAfterItsAdded_ChangesNothing` (the kind's array changed after `Add`, to a
     field with another name and a bad default: the registered field still binds, its default 5 or the written 3,
     and the new name is still unknown), `EffectFieldsTests.ChangingAnObjectsPartsAfterItsMade_ChangesNothing`,
     `EffectFieldsTests.AKindsFields_AreReadOnce_WhenItsAdded` (a kind whose fields change at each read is read once
     and binds as checked). Checked by hand:
     `--validate` with cure light's amount written twice prints `Spell 16 'cure light' can't be cast: effects[0]
     (heal) has amount twice. Neither cast nor setspell offers it.`
   - Startup and `--validate` read spells through the same `ServerBootstrap.BuildRules`:
     `EffectFieldsTests.AHealOfTheWrongShape_IsLeftOut_AtStartupAndValidation` (`true`, `2.5` and an object as a
     heal's amount: left out, cure light kept, no formula error). Checked by hand: `--validate` with cure critic's
     amount `2.5` prints `Spell 15 'cure critic' can't be cast: effects[0].amount (heal) is 2.5, which isn't a whole
     number. Neither cast nor setspell offers it.`, and with cure light's `"7"`
     `Error	Broken formula	Lua syntax error in formula cure light.effects[0].amount ("7") ...`, and exits 1.
4. **Typed eligibility.** An unknown key and the read-only `to_hit` fail with
   distinct reasons at the offending `.stat`. A negative `armor_class` bonus
   succeeds. Add a fixture stat without changing any parser or key table.
   - Tests: `EffectFieldsTests.AStatThatCantBeChanged_LeavesTheSpellOut_SayingWhy` (`effects[0].modifiers[0].stat
     (test-fields) is 'hitrol', which is no stat` and `... is 'to_hit', a stat nothing can change`),
     `EffectFieldsTests.ANegativeBonus_IsABonusToo` (`StatModifier<ArmorClass>(-10)`),
     `EffectFieldsTests.AStatACatalogAdds_IsBound_WithNothingElseChanged` (a test stat `Luck`, listed only in the
     catalog given to `EffectCatalog`, gives `StatModifier<Luck>(4)` at level 20; with the game's catalog the spell is
     left out).
5. **Formula counterexamples.** Reject a modifier with
   `if level > 10 then return random(1, 6) end return 2` in builder checks.
   Assert a forbidden-random diagnostic at the modifier path. Exercise an indirect
   math-library lookup as well. If a dynamically selected helper evades static
   checks, evaluation must fail before the handler runs. Verify syntax errors,
   unknown inputs and wrong result types identify the nested field. Test an
   ordinary deterministic level formula in the same suite.
   - Tests: `EffectFieldsTests.ABrokenModifierFormula_IsNamedByItsPath` (through `FormulaChecker.Check`, as startup
     and `--validate` run it, one error naming `formula test ward.effects[0].modifiers[1].modifier (` for each: the
     random branch, `local m = math; return m.random(1, 6)`, `_G.math.random(1, 6)`, `math["random"]` and
     `math.randomseed` in a branch the sample doesn't take, and the random branch after a `"--"`, `'--'` or `[[--]]`
     string, with `uses random, which it can't`; `local n = "--"; return victimAC` with `unknown variable(s)
     'victimAC'`; `math["ran" .. "dom"](1, 6)` with `random isn't allowed here`, from the sample run; `return level +`,
     `return victimAC` and `return level > 10`),
     `EffectFieldsTests.ADeterministicModifierFormula_PassesTheCheck_AndWorks` (`1 + div(level, 10)`,
     `math.max(1, div(level, 4))`, a local set in a branch, `return 2 -- random(1, 6)` and `return #"random"`: no error, and their amounts at level 20),
     `EffectFieldsTests.RandomInAModifier_FailsWhenItRuns_BeforeTheHandler` (the built name, a name kept in a
     variable and the plain random branch, never checked: 2 at level 5, then at 20 a `FormulaEvaluationException` naming the path and `random isn't
     allowed here`, with the handler asked once, for level 5).
6. **Random-enabled fields.** With controlled randomness, two uses of one bound
   duration formula may differ. Each evaluates once per use. Existing heal rolls
   remain fresh. Validation must not bake a sample into the bound value. Keep
   one-effect and existing spell targeting restrictions intact.
   - Tests: `EffectFieldsTests.ARandomDuration_RollsAtEachUse` (rolls 5, 30, 70: the check takes 5, the two uses 30
     and 70, three rolls in all), `EffectFieldsTests.ARandomHeal_RollsAtEachUse` (a heal of `random(1, 8)` after the
     check: `Healed(3)`, then `Healed(6)`), `EffectFieldsTests.TheTestKind_KeepsTheSpellsRules` (two `test-fields`
     effects, and one on a `SingleEnemy` spell, are left out with today's warnings).

The machinery stays generic: `EffectRuleTests.TheLoaderAndTheFields_KnowNoKindOfEffect` (ArchUnit: `SpellEffect`,
`ContentLoader`, `EffectCatalog`, `EffectKind<,>`, every field type, `BoundFields` and `FieldReader` depend on no kind,
handler, concrete effect or result, the tests' included) and `EffectRuleTests.TheMachinery_NamesNoKindOrField`
(Roslyn: no kind and no field name of any kind, the game's or the tests', read from their declarations, is a string in
`Effects/`, `EffectSpell`, `ISpellHandler`, `SpellCasting`, `CastCommand`, `SpellMetadata`, or the loader's
`ReadEffects` and `ReadEffect`). Checked by hand that a `"amount"` literal in `EffectFields.cs` and a `HealEffect`
property in `FieldReader` each fail them. `EffectRuleTests.Casting_KnowsNoKindOfEffect` is unchanged.

The full suite: 1,572 tests, all passing but `LegacyImporterTests.ImportAsync_WritesObjectData`, which fails at
`b2a0a05` too (1,485 of 1,486 there). Build warnings are the same nine. `--validate` on the real content finds no
spell or formula problem, and the server starts with the seven spells and no warning.

## Not this time

- `apply_affect`, converting Armor or Bless, renewal strategies, message rendering,
  new gameplay, changes to saves, random persistent modifiers or item formulas.
- A general JSON schema engine, editor, new source generator, extra effects per
  spell or a rewrite of unrelated scripting.

## What changed

- Game: `SpellEffect.Fields` holds each field as its `JsonElement`, in order, a name written twice included, so a
  number stays a number and text stays text until the kind reads it. `ContentLoader.ReadEffect` keeps them so; the
  adapter of `mechanics.healingFormula` makes its `amount` JSON text.
- A name written twice in one object, at the effect or inside it, is a problem at that object
  (`effects[0].modifiers[0] (test-fields) has modifier twice`), and the spell is left out: JSON readers disagree on
  which copy counts, so the game reads neither. A `kind` written twice, a `null` copy included, leaves the spell out
  too (`effects[0] has kind twice`); the loader tells it, as it reads the kind.
- A default is read as content is: a field the content leaves out is read from its default through the same
  `ReadValue`, so the kind's code still gets typed values. `EffectCatalog.Add` reads every default of the kind once,
  nested ones and list entries' included, and checks their formulas with `FormulaChecker`; any problem throws
  `Effect kind 'test-defaults' has a default content couldn't have: stat (test-defaults) is 'to_hit', a stat nothing
  can change`, even if every spell writes the field.
- What the catalog checks is what binds: `EffectCatalog.Add` reads a kind's name, purpose and fields once, into an
  `EffectDeclaration` with the fields copied to an immutable array, checks its defaults and binds content with it
  alone; `EffectKind.Bind` takes it and reads none of the kind's properties. `ObjectField<T>` copies its parts when it
  is made. Only the arrays are copied: the fields themselves, which nothing changes after they are made (`Or` returns
  a copy), stay the ones the kind's code reads.
- `BoundFields.Get` throws for a field the effect didn't declare, naming it and saying that `.Or()` returns a new
  field. Before, it gave nothing.
- Application, `Effects/EffectFields.cs`: a kind declares its fields as `EffectField`s: `NumberField<TInputs>` (a
  whole number, or a formula of those inputs, with `Randomness.Allowed` or `Randomness.Forbidden`), `TextField`,
  `StatField` (a key the stat catalog lists as modifiable, bound to its `StatInfo`), `ObjectField<T>` (its parts, made
  into one value) and `ListField<T>` (each entry read as one field). `Or` makes a field optional with a default
  given as JSON: `Or(string)` is a JSON string (`.Or("hitroll")`, `.Or("return 4 + div(level, 2)")`), `Or(int)` a
  number, `Or(JsonNode)` an object or a list (`.Or(new JsonObject { ["recipient"] = "..." })`); no string is parsed
  as JSON, and there is no typed `Or(T)`. Each field
  has `Name`, `Purpose`, `Required`, `Takes` (what it takes, for builders, also used in the problems) and `Parts`.
  The kind's code gets typed values: `fields.Get(Amount)` is a `BoundNumber<LevelInputs>`, whose `At(inputs)` is the
  number as written or its formula worked out then.
- `EffectKind.Fields` is public, so the declaration can be read. `Bind` reads the content with an internal
  `FieldReader`: every problem at its path (`effects[0].modifiers[1].modifier (test-fields) is true; it takes ...`),
  and every formula a `FormulaSlot` named `<spell>.<path>`. An effect with any problem isn't bound.
  `NumberFormula` and `BoundFields.Evaluate` are gone; heal declares
  `new NumberField<LevelInputs>("amount", "hit points to restore", Randomness.Allowed)`.
- `EffectCatalog` takes the stats effects can name, the game's `StatCatalog.All` unless given.
- Scripting: `FormulaSlot.Randomness` (allowed unless said). `FormulaEvaluator.EvaluateInt` takes it: forbidden, the
  formula's environment has no `random`, and its `math` refuses `random` and `randomseed`, with `random isn't allowed
  here: this formula must come out the same every time`. `FormulaChecker` refuses a forbidden slot that names
  `random` anywhere (`FormulaNames.ReadsRandom`) before its other checks, and runs the sample the same way. Every
  existing formula is allowed random, as before.
- `FormulaNames` reads comments and strings in one pass, left to right as Lua does, so `--` inside a string
  (`"--"`, `'--'`, `[[--]]`) starts no comment and hides nothing after it from the random check or the unknown-name
  check that every formula already had. The random check reads a string's text only right after `[`, so
  `math["random"]` counts and `#"random"` doesn't; a name kept in a variable (`math[helper]`) is refused when it runs.
- Tests: `FieldsEffect`, `FieldsHandler`, `Fielded` and the `Luck` stat, only in the tests; `MarkEffect` declares its
  field the new way.
- `docs/content-schema.md`: a number field's two forms, the wrong-type warnings and formulas that can't use random.

```csharp
public sealed class FieldsEffect : EffectKind<Fielded, Fielded>
{
    public static readonly NumberField<LevelInputs> Duration =
        new("duration", "game hours it lasts", Randomness.Allowed);

    private static readonly StatField Stat = new("stat", "the stat it changes");

    private static readonly NumberField<LevelInputs> Amount =
        new("modifier", "how much it changes the stat, the same at every use", Randomness.Forbidden);

    public static readonly ListField<FieldBonus> Modifiers = new("modifiers", "the stats it changes",
        new ObjectField<FieldBonus>("bonus", "a stat and how much it changes",
            bonus => new FieldBonus(bonus.Get(Stat), bonus.Get(Amount)), Stat, Amount));

    private static readonly TextField Recipient = new("recipient", "what the recipient is told");

    private static readonly EffectField<string> Room = new TextField("room", "what the room is told").Or("");

    public static readonly EffectField<FieldMessages> Messages = new ObjectField<FieldMessages>(
            "messages", "what it says",
            messages => new FieldMessages(messages.Get(Recipient), messages.Get(Room)), Recipient, Room)
        .Or(new JsonObject { ["recipient"] = "You feel different." });

    public override IReadOnlyList<EffectField> Fields => [Duration, Modifiers, Messages];
    ...
}
```

## Different on purpose

- `"amount": 7` heals 7. Before, the number was read as the formula `7`, which isn't Lua, and stopped the server.
  `"amount": "7"` still does, named as a broken formula.
- A value of the wrong JSON type (`true`, `2.5`, an object or a list for an amount) leaves the spell out with a
  warning, like a missing amount. Before, its JSON text was taken for a formula and stopped the server. Text stays a
  formula, so a broken formula on a spell that can be cast still stops it.
- A problem's path is where it is in the spell (`effects[0].modifiers[1].modifier`), as the heal's problems already
  were; the warning names the spell before it. A formula is named with the spell in front
  (`test ward.effects[0].modifiers[1].modifier`), as before.
- A field declared without random is refused for any formula that names `random` or `randomseed`, even as a local
  variable, a table field of its own or text: the check reads names, not meaning.
- An object whose own fields have problems is never made: its kind's code sees only objects that read whole.

## Left for later


- Armor and Bless in content, an apply-affect effect and renewal on recast (#31, the next job); their messages, and
  what `{ready^steady}` means, belong to delivery.
- Limits a kind may want on a number, such as a duration of at least 1; none is declared yet.
- A misspelled stat gets no `did you mean`, as items do (`ItemModifierBinder.Suggestion` is private to items).
- `EvaluateBool` has no randomness choice: no true/false field needs one yet.
- `--validate` prints a spell left out by its warning but doesn't count it in its summary or exit code; that was so
  before this job.
