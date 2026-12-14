# Content-driven spells, effects and affects

_Living design notes · Updated 14 December 2026 · Implementation checked at `15a0d50` (PR #178)_

## Pick up here

**[Meadow Mend merged](https://github.com/xergon85/EliteMUD-CS/pull/178).** Cure Light and Cure
Critic now share one heal effect. The [completed job](https://github.com/xergon85/EliteMUD-CS/blob/15a0d50e49a143e1df3757ab573a112ca1805af8/docs/intents/20-meadow-mend.md)
shows how a builder can add Meadow Mend without recompiling. The production file still has seven spells.

**Next question — can half of Bless wear off?** Compare [Armor and Bless](#armor-and-bless).
Decide what expires together before choosing how to describe a lasting affect in content.

**Review lesson.** Name the types that must stay independent of concrete mechanics in each job.
The first build met the gameplay scenarios but still needed changes to casting for each new effect.
Keep the [architecture test](#meadow-mend-branch-review) alongside the player-facing examples.

## Decisions to carry forward

- **Keep the originating skill or spell available for messages.** Two abilities can produce the
  same effect and use different wording. A shared mechanic alone cannot select the right lines.
- **Separate definition, concrete effect and typed handler.** The definition holds the builder's
  formula. Evaluating it for this use produces an immutable instruction such as `Heal(7)`.
  `HealHandler` applies that amount to the target within the HP cap. It needs no Lua or casting level.
  Keep the parts of a mechanic easy to find together, as with command metadata and execution.
- **Effects describe themselves.** Each mechanic declares its stable name, purpose, parameters and
  formula inputs once. Validation, builder help and a future editor should read the same declaration.
  Keep mechanics modular and catch wiring mistakes at compile time where possible.
- **Compose ordinary spells from named effects in content.** Builders choose the operations and
  their order. Lua formulas supply values. The engine implements each operation once. Legacy Heal
  gives us a reason to express a sequence even though Meadow Mend only needs one effect.
  We chose the explicit `effects` format for the first job so builders can name the mechanic directly.
  Supporting sequences is a later job.
- **Separate activation, magic execution and effects.** Activation supplies the level and target.
  Casting owns knowledge, concentration and mana. Drinking a potion invokes the same spell at the
  item's level. Shared magic rules apply to both. A nonmagical skill can reuse healing directly.
  See the [no-magic room example](#where-casting-and-drinking-meet).
- **A number identifies a spell.** Content defines it, the engine determines whether it can run, and a
  character remembers proficiency separately. A rename preserves knowledge. Class content should own
  teaching and proficiency rules. Granting a spell for testing tells us nothing about who can learn it.
- **Keep readable definitions with unsupported mechanics.** Warn builders with the number, name and reason.
  Let the rest of the world load. Exclude the spell from casting and `setspell`. Preserve existing knowledge.
- **Builders reuse mechanics.** Ordinary spells and supported combinations belong in content. New mechanics
  can require code. Builders edit formulas for balance. The engine enforces rules such as HP caps and the
  existing `Attack` requirements for hostile actions.
- **Share behaviour across spells, skills and items, starting with spells.** Preserve source identity
  for messages, expiry and diagnostics. A mechanic needs the relevant source, target and level. It can
  work without knowing a particular spell number.

## What we mean by effect and affect

| Concept | Question | Example |
|---|---|---|
| Activation | What did someone do, and was it allowed? | Cast Armor, read a scroll, put on a helmet |
| Effect | What happens when it succeeds? | Restore HP, apply Armor, remove blindness |
| Affect | What condition remains, and when does it end? | Armor modifies armor class until it expires |

Healing changes HP immediately. There is nothing to tick. Casting Armor applies an affect whose modifier
continues to matter after the cast. Cure Blindness removes an affect.

### Armor and Bless

**Exploration, 14 December 2026.** Armor changes armor class by −20 for 24 game hours. Bless
adds 2 to hitroll and 5 to the saving throw against magic for 6 game hours. That save is a
different stat from magic resistance. Both spells tell the recipient once when applied.

**Two possible models for Bless.** Each starts with the same bonuses. The difference becomes
visible when a spell is renewed, partially removed or expires.

```mermaid
flowchart TD
    A["A · One timed Bless"] --> Timer["One duration and wear-off message"]
    Timer --> Hit["Hitroll +2"]
    Timer --> Save["Saving magic +5"]
    B["B · Two timed modifiers from Bless"] --> Left["Hitroll +2 with its own timer"]
    B --> Right["Saving magic +5 with its own timer"]
```

In C# at `15a0d50`, `BlessSpell` evaluates duration once and creates two `Affect` records.
`AffectsCommand` displays each separately. `AffectList.Add` replaces both on a recast.
`GameTickService.ProcessAffects` groups simultaneous expirations by type for one message.
Zero is the final active hour, so a fresh duration of 6 expires on the seventh tick.

**Recast with 2 hours showing on both bonuses.** The counters immediately after casting differ.

| Implementation | Hitroll | Saving magic |
|---|---:|---:|
| Current C# replaces both | 6 | 6 |
| Surviving C code, traced by hand | 4 | 3 |
| One shared timer, if we average once | 4 | 4 |

In `magic.c:534–544`, Bless reuses the same structure for both calls to `affect_join`.
`handler.c:421–449` updates the incoming duration in place when spell number and stat match.
The first average is (6 + 2) / 2 = 4. The next starts at 4 and gives (4 + 2) / 2 = 3.
This explains the split in that source. Whether players experienced it or want it is open.

**Design test.** Imagine copying Bless under a fresh spell number with different bonuses.
Can the original expire without removing the copy? Today `AffectType` controls replacement,
display and removal. Its Armor and Bless values (15 and 16) differ from the spell IDs (1 and 3).
`CharacterMapper` saves those affect types. Preserve old saves when exploring source identity.

**Proposal.** One apply-affect operation could attach one timed condition with one or several
modifiers. Armor and Bless would both fit the current one-effect limit. The timer policy on
recast is a separate choice. Keep the existing casting boundary and test on players and mobs.

### One healing operation, several spells

**Agreed direction.** Read each row from left to right. The arrows show execution order.

```mermaid
flowchart LR
    Mend["Meadow Mend"] --> Seven["Restore HP · 7"]
    Light["Cure Light"] --> LightRoll["Restore HP · 1d8 + 1 + floor(level / 16)"]
    Critic["Cure Critic"] --> CriticRoll["Restore HP · 3d8 + 3"]
    Full["Heal"] --> Clear["Remove blindness"] --> BigRoll["Restore HP · 100 + 3d8"]
```

**First step.** Move the two cures' formulas into the same `heal` effect a builder would use
for Meadow Mend. Keep the existing spells' messages, costs and identities. Check
the whole definition before making it available. Until removal is supported, legacy Heal must stay
unavailable even though the engine understands the HP restoration part.

### Two ways to share behaviour

**Agreed spell reuse and proposed equipment behaviour.** A potion and a scroll can reuse the whole
spell. A helmet and a spell can grant the same ability while keeping separate lifetimes.

```mermaid
flowchart TD
    Cast["Cast Meadow Mend"] -->|Caster level| Mend["Meadow Mend"]
    Potion["Drink potion"] -->|Item level| Mend
    Scroll["Read scroll"] -->|Item level| Mend
    Mend --> Heal["Restore HP up to the target's maximum"]

    Sight["Cast Infravision"] --> Timed["Timed affect"]
    Timed -->|Until expiry or removal| Vision["Can see in the dark"]
    Helmet["Equip enchanted helmet"] -->|While worn| Vision
```

**Invoke the same spell.** Legacy potions and scrolls reference up to three spells and supply an item
level. A potion targets the drinker. A scroll can target someone else. A change to Meadow Mend's formula
should reach both without copying the formula into either item.

**Contribute the same property.** Imagine wearing a helmet that grants Infravision while a timed
Infravision spell is active. Vision cares whether the character can see in the dark. Taking off the helmet
should leave the spell working. Letting the spell expire first should leave the helmet working. This is
a proposed overlap test. Equipment needn't cast a spell to provide a property.

Sanctuary illustrates the direction we favour. Combat can use a damage reduction property while the
affect retains the name Sanctuary for display and removal. A weaker protection could reuse that property.
How reductions combine and which sources can be dispelled are open. A percentage alone doesn't specify
rounding or where reduction happens in damage resolution.

### Where casting and drinking meet

**Agreed 14 December 2026.** Let the activation supply the level. Change Meadow Mend's
test formula from `return 7` to `return level` so we can tell which level it used. Start each example
at 50/100 HP.

| Action | Level passed to the spell | Result in an ordinary room |
|---|---|---|
| Level 20 character successfully casts on self | 20 from the caster | 70 HP |
| Same character drinks a level 5 potion | 5 from the potion | 55 HP, even with no spell knowledge |

In legacy `spell_parser.c`, casting checks concentration and passes the character's level (866–879).
Drinking supplies the item level and targets the drinker (629–646). Both reach `call_magic` (401–412),
which blocks magic in a no-magic room. The potion is consumed even when the magic fails.

```mermaid
flowchart TD
    Cast["Cast on self"] --> Check["Check knowledge, mana and concentration"]
    Check -->|Success, level 20| Magic{"Does the room allow magic?"}
    Drink["Drink and consume potion"] -->|Level 5| Magic
    Magic -->|Yes| Formula["Evaluate Meadow Mend at the supplied level"]
    Magic -->|No| Fizzle["Fizzle without healing"]
    Formula --> Heal["Restore HP up to maximum"]
    Aid["Possible nonmagical First Aid skill"] -.->|Amount| Heal
```

If a potion calls healing directly, it bypasses the room check. If it goes through the full cast,
it inherits a proficiency roll and mana cost. Sharing spell execution after activation preserves both
legacy cases. The healing operation itself only needs the target and amount to change HP.

### Who executes a heal?

**Chosen direction — typed effect handlers.** Each spell supplies its own amount formula.
The handler can change how HP restoration works in one place, independently of spell identity.

```mermaid
flowchart LR
    Mend["Meadow Mend · return 7"] --> Evaluate["Evaluate for this cast"]
    Evaluate --> Fixed["Heal(7)"]
    Fixed --> Handler["HealHandler"]
    Handler --> HP["98 of 100 HP becomes 100"]
```

Cure Light rolls fresh dice on each successful cast. A skill can supply a calculated amount directly.
Legacy Drain Life uses one damage roll twice. A roll of 80 grants the caster 20 HP before the victim's
save, even if the victim ultimately loses only 40. Sharing that roll is a future design test.
Legacy adds HP directly here (`magic.c:296–300`), so check its cap behaviour before reusing ordinary healing.

We considered direct calls from spell execution and a central switch over effect kinds. A typed
handler keeps each mechanic's dependencies local. The command precedent is `[Command]` metadata
beside an `ICommand` implementation. Effects also carry builder-supplied values that vary per spell.

### Meadow Mend branch review

At `355ca10`, `HealHandler` owns the HP change. The old healing branch in `SpellCasting.Help`
remains. Casting now takes a `HealHandler`, calls `ISpellHandler.HealAt` and formats the healing
messages. `EffectSpell` knows the amount parameter, validation and formula for healing.

**Merged in #178.** When loading content, bind the effect kind to a typed implementation.
After a successful cast, pass the actor, target and level to the prepared operation. Keep the
spell identity available to the message code. Only the effect implementation needs the heal handler.

```mermaid
flowchart LR
    Cast["SpellCasting"] --> Run["Run the bound helpful effect"]
    Run --> Heal["Evaluate amount and apply HealHandler"]
    Heal --> Result["Actual HP restored"]
    Result --> Text["Spell messages"]
    Source["Source spell"] --> Text
```

Test the boundary with an imagined restore-movement effect. Adding it should require its own
definition, handler, registration and wording, with no new method on `ISpellHandler` or branch in
`SpellCasting`. Keep hostile execution behind `Attack`. This example adds no second production effect.

**Verified in #178.** Explicit registration pairs typed instances. Binding attaches the handler.
The test-only `test-mark` uses `value` instead of `amount`, casts through the command and produces
a typed result alongside messages. `EffectRuleTests.Casting_KnowsNoKindOfEffect` guards
`SpellCasting`, `ISpellHandler`, `EffectSpell` and `CastCommand` against concrete effect dependencies. Old `Self` heals keep the `meadow mend.healingFormula` diagnostic path.
Conflicting definitions stay inspectable and unavailable.

### Gear swapping between ticks

The owner recalls building sets around tick timing. Wear the regen kit for its high HP and mana
maxima at the tick. Switch to damage or armor class gear, cast or attack, then put the regen kit
back on before the next tick. **110/100 HP is a valid state.** An ordinary gear change must preserve
current HP and mana even when it lowers their maxima (`handler.c:154–156,975–993`).

| At 110/100 HP | Surviving C source | Merged at `15a0d50` |
|---|---|---|
| Stay in the damage kit through a normal regen tick | HP falls to 100. Mana also caps at its current maximum (`limits.c:591–594`). | Both stay above their maxima if already over them (`RegenerationService.cs:109–120`). |
| Receive a seven-point cure before switching back | HP falls to 100 (`magic.c:461`). The full-health message uses final HP (`magic.c:478,488`). | HP stays at 110. Both `Healed.Restored` and the message report zero. |

**Agreed legacy gameplay target.** The owner confirmed these outcomes for a seven-point heal.
Cap the gain at the missing HP. Preserve any excess from gear swapping. This follows the remembered
live game and deliberately differs from the surviving C calculation at `magic.c:461` when above
maximum. Regeneration timing remains a separate question.

| Before | After | HP restored |
|---|---|---:|
| 50/100 | 57/100 | 7 |
| 98/100 | 100/100 | 2 |
| 100/100 | 100/100 | 0 |
| 110/100 | 110/100 | 0 |

### Healing messages

Legacy Cure Light uses different lines for self and other, partial and full healing, and each
audience (`lib/misc/messages:762–771`, selected in `magic.c:470–495`). Quick Fix and Flesh Restore
borrow Cure Light's lines while retaining their own identities (`magic.c:442–455`).

**Future message design.** The merged handler reports the actual gain. Choosing legacy full-health
lines would also require knowing whether the target ended at maximum HP.
The caller still knows the source, actor and target. Combine those facts when choosing the message.

```mermaid
flowchart TD
    Source["Skill or spell"] --> Words["Own or shared messages"]
    Words --> Select["Select wording"]
    Result["Healing result · actual gain and full health"] --> Select
    Audience["Actor, target and audience"] --> Select
    Select --> Render["Render for each recipient"]
```

Both 50 → 57 and 93 → 100 restore seven points. Only the second uses the full-health line.
98 → 100 restores two and also uses that line. A builder might override only Meadow Mend's
full-health line for the recipient. Existing C# cures can keep their current wording while we
decide how to represent shared messages and overrides.

### Later — combat numbers and telemetry

Keep the skill or spell's normal wording and append a number such as `[100]` to the combat log
each round. At `f672730`, `SpellCasting.Damage` already appends the damage outcome to individual
spell hits. For a round with hits of 60 and 40, decide later whether to show `[60]` and `[40]`
on the individual lines or `[100]` for the round.

Structured outcomes could also support combat and healing telemetry. For example, Meadow Mend
at 98/100 HP requested seven and restored two. Keep the source and those quantities distinguishable
without parsing player messages. Telemetry and combat log changes are outside the first job.

### How does the engine find effects?

**Option A shipped.** `GameEffects.Catalog` pairs each effect kind with a handler through
`.Add(new HealEffect(), new HealHandler(stats))`. Startup and `--validate` use the same catalog.
The five class-based spells still use reflection. Adding another cure requires only content.

```mermaid
flowchart TD
    Explicit["A · Shipped · Explicit registration"] --> Catalog["Available effects"]
    Scan["B · Alternative · Runtime discovery"] -.-> Catalog
    Generate["C · Alternative · Source generation"] -.-> Catalog
    Catalog --> Loader["Validate and bind spell definitions"]
    Catalog --> Editor["Future editor lists effects and inputs"]
    Loader --> Cast["Cast using the bound operation"]
```

`HealEffect.Amount` is a required `NumberFormula<LevelInputs>`. The same declaration supports
validation and evaluation. The catalog pairs the handler at load time. The cast supplies the level.

| Mistake | Detection |
|---|---|
| Mismatched kind and handler | C# compiler checks both instruction and result types |
| Duplicate kind | Startup fails when registering the second entry |
| Unknown kind, missing amount or unexpected field | Binding reports a problem and leaves that spell unavailable |
| Broken Lua on a supported spell | Formula checks fail startup and report the location in `--validate` |

## What the merged game does

`SpellRegistry.Find` resolves numbers and prefixes among playable spells for both `cast` and
`setspell`. The lowest playable number wins. `spells` still shows a known spell if its definition
exists but is unavailable. A missing definition stays out of the list.

The [SpellId job](https://github.com/xergon85/EliteMUD-CS/pull/177) fixed persistence. Save and reload
preserve 80% and the last gain time even with the definition absent. Old save names still resolve.
A saved 150% loads with a warning and saves at 100%. The earlier experiment at `8fd810b` predates this fix.
999 is only a fixture. Permanent number allocation remains open.

## First job — a builder can cast Meadow Mend

**Completed in #178.** A builder copies the converted
Cure Light into test content, changes the ID and name, and edits the amount. Relevant fields only:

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

Version 2 moves both cures to `effects[0].amount` with their existing formulas. The loader
adapts version 1 `mechanics.healingFormula`, retaining its diagnostic location. An adapted heal
can target `Self` or `SingleAlly`. New effects require `SingleAlly`. See the [content schema](../content-schema.md).

| Builder experiment | Expected result |
|---|---|
| Copy Cure Light as 999, name it Meadow Mend and set the formula to `return 7`. | Grant by ID, cast by name. A successful cast takes 50/100 to 57, costs eight mana and imposes one round of wait. |
| Cast by number at an ally with 98/100 HP. | The ally reaches 100. The message names Meadow Mend and reports two HP restored. |
| Cast at an ally with 110/100 HP after a gear swap. | The ally keeps 110 HP. The result and message report zero restored. |
| Change only the formula to `return 12` and reload the content. | The same successful cast from 50 reaches 62 without recompiling. |
| Change `kind` to an unsupported name. | Retain the definition and warn with its ID, name and reason. Cure Light still works. |
| Append a second effect, even another `heal`. | Mark the entire definition unavailable with a diagnostic. Never execute just the first effect. |
| Restore the simple cure after saving and reloading while unavailable. | The character still has the original 80% and last gain time before the next cast. |

**Builder details.** Write `"amount": "return 7"`. A bare numeric `7` becomes invalid Lua and
stops startup. An explicit `"effects": null` currently behaves like an omitted field and can fall
back to the old format. The Factory parked both cases for later discussion.

Defer item activation, new message formats, telemetry and source generation. Add damage, applying
affects and removing affects in separate jobs. Use legacy Heal to test ordered execution later.

## Legacy examples to revisit when needed

| Example | Design pressure | Indexed C source |
|---|---|---|
| Cure Light, Cure Critic, Quick Fix | Same HP cap, different formulas. Quick Fix reuses Cure Light messages. | `magic.c:415` |
| Heal | Removes blindness before restoring HP. | `spell_parser.c:443–453`, `magic.c:848` |
| Chill Touch | Damage and a strength penalty with its own save and resistance rules. | `magic.c:159,513` |
| Drain Life | Caster gains a quarter of rolled damage, capped at 75, before final damage resolution. | `magic.c:296` |
| Group Heal | Charges per recipient and calls healing before blindness removal. | `magic.c:53` |
| Scrolls and potions | Item level and spell references enter shared magic execution. | `spell_parser.c:602–646` |
| Equipment | Stat modifiers and while-worn flags have distinct removal paths. | `handler.c:922–991` |

## Keeping this useful

Update **Pick up here** when the discussion moves on. Move resolved questions into decisions with the
example that settled them. When implementation catches up, update the revision and link the completed job.
Add or revise a Mermaid diagram when a choice is easier to compare visually. Label proposals, open
alternatives and implemented behaviour. When a choice is settled, mark the selected path and record why.
Keep sketches separate from the [content schema](../content-schema.md).
