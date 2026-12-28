# A skill file says only what the game reads

## Why

Whoever writes a new skill copies an old one, and got fields that looked important and did nothing. `skillgainCooldown` said 0
for second attack, but it could still get better only once a minute, by a number in the code. Rescue listed its position and
its effect under `mechanics`, and the code had both written out itself. The owner found it while reviewing backstab: nobody
could tell what counts, and circle would have got the same rows.

Now a field that is in a skill file does something, or is the skill's description. The exceptions are under *Not this time*.

## Shape

| Field | Skills that had it | What read it | Now |
|---|---|---|---|
| `type`, `category` | 14 | Nothing | Gone |
| `skillgainCooldown` | 14 | Nothing. The minute is `CombatConstants.SkillgainCooldownSeconds` | Gone |
| `minimumLevel` | 14, always 1 | Dodge and parry, which refused whoever was below it | Gone, and the check with it |
| `mechanics.requirements`, `mechanics.effects` | 4 and 3 | Nothing | Gone |
| `mechanics.damageFormula`, `mechanics.damageMultiplierFormula` | None since backstab | Nothing | Gone |
| `description` | 14 | Nothing yet | Stays, for the skill's help text |

The loader reports a field that it doesn't know, and leaves the skill out. It no longer reads these, so a file that has one is
told so, and they can't come back by being copied.

## Choices

- **Removed and not put to use,** chosen by the owner.
- **Dodge and parry don't ask for a level,** as in legacy. The plan said that nobody read `minimumLevel`, but these two
  did. Legacy has no such rule: parry asks for a shield and the skill, and dodge only for the skill (fight.c:1523 and 1537). So
  whoever knows the skill can use it, whatever their level. Nobody in the game notices today: players start at level 1, and
  the mobs of level 0 know neither skill, since their class gives it by their level.
- **`description` stays,** chosen by the owner, for the help text when skills get one. It is read from `SkillMetadata`.
  `ISkillHandler` and `IPassiveSkillHandler` had a copy each that nobody asked for, and lost it.
- **An old field is an error,** and not a warning, as for any other unknown field.

## Scenarios

1. Every skill does, costs and reads the same as before, for players and mobs.
2. A skill file with `type`, `category`, `skillgainCooldown` or `minimumLevel` is reported with its place ("isn't a field of a
   skill"), and the skill is left out. The same for the four under `mechanics` ("isn't a field of skill mechanics").
3. No file in `content/rules/skills` has any of them, and `--validate` finds no errors.
4. A skill's description is loaded, and `SkillMetadata` has it.
5. A skill still gets better at most once a minute.
6. Someone of level 0 who knows dodge can dodge, and with a shield parry if they know that.

## Tests

- `SkillFileTests.AFieldThatNothingUses_IsAnErrorAtItsPlace_AndLeavesTheSkillOut`: scenario 2, each of the eight.
- `SkillFileTests.TheShippedSkills_AreOneFileEach_AtVersion1_AndKeepTheirLegacyIds`: scenarios 3 and 4. No shipped file has a
  finding, and an old field would be one.
- `SkillMetadataLoaderTests`: scenario 4 for kick, backstab and dodge, in place of their type, category, level and cooldown.
- `AbilityStoreTests.WithinTheCooldown_ItDoesntImprove_AndAfterItDoes`: scenario 5, as before.
- `DodgeSkillTests.Defense_IsForAnyLevel`: scenario 6, and that a parry still takes a shield.
- The tests of each skill are unchanged, for scenario 1. No test covered the level check of dodge and parry.

## Not this time

- `classRestrictions`. The owner doesn't want them in the skill files. The lists hold legacy's levels and limits, so they move
  into the class files, as the next job (`docs/plans/class-training.md`).
- Spells. `type` and `school` look unused there too, and `minimumLevel` goes with the class lists by that plan.
- `mechanics.note`, a comment about where in legacy a formula comes from.
- The four extra attacks' `activationFormula`. It is checked but not used: the round has the same rolls in code. It goes when
  the extra attacks are made from content (#33).
- `waitStateRounds` in rescue's and track's files. The code has the same numbers, 2 and 1, and doesn't read the file.
