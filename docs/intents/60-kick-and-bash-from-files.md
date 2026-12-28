# Kick and bash are made by their files, as spells are

## Why

A spell is a file that says what it does, made of effects the game knows. A skill was two classes. Kick had `KickSkill` and
`KickSkillExecutor`, and bash had two of its own with the same steps written again: may they, does it hit, the damage, the
texts, the wait, does the skill improve. 77 of legacy's skills aren't built yet, and those that are used as attacks would each
be two more classes (#71).

Now kick and bash have no classes. Their files say what they do, and one runner uses them. The next skill that only does what
these two do, such as a new kind of kick, is a file.

## Shape

What a file says is in [the schema](../content-schema.md#a-skill-made-by-its-file). One runner uses it, whoever starts it:

```
"kick orc", the shared command ──┐
"bash orc", its own command    ──┼──> can they? ──> chance ──> onHit, or 0 damage and onMiss ──> texts, improve, wait
a trigger                      ──┘
```

| What | Where |
|---|---|
| Reading the file | `ContentLoader.SkillUse` |
| The skill, bound to its effects once | `ContentSkill`, made by `SkillRegistry` |
| Using it | `ContentSkillAttack` |
| Typing it | `AttackSkillCommand`, and `BashCommand` for bash |
| The effects | `damage`, as for spells, and the new `fall` and `wait` |

Legacy's rules are in `do_kick` (act.offensive.c:649-689) and `do_bash` (550-583), and its texts in `lib/misc/messages`.

## Choices

- **Skills are composed from content, as spells are,** chosen by the owner. A small class for each skill, with the shared
  parts in a base class, was turned down: it still ends in a hundred classes.
- **Magic resistance has to be asked for.** `damage` has `"resistedBy": "magic"`, and the five damage spells say it. Without
  it nobody resists, so an orc can't resist a kick with magic. `save` can be left out too, and is then `none`.
- **The fall belongs to the damage** (`fallsTo`), and isn't an effect after it. As an effect of its own, a badly hurt Runa
  would flee before she lands on the ground.
- **A miss is an attack for 0 damage** and starts the fight, without the file saying so. `onMiss` comes after it.
- **A hit starts the fight too,** whatever its effects are, chosen by the owner. A skill that only knocks down and delays an
  idle orc starts a fight, and the orc loses its passes and then gets up by itself. The fight starts before the effects, since
  only someone in a fight loses passes. Damage after it is the same attack, not a second one.
- **An effect on a victim who has died or left isn't applied,** after a hit and after a miss. One on the attacker is: whoever
  misses a bash falls, also if the victim fled from it. The effect says which it is (`EffectKind.OnTarget`).
- **`fall` and `wait` are only for skills** (`EffectKind.ForSkillsOnly`). Casting a spell doesn't start a fight before its
  effect and has no texts for these, so an idle orc would be stunned with nothing to get it up. In a spell they are an error.
- **Everything is worked out before anything happens.** A formula that fails knocks nobody down, hurts nobody and costs no
  wait. It is logged, as for a spell.
- **Legacy's texts,** chosen by the owner. Kick has two sets, and one is drawn for each use. Bash also has the line that
  `do_bash` prints before it, so its attacker and room read two lines, chosen by the owner. Our number for the damage stays,
  after the attacker's and the victim's last line.
- **Whoever doesn't know the skill can try, and always misses,** as in legacy. Kick said "You don't know how to kick!"
  before. A trigger still needs the skill.
- **The refusal for a wrong position is the one all commands share** (`PositionCheck`), so "You can't kick while sitting
  down!" is gone.
- **`command` says that a skill can be typed.** Tail lash can't be in legacy, so it can't be true for all skills with a file.
  A word that a command has is a mistake in the file, and two skills that ask for the same word are both left out. A file that
  is left out for another mistake asks for nothing, so it can't take a working skill down with it. `bash` keeps its own command, since it breaks doors too and takes the
  opponent first.
- **A skill that is turned off keeps its word,** and says that it isn't available. So a planned file may have `command`.
- **Whoever has hit points left gets up by themselves,** chosen by the owner. Someone knocked down to `Stunned` with more than
  0 hit points gets up in the round when their lost passes are over, as after a bash, players and mobs alike. If the fight
  ends first, they stand up with it. In legacy a player lies there until the next blow hits them, which looks like a side
  effect. No skill stuns yet: tail lash will.

## Scenarios

1. **Kick hits.** Level 10 Thor, who knows kick, types `kick orc`. The orc loses 5 hit points. Thor, the orc and the room each
   read their line from the same one of the two sets. Thor's and the victim's end with `[5]`. He waits 3 rounds, and his skill
   may improve.
2. **Kick misses.** Everyone reads the miss from one set. The fight has started, and he waits 3 rounds.
3. **Kick kills.** The kill text comes instead of the hit text, and then what follows any death.
4. **Both sets.** The first and the second set are each seen.
5. **Bash hits.** 10 damage, and the victim sits. Attacker and room read two lines, the victim one. The victim waits 1 round,
   loses one pass and gets up in the next.
6. **Bash misses.** Everyone reads two lines. The attacker sits, and the fight has started.
7. **Bash without a shield** gives "You need to have a shield, to bash something.", before anyone is looked for. A trigger
   doesn't happen, and nobody reads anything.
8. **A bash that brings a wimpy player below their limit.** They fall, are told that they can't flee, and stay.
9. **Not known.** Thor doesn't know kick and types `kick orc`. He always misses, and the fight starts. The same with bash.
10. **Wrong position:** the shared refusals, for kick and bash alike.
11. **`kick` with and without a name,** in a fight and out of it, and at yourself: as before. In a lawful room the rules
    refuse, and nothing is spent.
12. **A mob's trigger** kicks or bashes through the same runner. The waiting holds back its skills as before.
13. **A new skill is a file.** A file with a number of its own and `"command": "stomp"` works as `stomp orc`. Without
    `command` the word is unknown, and the skill still works as a trigger.
14. **Stunned with hit points left.** `"fallsTo": "Stunned"` and `wait` 1. Neither a player nor a mob can act or flee. Each
    loses a pass, and gets up in the next with the same lines as after a bash. A blow in between doesn't get them up early. If
    the attacker leaves or dies meanwhile, they stand.
15. **Stunned with no hit points left** stays down, and getting hit points back gets them up, as before.
16. **Spells are as before.** `damage` without `resistedBy` is never resisted.
17. **A formula that fails** when the skill is used is logged with the skill and who used it. Nobody is hurt, falls or waits.
    The wait is the skill's own: `kill` still costs its round when the skill that triggered in it fails.
18. **Mistakes in a file** are errors at their place in the file, with `--validate` too. Only that skill is left out, and the
    server starts, except where a broken formula stops it.
19. **Turned off.** A skill that is `disabled` or `planned` can't be typed or triggered, and says so.

## Tests

- `ContentSkillTests`: scenarios 1 to 4, 6, 13, 14 and 17 to 19, that a hit starts the fight, and effects on someone who has
  gone.
- `KickCommandTests` and `BashCommandTests`: scenarios 1, 5 to 11.
- `BashKeepsYouDownTests`, `MobTriggerTests` and `CombatRoundPassTests`: scenarios 5, 7, 8 and 12.
- `FightingTests`, `DamageStepTests` and `RegainConsciousnessTests`: scenarios 14 and 15.
- `DamageSpellTests`: scenario 16.
- `EffectRuleTests`: the runner, the command and the reader know no kind of effect.

What the earlier tests expected and no longer do, besides the texts:

| Test | What changed, and why |
|---|---|
| `KickCommandTests` | Kick without the skill misses and starts the fight, instead of a refusal (scenario 9). Off your feet, the refusals are the shared ones (scenario 10) |
| `CombatRoundPassTests` | The room reads two lines for a bash that misses |
| `DamageStepTests` | Someone stunned with hit points left is still stunned after a hit (scenario 14) |
| `FightingTests` | The dying who stay down when a fight stops have 0 hit points. With some left they stand |
| `SkillAvailabilityTests`, `CharacterMapperPersistenceTests` | Without kick's file, `kick` is an unknown command: only the file makes it one |
| `DamageSpellTests` | `damage` without `save` is no error |
| `EffectCatalogTests`, `MeadowMendTests` | The kinds of effect include `fall` and `wait` |
| `SkillMetadataLoaderTests`, `SkillFileTests`, `AbilityCatalogTests`, `FormulaCheckerTests`, `FormulaLimitInGameTests`, `NumericRangeInGameTests` | Kick's and bash's formulas are `chance` and `onHit[0].amount`, and not under `mechanics` |

## Not this time

A trigger's own chance in the skill's file, and tail lash, pounce and unfair fight, which need it. Several effects in one
spell. Backstab, rescue, track, dodge and parry stay as they are, with `mechanics`; #71 stays open for the first three.
Splitting up `Position`, and one place for who fights whom.
