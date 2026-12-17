# A developer can add a stat in one file and catch wiring mistakes during the build

## Why

> What if the stat itself knew how to retrieve its base value and apply its limits?

> Only part I’m not a big fan of with pure reflection is not having compile time errors.

At `15a0d50` (#178), `EffectiveStats.Get` already totals current contributions and applies limits.
Adding a stat still means editing central switches. `MeleeRoll.ToHit` manually gathers five inputs.
Before Armor and Bless become content, prove that a new stat can describe itself, participate in a
calculation and receive compiler checks without editing shared infrastructure.

## Shape

Prove one path from gear and active affects through Strength and Hitroll to the melee to-hit
bonus, for players and mobs. Players should see identical combat and progression. Developers
should get a useful build error at the declaration that needs fixing.

- Each concrete `IStat` in the designated production compilation declares a stable key readable
  at build time. An incremental C# source generator discovers it, emits catalog entries and wires
  typed reads. Keep generated wiring inspectable. Use ordinary typed calls at runtime.
- Stats are read-only by default. A typed modifier requires `IModifiableStat` at compile time.
  Expose the key and modifier eligibility through the same generated catalog for future content
  checks. A key lookup must distinguish an unknown key from a known read-only stat.
- Strength and Hitroll own their player and mob base reads and limits. Keep base reads explicit.
  Generic resolution adds current equipment and active affect contributions once, then applies
  the stat's limits. Keep existing location codes in a narrow compatibility adapter. Route existing
  Strength and Hitroll reads through the same rules so there is one authority for each.
- Derive read-only ToHit from effective inputs. The calculation signature declares the dependencies.
  The following illustrates the contract. Names and syntax can follow project conventions.

```csharp
static int Calculate(Effective<Strength> strength, Effective<StrengthAdd> exceptional,
                     Effective<Hitroll> hitroll, Effective<Intelligence> intelligence,
                     Effective<Wisdom> wisdom)
    => StrengthApply.ToHit(strength.Value, exceptional.Value)
       + hitroll.Value
       + (intelligence.Value - 13) / 3
       + (wisdom.Value - 13) / 3;
```

  Thin typed inputs can reuse existing exceptional Strength, Intelligence and Wisdom reads for
  this slice. Preserve their current rules. Keep the dependency graph visible to the generator
  and avoid calling back into the same stat through the adapter. `MeleeRoll` consumes the resolved
  bonus once. THAC0, target state, movement costs and the roll stay where they are.
- Keep the generator, shared resolver and contribution summation independent of concrete stat names,
  keys, formulas and legacy location codes. Generated output may reference the discovered types.
  Test that boundary as deliberately as #178 tests casting's independence from Heal.

## Choices

- We chose interface discovery (C). A central list (A) needs a second edit and an attribute (B)
  duplicates the opt-in. Test types live in a separate compilation. A test fixture must never
  enter the server catalog.
- We chose typed parameters and build diagnostics over runtime reflection or a second dependency
  list. A stat sees its dependencies after limits. A permanent level-up still reads stored abilities.
- Preserve the current C# formula. Legacy `fight.c:1380–1394` also includes skill and drunkenness
  terms absent from this port. Leave those alone. See `utils.h:225` and `constants.c:2492` for
  exceptional Strength and the table already represented by `StrengthApply`.
- Builders need validation too. This job supplies queryable metadata. The migration will connect
  actual content fields to the shared startup and `--validate` checks once their mapping is settled.
- **A stat knows no location code.** In the owner's words: "A newly introduced stat should have no knowledge of legacy
  location codes." A stat defines its identity, base, limits and capabilities; a modifier (`StatModifier<T>`) names the
  stat it adds to; the reader gathers modifiers from every `IStatContributions` and applies the limits. Gear and
  affects still say which stat they change with an `AffectLocation`, and saves and items keep that format, so one
  adapter, `LegacyLocations`, lists the stats that have a code (Strength and Hitroll) and turns gear and affects with
  those codes into their modifiers. A new stat needs no entry there. A first version had each modifiable stat declare
  its own code, and the test-only Luck an invented code 90; that was taken out.
- **Thin inputs adapt the existing reads, and read no stat.** Intelligence, Wisdom and StrengthAdd are `IAdaptedStat`s.
  Their `Read` gets `LegacyReads`: intelligence, wisdom and exceptional strength as `EffectiveStats` works them out by
  location code, and nothing that reads a stat by its type, so an adapted stat can't depend on a stat the generator
  doesn't see. A first version gave it the whole `EffectiveStats`, through which a calculated stat A reading an
  adapted B could have B read A, a cycle no build would catch. Exceptional strength needs no effective Strength: it
  is the player's stored 18/xx, at most 100. They are read-only in the catalog for now.
- **The key is a constant expression body.** `public static string Key => "luck";` is the only way to write one, and
  the catalog holds the key the build read, not the property. A key set in a static constructor, or by a getter with
  a body, could differ while the game runs from the one checked for duplicates.

## Scenarios

The test-only stats are compiled with the generator by `StatCompilation`, into an assembly called `Fixture` of their
own, as the game is built. Every die in the melee tests shows the same number.

1. **One-file extension.** Compile a fixture with an extra modifiable stat unknown to production.
   Give it base 4, gear +3, an affect +2 and a limit of 8. Resolve 8 for both a player and a mob,
   then 6 after removing the gear. Discover it by key in the fixture. Verify its absence from
   production. No edits to generator, resolver, aggregation or registration list. Include an
   architecture test or equivalent executable guard against hard-coded stat dispatch.
   - Tests: `OneFileStatTests.AStatInOneFile_IsFound_AndCountsGearAndAffectsOnce_WithinItsLimit` (Luck in one file,
     with no location code. The test's own `IStatContributions` attaches `StatModifier<Luck>(3)` to a charm and
     `StatModifier<Luck>(2)` to an affect, counted while the charm is worn and the affect lasts, and is given to
     `new EffectiveStats(rules, contributions: [...])`. 8 for a player and a mob, 6 without the charm; the fixture's
     `StatCatalog.Find("luck")` is Luck and modifiable; the game's catalog has no `luck` and only its own stats).
   - `StatRuleTests.TheReaderAndTheContracts_KnowNoStatAndNoLocationCode`: `StatReader`, `Effective<T>`,
     `StatModifier<T>`, `StatInfo`, `IStat`, `IModifiableStat`, `IAdaptedStat` and `IStatContributions` depend on no
     stat, on `StrengthApply` or on `AffectLocation`. The stats are the types in the generated catalog, not found by
     name.
   - `StatRuleTests.TheGeneratorAndSharedCode_NameNoStat`: read as syntax, no file of the generator, nor
     `StatReader.cs`, `Effective.cs` or `IStat.cs`, has a stat's name (or `StrengthApply`) as an identifier or its key
     as a string, with a stat Level and its key `level` added to show that "top-level" in a message doesn't count; the
     generator references no game assembly. Checked by hand: a `typeof(T) == typeof(Strength)` branch in
     `StatReader.Read` fails this test and the one before.
   - `StatRuleTests.TheGame_DoesntDependOnTheGeneratorOrTheCompiler`: Game, Application and Server reference neither
     the generator nor Microsoft.CodeAnalysis.
   - `StatRuleTests.TheLegacyReads_ReadNoStatByItsType` and
     `StatGeneratorTests.AnAdaptedStat_CantReadStatsBehindTheGeneratorsBack` (the cycle above, with an adapted Charm
     reading the calculated Fortune through what it is given, doesn't build). Checked by hand: `LegacyReads` reading
     intelligence through `EffectiveStats.Get`, or reading `ToHit`, fails the architecture test.
2. **Expiry and gear order.** Use a player fixture with base Strength 13 and racial maximum 20.
   Gear +7 and an affect +5 yield 20. Expire the affect first and still get 20. From the same
   starting state remove gear first and get 18. Removing both leaves 13 either way. Base stays
   13 throughout. Cover the lower bound of 0 and mob and unknown-race upper bound of 25.
   - Tests: `StrengthTests.GearAndAnAffect_CountUntilTheyGo_WhicheverGoesFirst` (a troll; the affect expires through
     `TickAffects`; both orders), `StrengthTests.Strength_NeverGoesBelow0` (3 − 10 is 0),
     `StrengthTests.AMobsAndAnUnknownRacesStrength_StopAt25` (20 + 10 is 25 for both). Each read checks that
     `EffectiveStats.Get(c, AffectLocation.Strength)` gives the same as `Read<Strength>`.
3. **Hitroll and melee.** With Strength 18/51, Intelligence 16, Wisdom 13 and hitroll 1, a ring
   granting +3 and a Bless contribution of +2 give hitroll 6 and ToHit 9. Removing the ring
   gives ToHit 6. Expiring Bless gives 4. Verify the melee path uses the bonus exactly once.
   Cover a mob with no exceptional Strength, a capped input and a below-13 input that exercises
   C# integer division. Keep existing combat tests green.
   - Tests: `ToHitTests.ARingAndBless_RaiseHitroll_AndTheMeleeRollTakesTheBonusOnce` (18/51 is +2 in `StrengthApply`,
     intelligence 16 is +1: 9, 6, 4; for each, `MeleeRoll.Hits` against AC 100 and dexterity 12 hits on a roll of
     12 − bonus and misses on 11 − bonus, which fails if the bonus counts twice or not at all),
     `ToHitTests.AMob_HasNoExceptionalStrength` (strength 18 is +1, hitroll 2, intelligence and wisdom 10 are −1
     each: 1), `ToHitTests.AnInputBeyondItsLimit_CountsAtTheLimit` (a human's intelligence 18 + 6 counts as 18: 1),
     `ToHitTests.InputsBelow13_RoundTowardZero` (intelligence 11 is 0 and wisdom 9 is −1: −1, which also goes
     through the roll). All of `MeleeRollTests`, `CombatTickTests` and `DamagePathTests` pass unchanged.
4. **Typed and content-facing checks.** A typed Hitroll modifier compiles. A typed ToHit
   modifier fails compilation. The catalog identifies Hitroll as modifiable, ToHit as read-only
   and a misspelled key as unknown. Lookups and typed reads agree on identity.
   - Tests: `StatCatalogTests.AModifier_CompilesForHitroll_AndNotForToHit` (`new StatModifier<ToHit>(3)` is CS0311,
     naming ToHit), `StatCatalogTests.TheCatalog_TellsModifiableFromReadOnly_AndKnownFromUnknown` (`hitroll` and
     `strength` modifiable, `to_hit` read-only, `hitrol` null),
     `StatCatalogTests.ALookup_AndATypedRead_AreTheSameStat` (`Find("hitroll")` is `Hitroll.Key` and
     `typeof(Hitroll)`, `Read<Hitroll>` is an `Effective<Hitroll>`, and no key is listed twice).
5. **Broken declarations.** Compile isolated invalid fixtures for duplicate keys, a missing
   dependency, an unsupported calculation parameter and a dependency cycle. Assert build errors
   with stable diagnostic IDs, actionable names and source locations. Include the cycle path.
   Verify a valid multi-input calculation compiles and runs without manual wiring.
   - Tests, each checking the ID, the whole message, the file and the line:
     `StatGeneratorTests.TwoStatsWithOneKey_FailTheBuild_NamingBoth` (ESTAT001,
     `Stats 'Fortune' and 'Luck' both have the key 'luck'; give one of them another key`),
     `StatGeneratorTests.ACalculation_NeedingAStatThatDoesntExist_FailsTheBuild_AtItsParameter` (ESTAT002 at the
     parameter: `Fortune.Calculate needs 'Charm' (parameter 'charm'), which is not a stat; declare 'Charm' as a partial
     type implementing IStat, or remove the parameter`),
     `StatGeneratorTests.ACalculation_TakingSomethingElse_FailsTheBuild_AtThatParameter` (ESTAT003 at `int bonus`),
     `StatGeneratorTests.StatsDependingOnEachOther_FailTheBuild_WithTheCycle` (ESTAT004 at both:
     `Stat 'Fate' depends on itself: Fate -> Fortune -> Fate`, and the same from Fortune),
     `StatGeneratorTests.OtherDeclarationsThatCantBeWired_FailTheBuild` (ESTAT005 no way or two ways to a value,
     ESTAT006 a key that isn't a constant expression body or is written for the interface alone, ESTAT007 not a
     top-level, non-generic, non-file-local partial type, or derived from another stat, ESTAT008 a Calculate that isn't one static, non-generic method returning int, ESTAT009 a `Resolve` written by hand,
     even explicitly),
     `StatGeneratorTests.AKeySetWhileTheGameRuns_FailsTheBuild` (ESTAT006 for `Key { get; } = "luck"` set to
     `"hitroll"` in a static constructor), and
     `StatGeneratorTests.ACalculationOfSeveralStats_IsWiredWhenItBuilds` (Fortune from Luck 4 and Grace 5 is 13, and
     its generated `Resolve` reads both).
6. **Compatibility.** Keep existing `EffectiveStats`, progression, gear, affect expiry and melee
   tests passing. Run the full suite, compare failures against main, run `--validate` and smoke
   test server startup. Report results and show one generated call and one actual diagnostic
   in the review. No content or save edits required.
   - Tests, unchanged: all of `EffectiveStatsTests`, `MeleeRollTests`, `CombatTickTests`, `AffectTickTests`,
     `ExperienceServiceTests`, `StatCommandTests` and the bash tests, which read strength by location.
   - The full suite: 1327 tests, all passing but `LegacyImporterTests.ImportAsync_WritesObjectData`, which fails at
     `15a0d50` too (1293 of 1294 there). Build warnings are the same nine as there.
   - `--validate` exits 0 with no error; the server started in the worktree, logged no warning and listened.

The generated `Resolve` of ToHit, in `src/EliteMud.Application/obj/Debug/net11.0/generated/`:

```csharp
public static int Resolve(global::EliteMud.Application.Stats.StatReader stats, global::EliteMud.Game.ICombatant combatant) =>
    Calculate(
        stats.Read<global::EliteMud.Application.Stats.Strength>(combatant),
        stats.Read<global::EliteMud.Application.Stats.StrengthAdd>(combatant),
        stats.Read<global::EliteMud.Application.Stats.Hitroll>(combatant),
        stats.Read<global::EliteMud.Application.Stats.Intelligence>(combatant),
        stats.Read<global::EliteMud.Application.Stats.Wisdom>(combatant));
```

And the build, given a ToHit whose Calculate also takes `Effective<ToHit> previous`:

```
src/EliteMud.Application/Stats/ToHit.cs(9,29): error ESTAT004: Stat 'ToHit' depends on itself: ToHit -> ToHit
```

Players see the same combat, stats and progression. A developer adds a stat as one partial type and gets a build
error at that type, or its Calculate parameter, when it can't be wired.

## Not this time

- Replacing the whole `AffectLocation` enum, migrating saves or item formats, changing legacy
  import, changing game balance, or implementing Armor, Bless or Strength spell behaviour.
- A new builder syntax, editor, validator command, caching, a general formula engine, or a
  generator for commands or effects. Keep the existing effect registrations intact.

## What changed

- `EliteMud.Generators` (new, netstandard2.0, as the compiler needs): `StatGenerator`, an incremental source
  generator. It finds the concrete types in the compilation that implement `IStat`, reads each one's `Key` as a
  constant, and writes the stat's `Resolve` and a `StatCatalog` for the assembly, which holds the keys it read. The build errors are in
  `StatDiagnostics`, ESTAT001 to ESTAT009 (ESTAT010, the reserved key `none`, came with
  [intent 28](28-content-driven-damage.md)). Application takes it as an analyzer only
  (`OutputItemType="Analyzer" ReferenceOutputAssembly="false"`) and writes the generated files to its `obj` folder
  (`EmitCompilerGeneratedFiles`). Microsoft.CodeAnalysis is a private build-time package of the generator.
- Application, `Stats/`:
  - `IStat` (`static abstract Key`, and `Resolve`, which the generator writes), `IModifiableStat`
    (`Base(PlayerState)`, `Base(MobInstance)`, `Limit(value, combatant, rules)`), `IAdaptedStat`
    (`Read(LegacyReads, combatant)`) and `IStatContributions` (`Of<T>(combatant)`: a character's modifiers of a
    stat). A stat gets its value in exactly one way: a static `Calculate` taking
    `Effective<TStat>` parameters, `IModifiableStat` or `IAdaptedStat`.
  - `Effective<T>` (a stat's effective value), `StatModifier<T>` (only for an `IModifiableStat`) and `StatInfo` (key,
    type, modifiable), which the catalog lists.
  - `StatReader`: `Read<T>` calls `T.Resolve`; `Modified<T>` is the base plus every contribution once, then the stat's
    `Limit`; `Adapted<T>` calls `T.Read` with the `LegacyReads`.
  - `LegacyLocations`, the compatibility adapter: one list of the stats with a location code (Strength and Hitroll).
    As an `IStatContributions` it turns worn gear and active affects with a stat's code into that stat's modifiers;
    `TryRead` turns a read by code into the stat's typed read.
  - `LegacyReads`: intelligence, wisdom and exceptional strength, as `EffectiveStats` works them out.
  - The stats: `Strength` (player or mob base, 0 to the race's maximum, 25 for a mob or an unknown race), `Hitroll`
    (player or mob base, no limit), `StrengthAdd`, `Intelligence` and `Wisdom` (adapted), and `ToHit` (calculated, the
    formula above). Keys: `strength`, `hitroll`, `strength_add`, `intelligence`, `wisdom`, `to_hit`.
  - The generated `EliteMud.Application.StatCatalog`: `All`, and `Find(key)`, null for an unknown key.
- `EffectiveStats` makes the one `StatReader`, with `LegacyLocations` and any `contributions` it is given, and gives
  `Read<T>`. `Get` by `AffectLocation.Strength` or `AffectLocation.Hitroll` is `Read<Strength>` or `Read<Hitroll>`,
  through `LegacyLocations`; the rest is `ByLocation`, as before; their cases are gone from its base and limit
  switches, so strength's limits are only in `Strength`. The race maximum lookup is `AbilityMax(combatant, rules,
  ability)`, shared by `Strength` and the other abilities. `BuildRules` still makes the one `EffectiveStats` the
  services share; nothing else in composition changed.
- `MeleeRoll.Hits` passes `Read<ToHit>(attacker)` to the roll; its own `ToHit` is gone. Damage still reads strength
  by location, which is now `Strength`.
- Tests: `StatCompilation` builds test-only code with the generator, and the tests above. The test project
  references Microsoft.CodeAnalysis.CSharp and the generator as a library.

## Different on purpose

- Nothing a player sees. Strength and hitroll come out as before, for players and mobs, from every caller.
- Intelligence, Wisdom and StrengthAdd are listed as read-only in the catalog, though gear and affects change
  intelligence and wisdom: in this slice they are only inputs to ToHit, read the existing way.

## Left for later

- Content fields checked against the catalog at startup and in `--validate` (the keys and `Modifiable` are there for
  it).
- The other abilities, damroll, armor class, maximums and saves as stats of their own, and with them the rest of
  `EffectiveStats.Get`'s switches. Intelligence and Wisdom would then be modifiable.
- A stat is calculated or modifiable, not both. A stat that works out its base from other stats and also takes
  modifiers, such as a carry capacity from strength raised by gear, needs both at once.
- Content and items naming a stat by its key with a typed modifier, instead of a location code. Only tests attach
  typed modifiers yet; `LegacyLocations` goes once nothing carries a code.
- `LegacyReads` and the adapted stats go when Intelligence and Wisdom become stats of their own.
- The stat display (`score`, `StatCommand`) still sums gear and affect bonuses by location, for its breakdown.
- Damage's strength bonus (`StrengthApply.ToDamage`) and bash's could become calculated stats like ToHit.
