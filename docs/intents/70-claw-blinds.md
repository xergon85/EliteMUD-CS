# Claw blinds, and blindness has a file of its own

## Why

Thor is a feline and fights an orc. In legacy he sometimes claws at its eyes instead of giving his blow: it hurts, and unless
the orc resists, it is blind for a while. Ours was planned and did nothing, and no skill could leave something lasting on an
enemy.

In legacy blindness isn't claw's own. The spell blindness and peeking at some mobs give the same one, and cure blind and heal
take it away. So it is written once, in a file of its own, and claw names it.

Legacy: `hit`, fight.c:1185-1212, texts 384 in `lib/misc/messages`, and the wear-off line in spell_parser.c:1088.

## Shape

| New | What it does |
|---|---|
| `content/rules/affects/` | One affect in each file, that any skill can give |
| `modifiers`, `wearOff` | As in `apply_affect`: what it changes, and what is read when it ends |
| `blinds` | Whoever has it is blind. False when it isn't written |
| `afflict`, an effect | Gives an enemy the affect it names, for `duration` game hours, unless the `save` it names helps them. `save` and each line in `messages` may be left out |

What being blind does in this job: the two numbers, `look` and `examine`, and a line in `score`. What the fields take is in
[the schema](../content-schema.md#affects).

An affect's source is a kind of its own, `affect 1`, beside `spell` and `skill`, and the save writes it as it writes those.
`apply_affect` and `afflict` read `modifiers` by the same fields and renew by the same code. An effect says itself whether
its lines only add to the hit, so the runner still knows no kind of effect.

## Choices

- **Blindness has a file of its own.** If claw wrote it all, as Bless does, the spell would repeat the numbers, Runa could be
  blind twice, and cure blind would need a list of everything that blinds.
- **The one who gives it decides how long, how to resist it and what is read then.** Claw lasts an hour in legacy, and the
  spell two, with other texts.
- **One of each at a time.** Blinded again, the time left is the average of the old and the new, as in legacy (`affect_join`).
- **Bless and Armor stay as they are.** Only one spell gives each of them.
- **What a blind character can see is the next job.** Until then a blind Runa still reads the orc's name.
- **Whoever knows claw uses it,** and nobody asks for the race, as for pounce and tail lash.
- **Only for skills yet.** A spell can't have `afflict` before the blindness spell is built.

## Scenarios

1. Thor, level 20, knows claw and fights an orc, and the trigger passes. He reads "You claw the orc's eyes. [20]" and Runa, who
   watches, reads "Thor claws the orc's eyes out." The orc doesn't resist, and Runa then reads "The orc flails around
   blindly!" Thor reads nothing more. He doesn't wait, and gives no blow in that attack.
2. The trigger is below his skill, out of 1000: with 95 it passes with 94 and not with 95.
3. The orc resists by its physical save, a percent chance. It still loses the 20 hit points, and nothing more is read.
4. When it is Runa who is clawed and doesn't resist, she reads "Thor claws your eyes out.", with the damage, and then "You
   can't see!!!."
5. Blind, she has 4 less hitroll and 40 more armor class. Both are back when it ends.
6. Blind, whatever she looks at, `look` and `examine` say "You can see - nothing, you're blinded!", also when she walks into a
   room. Asleep or stunned, she reads what she read before. `score` has the line "You have been blinded!", and `affects` shows
   it.
7. When it ends she reads "You feel a cloak of blindness disolve." It lasts as long as any other affect of 1 hour.
8. Clawed again while she is blind, she is blind once, with the average of the hours, and the numbers aren't doubled.
9. An orc that dies of the claw is told by the kill's texts, and isn't blinded. Nobody reads that it flails around.
10. Runa quits blind, and is blind with the same hours left when she comes back. If the file is gone by then, she loads without
    it, and the log says so.
11. A mob that knows claw uses it as Thor does. The tawny lion, the panther and the slapbonk ninja don't know it, and go on
    with their ordinary blow that reads as a claw.
12. Another affect in a file, with other numbers and without `blinds`, can be given by a made-up skill, without any new code.
    Its victim isn't blind, and it can be on together with blindness.
13. Reported at its place in the file: an affect with an unknown field or stat, without `modifiers` and without `blinds`, or
    with an id or slug that another has; an `afflict` that names no affect, one there is no file for, or one whose file has a
    mistake; a wrong `save` or `duration`; `afflict` in a spell. The skill or spell is left out, and the game starts.
14. A game without the folder has no affects of its own, and starts.
15. Bless, Armor, the other skills and the characters already saved are as before.

## Tests

- `ClawTests`: scenarios 1 to 14, but for the mobs in 11 and the spell in 13.
- `SkillTriggerTests`: the mobs in scenario 11, unchanged.
- `DamageSpellTests`: a spell with `afflict`.
- `EffectRuleTests`: the runner, the command and the reader still know no kind of effect.
- Scenario 15: the tests of those spells and skills, unchanged.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `SkillFileTests`, `LegacyAbilityInventoryTests`, `SkillMetadataLoaderTests`, `SkillMetadataRegistryTests` | One more skill is active, and one fewer is planned |
| `EffectCatalogTests`, `MeadowMendTests` | The kinds of effect include `afflict` |
| `EffectRuleTests` | `victim` is a field of `afflict` now, and what a skill requires has a field with that name of its own |
| `FormulaCheckerTests` | The affects are read too, as at startup, so that claw's formulas are among those checked |

## Not this time

- What a blind character can see, except for `look`, `examine` and `score`.
- Mobs that are blind by their file (nine have `Blind` among their `Affects`), and mobs that blind whoever peeks at them.
- The spells blindness, cure blind and heal's cure.
- Blindfight, which helps a blind fighter.
- Which races know claw.
