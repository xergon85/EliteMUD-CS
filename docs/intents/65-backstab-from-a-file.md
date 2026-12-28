# A skill has a list of checks, and backstab is made by its file

## Why

Backstab was the last attack skill with classes of its own: one for the formulas, one for how it is used and one for the
command. Half of its file was never read. And it wasn't legacy's. There, a thief who succeeds with the skill still has to get
the dagger through the armor, as with any other blow. In ours the skill roll was all there was, so Thor with skill 80 hit a
guard in full plate 80 times in 100, and armor meant nothing.

Now backstab is a file. Armor counts, players read legacy's texts, and any later skill can put the same checks together
without code.

## Shape

A skill's file has a list of checks. They are asked in order, and the first that fails makes the use a miss:

```
kick:      skill_roll ─────────────────> damage
backstab:  skill_roll ──> armor_roll ──> the weapon's damage, times a number
```

Legacy has the same two in a backstab: its own roll, and then `hit()`, the ordinary blow, with its roll against armor
(`do_backstab`, act.offensive.c:205-258). Its texts are number 315 in `lib/misc/messages`.

| Part | What it does |
|---|---|
| `ISkillCheck` | Whether one use gets past it, what being asked costs, and whether its user can learn from the miss it makes |
| `SkillRoll` | `skill_roll`: the formula in the file |
| `ArmorRoll` | `armor_roll`: `MeleeRoll`, as for every other blow |
| `SkillChecks` | Makes the checks a file lists: one line for each kind |
| `ContentSkill` | Has the bound checks and asks them in order. It doesn't know what any of them is |
| `ContentSkillAttack` | Hit or miss, the effects, the texts and the wait |
| `WeaponDamageEffect` | `weapon_damage`: what a blow with the weapon does, times a number |
| `Wielding` | What someone wields, in one hand or both: the same for a blow, for `wielding` and for `$p` |

`requires` and `checks` are two lists, since they fail in different ways:

| | When it fails | Costs |
|---|---|---|
| `requires` | A refusal: nothing happens | Nothing |
| `checks` | A miss: the fight starts | The wait |

