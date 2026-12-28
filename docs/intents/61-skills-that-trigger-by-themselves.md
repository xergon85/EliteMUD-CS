# Unfair fight, tail lash and pounce happen by themselves, and are only files

## Why

22 of our mobs know unfair fight. In legacy the graverobber throws sand in Thor's eyes now and then instead of hitting him, or
twists his nose, and Thor can do nothing for two rounds. In ours nothing happened: the skill had a number and a name, and no
more. A dragon's tail lash and a feline's pounce also take the place of a blow, by a chance that depends on how well one knows
the skill. [Triggers](56-triggers.md) existed, but only with a fixed percentage in a mob's file.

Now a skill's file can say when it happens by itself. The three are such files, with no new class: the test of whether skills
really are made of content ([kick and bash](60-kick-and-bash-from-files.md)).

## Shape

All of tail lash, besides its name, its number, its room text and what every skill has:

```json
"targetType": "SingleEnemy",
"minimumPosition": "Fighting",
"waitStateRounds": 0,
"trigger": { "when": "attack", "chance": "return random(1,1000) < skillPercent" },
"onHit": [
  { "kind": "damage", "amount": "return level", "fallsTo": "Stunned" },
  { "kind": "wait", "rounds": 1 }
],
"messages": [ { "hit": { }, "kill": { } } ]
```

One `Trigger` for all of them, a skill and a `TriggerChance`: `Percent`, a mob's own from its zone file, or `Formula`, the
skill's from its file. When an attack is due:

```
the mob's own triggers, in its file's order
then every other skill it knows that has a trigger, by number: unfair fight 363, tail lash 377, pounce 385
the first that succeeds takes the place of the blow
none: an ordinary blow
```

Legacy's rules are in `hit()` (fight.c:1171-1240), and its texts in `lib/misc/messages`.

## Choices

- **A mob's own number replaces the skill's chance,** chosen by the owner. It isn't added to it, so `30` means 30%, and `0`
  means never. If neither has a chance, as for kick and bash, the skill never triggers.
- **Whoever knows the skill has the trigger,** player or mob. The fight asks neither for race nor for who is a mob. Legacy does
  both for the racial skills.
- **Four mobs lose their racial skills,** chosen by the owner, since these are among the strongest attacks in the game and do
  nothing for a mob in legacy: the tawny lion (12035) claw, a sleek panther (12096) claw and pounce, a slapbonk ninja (13213)
  claw, The Blob (14940) tail lash. The importer leaves out claw, pounce and tail lash among a mob's skills too, so that
  importing again doesn't bring them back.
- **Three of them claw with an ordinary blow,** chosen by the owner, as in legacy. There claw is also in their attack list
  (`384 0 20 0d0+0`), and such a blow has claw as its type and the mob's ordinary damage. It blinds nobody. Here it is a line in
  `Attacks` of the type `claw`: 20% for the ninja, 5% for the lion and the panther. It has the dice of the mob's first blow,
  because legacy always rolls those. Players read our usual lines for claw, and not legacy's "$n claws your eyes out.".
- **The importer said that legacy does nothing with the other skills in an attack list.** It does: each is an ordinary blow with
  that skill's texts. They are still left out, and the comment and the log now say so.
- **`wait` is the same as bash's,** chosen by the owner: the victim can't type and loses as many attacks. In legacy a player
  keeps their attacks, because a player's wait is kept on the connection and a mob's on the mob: a side effect.
- **By number** is legacy's order, without a field for it.
- **`when` is only `attack`.** It is written out, so that another moment can come later.
- **No `chance` for the skill itself means it always hits.** The trigger has had its roll. A skill that can be typed still has
  to have one. A file needs a `miss` only with a `chance`, and may leave out `kill`: the hit's text is used then.
- **0 damage starts the fight and shows no number.** Unfair fight says `"amount": "return 0"`, as legacy does. In legacy's
  message file its lines stand where a miss does, because of the 0. They say that it worked, and here they are hits. A spell
  still shows its `[0]`.
- **Stunned by a blow isn't stunned by one's hit points.** In a fight, whoever has hit points left gets up when their lost
  passes are over, and not by a game hour, a healing spell or `wake`. A player at 0 or below still gets up when healed above it.
- **A formula that fails in play counts as a roll that failed.** It is logged with the skill and who had it, and the next
  trigger is tried, or the blow comes.
- **Improving goes as for every other skill.** Legacy raises the racial ones at each success, up to a maximum.
- **No class can learn the three.** An administrator's `skillset` and a mob's `Skills` give them.

