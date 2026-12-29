# Circle is a file that uses backstab

## Why

Thor is a thief in the middle of a fight, and backstab is no use to him, because the orc faces him. Legacy has `circle`: get
around behind the orc, and stab. Ours was planned and did nothing. Nine mobs have it as a trigger, among them the Vampire
Dragonlord, and gave an ordinary blow instead.

A circle that works is a whole backstab, with its rolls, its damage and its texts. Now circle's file says so in one line, and
any other skill can use a skill the same way.

Legacy: `do_circle`, act.offensive.c:262, rolls the skill and then does what `do_backstab` does.

## Shape

Using a skill has the two steps effects have: work everything out, and then do it.

```
circle.Prepare ── skill_roll fails ──> circle's miss
       │
       └─ passes ──> backstab.Prepare ── skill_roll or armor_roll fails ──> backstab's miss
                            └─ both pass ──> weapon_damage worked out

circle.Apply ──> circle's hit is read ──> backstab.Apply, with its own texts
```

| Part | What it does |
|---|---|
| `ContentSkillAttack.Use` | What typing or triggering does: what it requires, `Prepare`, `Apply`, the wait |
| `ContentSkillAttack.Prepare` | Asks the checks and works out the effects. Nothing has happened after it |
| `PreparedUse` | One use, worked out. Applied once: it pays, starts the fight, hurts, tells, and may teach |
| `UseSkillEffect` | `use_skill`: prepares the other skill when it is prepared, and applies it when it is applied |
| `SkillReference` | The skill an effect names, and where in the file |
| `SkillRegistry` | Checks the names once every skill is bound |

The code that runs skills doesn't know that one skill uses another, and backstab's file doesn't know of circle. What the fields
take is in [the schema](../content-schema.md#a-skill-made-by-its-file).

## Choices

- **Circle uses backstab,** chosen by the owner, and doesn't repeat it. It is an effect, and not `"extends"`.
- **What the used skill requires, its position and its wait are left out.** Circle has its own. So someone in a fight can be
  circled, and a weapon for both hands will do.
- **Both texts are read, and both skills can get better.**
- **A skill that is used can't use another itself.**
- **`missStartsFight`** is true when it isn't written. With false a miss is the text and nothing else: no fight, no 0 damage,
  and nobody flees or bleeds. The wait is still paid.
- **A hit needn't have a text for the victim.** The attacker's and the room's are still required, and so is every text of a
  miss.
- **`onNobody` is optional,** as `onYourself` is. Without it "Kick who?" is made from the word.
- **The effect tells its skill's hit first,** as `damage` does, and then what the other skill told. After a miss the miss has been
  told already, so there it tells only the other's.

## Scenarios

1. Thor fights an orc and types `circle`, and all three rolls pass. He reads "You easily circle around the orc.", and then
   backstab's hit with the dagger's name and the damage. A player who is the victim reads only the stab. The room reads both.
   Thor waits two rounds.
2. Circle's roll fails: only its miss is read, there is no damage, and he waits two rounds. Neither backstab's roll nor the
   armor's is made.
3. Circle works, and backstab's roll fails or the armor stops it: circle's hit, and then backstab's miss.
4. Thor stands and circles an orc who isn't fighting, and fails: the text and two rounds, and no fight. When it works, the
   fight starts with the stab.
5. `circle orc` takes the one he names, also when he fights someone else. Without a name it is his opponent. Without either:
   "Circle around whom?"
6. An orc who fights Runa can be circled by Thor, though not backstabbed.
7. Someone asleep is always hit by all three, and takes more for lying down, also a player whom the fight would have put on
   their feet.
8. Someone who knows circle but not backstab gets around, and then misses whoever is awake.
9. Circle and backstab each get better by their own roll, in the same use.
10. A stab that kills reads as circle's hit, backstab's kill, "The orc is dead!  R.I.P." and the death cry.
11. Refused without a wait, in this order: sitting or lower, no movement ("You are too exhausted."), nobody to circle, oneself,
    no stabbing weapon ("You have to wield a piercing weapon."), the attack rules. A stabbing weapon for both hands will do.
12. A mob with circle as a trigger, that knows it and wields a stabbing weapon, circles instead of giving a blow. Without the
    weapon or the skill it gives its blow.
13. A formula that fails in backstab hurts nobody, costs nothing and shows no text of circle's.
14. Reported at its place, with the skill left out: a `use_skill` with a skill that doesn't exist, isn't active, has no
    `onHit`, uses a skill itself, or is the same skill. So is a spell with `use_skill`.
15. When backstab is left out for a mistake in its file, circle is too, and the report says why. Circle then asks for no word
    either, so it can't take a skill that works down with it.
16. Backstab, kick, bash, unfair fight, tail lash and pounce do and read as before.

## Tests

- `CircleCommandTests`: scenarios 1 to 11 and 13.
- `MobTriggerTests`: scenario 12, with a guard, and with the real soulhunter and Vampire Dragonlord given a dagger.
- `ContentSkillTests`: scenarios 14 and 15, another skill that uses kick on a hit and on a miss, and a miss that starts no fight.
- `DamageSpellTests`: a spell with `use_skill`.
- `EffectRuleTests`: the runner, the command and the reader still know no kind of effect.
- Scenario 16: the tests of those skills, unchanged.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `MobTriggerTests`, `CombatRoundPassTests`, `HelpersTests` | Their made-up skills had circle's number, and now have disarm's (345), which is still planned |
| `SkillFileTests`, `LegacyAbilityInventoryTests`, `SkillMetadataLoaderTests`, `SkillMetadataRegistryTests` | One more skill is active, and one fewer is planned |
| `SkillFileTests` | The broken requirement is in circle's file: in backstab's it would leave circle out as well |
| `ContentSkillTests` | Circle has a word too |
| `FormulaCheckerTests` | Reads the skills with their slugs, which circle finds backstab by |
| `EffectCatalogTests`, `MeadowMendTests` | The kinds of effect include `use_skill` |

## Not this time

- Which classes learn circle.
- Disarm and claw.