What the fields take is in [the schema](../content-schema.md#a-skill-made-by-its-file).

## Choices

- **A list of checks,** chosen by the owner, who wanted to run them as a pipe without extra checks everywhere. An effect,
  `blow`, that rolled against armor itself was turned down: a miss was then decided in the middle of the effects, and `blow`
  had to be the last of them.
- **`requires` stays a list of its own,** also the owner's choice.
- **Each check is a class of its own,** and a new one doesn't change `ContentSkill`.
- **A check is named after what it rolls,** chosen by the owner: `skill_roll` and `armor_roll`, as `weapon_damage` is. Every
  check is a roll, so `roll` alone didn't say which one it was.
- **Skills have no `aliases`,** also chosen by the owner. Nothing in the game read the field, and bash's `b` never worked.
  `command` is the one word a skill can be typed as, and `bs` is gone: a short form is each player's own choice, made with
  `alias bs backstab`. That was decided for all commands before (`docs/plans/command-architecture.md`). A file that has `aliases` is told so, as for any unknown field.
- **Every skill asks for movement,** chosen by the owner, who remembered it from legacy: a rule for all of them, and nothing
  that a file has to say. A blow in the rounds keeps its own answer, "You pant for breath...".
- **A weapon for both hands is a wielded weapon,** for `wielding` as for a blow. Backstab still refuses one, since it asks for
  something worn at `Wield` first.
- **`checks` takes the place of `chance`,** so that there is one way to write it. Kick and bash each have one `skill_roll`, with
  the formula they had. Unfair fight, tail lash and pounce have no checks and always hit. A `trigger` keeps its `chance`: that says
  whether the skill happens at all.
- **A sleeper is in the formula.** `victimAsleep` is an input for a skill's chance. The armor roll always passes for someone
  asleep.
- **The checks alone say whether a skill hits.** Whether the user knows the skill was asked first before, and then a mage with
  a dagger couldn't backstab a sleeping orc, as they can in legacy. Without the skill the roll fails by itself. The exception
  is legacy's too: kick's chance counts the victim's armor, so anyone can kick someone whose armor class is 110 or more. Three
  mobs have that, among them the halfling (544).
- **A trigger still needs the skill.** `TriggerOrBlow` asks that. It also asks what the skill requires of the victim before it
  rolls: otherwise a mob whose victim is in a fight already would give up its blow for a backstab that is refused.
- **No dodge, parry or critical hit** for a backstab, as in legacy.
- **Getting better at a skill** follows its roll, also when the armor then stopped the blow, as in legacy. A skill without
  checks gets better when it hits. Whoever doesn't know the skill at all doesn't learn it by hitting a sleeper.
- **The damage number stays** after the attacker's and the victim's text, as for the other skills.
- **A check answers first and is paid for later.** A blow costs a player movement by the weapon's weight, but a formula that
  fails must cost nothing. So `MeleeRoll.Hits` has two halves, `Swing` for the cost and `Lands` for the roll. Other blows still
  use both at once.
- **The weapon's damage is worked out before the fight starts.** Starting it puts a sleeping player on their feet, and they
  would take less.

## Scenarios

1. Thor backstabs a guard and both checks pass. He does the weapon's damage times 1 below level 10, 2 from 10, 3 from 20, 4
   from 30 and 5 from 40. Attacker, victim and room read legacy's hit, with the weapon's name. The fight starts, and Thor waits
   three rounds.
2. The skill roll fails: the miss, 0 damage, the fight starts, three rounds. The armor isn't asked: no die is rolled for it.
3. The skill roll passes and the armor stops it: the same as 2 for all who read it, but Thor may get better at the skill.
4. A victim asleep is hit whatever both dice say, a mob or a player, and takes more for lying down: the position they had
   before the fight began counts.
5. A backstab that kills reads as legacy's kill, and then "The guard is dead!  R.I.P." and the death cry.
6. Someone who never learned it always misses a victim who is awake, and always hits one who is asleep. "You don't know how to
   backstab." is gone.
7. Refused, with nobody hurt, no fight and no wait, in this order: not standing (the usual text for the position, whoever is
   named), nobody by that name ("Backstab who?"), oneself, no weapon, not a stabbing weapon, the attack rules, a victim in a
   fight.
8. `kick` while sleeping, with nobody there to kick, says that you are asleep and not "Kick who?", since the shared command
   now asks the position first. That is legacy's order for every command.
9. Kick and bash without the skill always miss, except a kick at armor class 110 or more.
10. A file with an unknown kind of check, a `skill_roll` without a formula, a `chance` outside `checks`, a `command` but no
    `skill_roll`, an unknown `wielding`, or `$p` in a text of a skill that doesn't require a wielded weapon is reported at its
    place, and the skill is left out. So is a spell with `weapon_damage`.
11. Kick and bash hit as often, hurt as much and read the same as before, except for scenarios 8 and 9.
12. A skill with several effects on a hit does none of them when a check failed.
13. Two skills that ask for the same word are both left out.
14. A player without movement left who uses kick, bash, backstab, rescue or track is told "You are too exhausted.", and nothing
    happens: no fight, and no wait. The position comes before it, and whoever is named and what the skill requires after it.

## Tests

- `BackstabCommandTests`: scenarios 1 to 7, and that a weapon for both hands is refused.
- `KickCommandTests`: scenarios 8 and 9. With `BashCommandTests` and `ContentSkillTests`, scenario 11.
- `ContentSkillTests`: scenarios 10, 12 and 13, a skill with both checks that only a file makes, `wielding` with a weapon for
  both hands, and that a formula that fails costs no movement.
- `DamageSpellTests`: a spell with `weapon_damage`.
- `DamagePathTests`: a backstab ends as every other source of damage does.
- `EffectRuleTests`: the runner, the command and the reader still know no kind of effect.

What the earlier tests expected and no longer do, besides backstab's texts:

| Test | What changed, and why |
|---|---|
| `BackstabCommandTests` | Without the skill a backstab misses and starts the fight, instead of a refusal (scenario 6). The dice that hit show 20 and not 1, since a 1 never gets through armor |
| `DamagePathTests` | Backstab does its weapon's damage and not a formula's 50, since its file has no such formula |
| `DamageTypeContentTests` | `CanBackstab` is gone: the file says which weapon it takes |
| `ContentSkillTests`, `SkillMetadataLoaderTests`, `AbilityCatalogTests`, `FormulaCheckerTests`, `FormulaLimitInGameTests`, `KillExperienceIntegrationTests` | The chance is in `checks`, and is named `checks[0].chance` |
| `SkillMetadataRegistryTests`, `SkillFileTests`, `SkillMetadataLoaderTests`, `AbilityCatalogRuleTests` | Skills have no `aliases`, so nothing is looked up by one |
| `EffectCatalogTests`, `MeadowMendTests` | The kinds of effect include `weapon_damage` |

## Not this time

- Circle. It can have three checks: its own roll, backstab's and armor. When the first fails, legacy has other texts and starts
  no fight, so a check needs a miss of its own then.
- Being too exhausted for other commands than the skills, such as `kill`, `flee` and walking. Legacy asks it before every
  command that takes being on your feet (interpreter.c:965).
- Rescue and track still refuse whoever doesn't know them. Legacy's rescue lets anyone try.
- `mechanics`, which rescue, track, dodge and parry still use.