## Scenarios

1. **Unfair fight.** The graverobber fights Thor, and the roll succeeds. Thor, the mob and the room read the same one of four
   texts, without a number. He loses no hit points. He can't type anything that waits for 2 rounds, and loses 2 attacks. Then he
   goes on, without getting up, since he never fell.
2. **Its chance.** With skill 100 it happens when the roll of 1 to 1000 is below 100, and not at 100. With skill 50, below 50.
3. **Tail lash.** Thor knows it at 100, and is level 50. A roll of 1 to 1000 below 100 does 50 damage to the orc, which is
   stunned, loses a pass and gets up in the next. He waits for nothing.
4. **Pounce.** The same with 1 to 2000, and 2 rounds.
5. **It kills.** The kill text comes instead of the hit text, and then what follows any death.
6. **The victim is a player.** Stunned by a tail lash with many hit points left, they can't flee or type, and are hit as someone
   helpless is. They get up when their lost passes are over, and not before: neither a game hour's healing, a healing spell nor
   `wake` gets them up. Whoever was at 0 or below still gets up when they are healed above it.
7. **Order.** A mob with `"Triggers": { "bash": 100 }` and unfair fight bashes. Without its own, and with both rolls
   succeeding, unfair fight goes before pounce.
8. **Override.** `"Triggers": { "unfair-fight": 30 }` happens at 30 of 100, whatever the skill's percent. With `0` it never does,
   and neither does the skill's own chance.
9. **Not known.** Someone who doesn't know the skill never rolls for it, also with a number of their own.
10. **Every attack.** The first blow of a fight, each pass of the round and the off-hand all roll. A typed kick, bash or backstab
    doesn't.
11. **A skill that costs waiting** and has a trigger isn't tried while its user waits. One that costs nothing is.
12. **Typing it.** `pounce orc` is no command.
13. **Another skill in a file.** A test folder has a skill with a trigger and effects that exist. Someone who knows it uses it,
    with no new class.
14. **Mistakes in a file** are errors at their place: a `when` other than `attack`, no `chance` in `trigger`, a formula that
    reads something that isn't there, a `trigger` that is no object, `command` without a `chance` for the skill, a `chance`
    without a `miss` text. Only that skill is left out, except where a broken formula stops the server.
15. **A trigger's formula that fails** in play is logged with the skill and who had it. The next trigger is tried, or the blow
    comes.
16. **The four mobs** no longer know the skills. Importing a mob with claw, pounce or tail lash among its skills leaves them out
    and says so in the log. Unfair fight is kept.
17. **An administrator** can give Thor tail lash with `skillset`, and it then happens by itself.
18. **The ninja claws.** Of its blows, 80 of 100 are `hit` and 20 are `claw`, both for 1d54+55. Thor reads that it claws him,
    takes ordinary damage and isn't blinded. The lion and the panther claw with 5 of 100. Nothing else about the four has
    changed.
19. **Importing claw in an attack list** gives a `claw` line with the chance from the file and the dice of the mob's first blow,
    wherever in the list it stands. Kick, bash, disarm and circle become triggers as before, and the other skills there are left
    out as before. A mob with no other blow gets the dice of its level.

## Tests

- `SkillTriggerTests`: scenarios 1 to 13, 15, 17 and 18, the formula of 14 that stops the server, and the four mobs of 16.
- `ContentSkillTests`: the other mistakes of scenario 14.
- `LegacyMobSkillTests`: scenario 19, and the importing of 16.
- `EffectRuleTests`: the reader of `trigger` knows no kind of effect. `FormulaCheckerTests`: its formula is checked.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `ContentSkillTests` | A set of texts without `kill` is no mistake |
| `LegacyMobSkillTests` | The percent above 100 is a dodge's, since claw is left out |
| `SkillFileTests`, `SkillMetadataLoaderTests`, `SkillMetadataRegistryTests`, `LegacyAbilityInventoryTests` | Three more skills are active, and three fewer planned |

## Not this time

Claw, which also blinds: no effect blinds an enemy yet. Procs on top of a blow that hits: critical hit, extra damage, poison
blade, martial arts. Bare hands (ninjitsu, pugilism), and defences. Critical hit (26 mobs) and pugilism (8) in a mob's attack
list, which come with the skills. Giving a race its skills: nobody becomes a dragon or a feline yet. `wake` still gets up
someone stunned at 0 hit points or below, an older error.
