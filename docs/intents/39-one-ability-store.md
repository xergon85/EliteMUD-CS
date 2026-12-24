# Everything a character knows, skills and spells, is kept and improved in one place

## Why

A character's skills and spells were stored, read, set and improved by two copies of
the same code. The rule for getting better by practice was written twice, so a change
to one could miss the other. Every command that handles both had to choose: an
administrator who gives Thor Track or Magic Missile needed one branch for each, and so
would every later command that grants or lists abilities. Someone adding such a command
should be able to say which ability it is and what to do with it, without asking what
kind it is.

## Shape

```csharp
public union AbilityId(SkillId, SpellId);

thor.SetProficiency(ability.Id, 75);      // skillset, next job
thor.GetProficiency(spell.Id);            // casting
thor.TryImprove(bashSkill.SkillId);       // bash
```

- `AbilityStore` holds the proficiencies and when each ability last improved, and owns
  the limit of 100 and the rule for improving. `PlayerState.Abilities` is a player's.
- A `SkillId` or a `SpellId` becomes an `AbilityId` by itself. Callers don't choose.
- `ICombatant` has `GetProficiency` and `TryImprove`, so combat, skills and casting ask
  players and mobs alike.
- Casting still takes a `SpellId` and a skill its `SkillId`. Neither can be given the
  other kind.

The kind matters only here:

| Where | Why |
|---|---|
| Casting a spell, using a skill | They are different actions |
| The `skills` and `spells` lists | Two lists, as in legacy |
| `CharacterMapper` | The save keeps its fields for skills and for spells |
| A mob | It knows every spell at 100% and no skill, as before |

The first two start from a typed ID, so only the last two ask an `AbilityId`.

## Choices

- **A union of the two IDs rather than one plain number.** Legacy has one table and only
  the number tells the kind. That is simpler, but the compiler could no longer stop Bash
  from being sent to the spell code. The owner wants spells and skills to stay distinct.
- **A union of the IDs rather than of the whole skill and spell.** The journal's first
  idea was a union of the domain objects. Planned abilities may have no such object, and
  179 of 199 were planned. The catalogue entries differ only in their ID.
- **One store rather than a shared method over two.** A shared method would still choose
  between two stores for every operation. The owner wants it as universal as possible,
  without special cases everywhere.
- **Its own job, before `skillset`.** Nothing changes for players here, so a mistake is
  easier to see than among a new command's changes.
- **The store is a class of its own,** a step in #81, which plans one for players and
  mobs both. Mobs don't get one in this job.
- **The existing tests keep the old names.** Helpers in the test project
  (`OldAbilityNames`) pass `GetSkill`, `SetSpell` and the rest on to the store, so the
  tests that prove nothing changed stay as they are. New tests use the new methods.
- **An empty `AbilityId` throws,** also when it is only read. `AbilityId.ThrowIfEmpty`
  decides it for the store and for mobs. Reading it as 0% would hide the mistake.
- **No `HasSkill` or `HasSpell`.** Dodge and Parry ask for a proficiency of 0, as the
  other skills already did.

## Tests

- `AbilityStoreTests`: the limits, the rule for improving, skill 333 beside spell 333,
  the empty ID and mobs.
- `AbilityStoreSaveTests`: the stored fields and the order of their entries.
- `AbilityStoreRuleTests`: no separate skill or spell version of the methods, and nobody
  else asks for the kind.

## Not this time

`skillset` and the lookup by name, checking for clashes between skills and spells in
content, skills for mobs, moving other parts of #81, what happens to a damaged entry in
a save, tidying `CharacterMapper`, the order of Dodge and Parry, and new ability
behaviour.
