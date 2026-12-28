# A killing blow, a miss and a death read as in legacy

## Why

A kill is the high point of a fight, and it read like any other blow: "You pierce the halfling very hard.", then "The halfling
is DEAD!!". In legacy it reads:

```
You pierce the halfling where it hurts most, spilling his blood and life.
The halfling is dead!  R.I.P.
You receive 67 experience points.
Your blood freezes as you hear the halfling's death cry.
```

Each kind of blow has such a text there, and one for when it misses. Here every miss was "You miss the halfling with your
pierce.", also when he had dodged it. No one heard anybody die, and a mob was always "it".

## Shape

[A damage type](51-damage-type.md) has two more things, what is read when it kills and when it misses, for the attacker, the
victim and the room. What a blow reads as:

| What came of it | What is read |
|---|---|
| A defence took all of it | Only the defence's own lines |
| No damage | The type's `Miss` |
| The victim died | The type's `Kill` |
| Anything else | How hard it was, as before |

A defence's lines come first in every case. Then, whatever the death came from:

| Who | Reads |
|---|---|
| Thor, who killed it | "The halfling is dead!  R.I.P.", "You receive 67 experience points.", "Your blood freezes as you hear the halfling's death cry." |
| Runa, who watched | "The halfling is dead!  R.I.P.", "Your blood freezes as you hear the halfling's death cry." |
| Those next door | "Your bones shiver as you hear someone's death cry." |

Legacy: `damage()` (fight.c:896-985), `death_cry` (fight.c:464), and the texts 400 to 410 in `lib/misc/messages`.

**What this changes in [the damage type](51-damage-type.md):** it said that the type knows its words, and not the sentence.
That now holds only for how hard a blow was, which `CombatMessageFormatter` still says, in one sentence for all types with a
gap for the word. A kill and a miss have a sentence of their own for each type, so they are the type's. The formatter has no
miss any more.

## Choices

- **The texts are on the damage type, and not in a content file,** chosen by the owner. A new type is added in one place, and
  doesn't compile without its texts. The cost: a builder can't change them without code.
- **Misses too,** and not only kills: they are in the same list, and a fight has more of them.
- **A blow that a defence stopped shows only the defence.** It didn't miss. When some of the damage gets through, the blow's
  own line follows.
- **One death cry for all,** a step of the damage, `DeathCry`. It doesn't ask who died, or of what.
- **The cry goes through the open exits,** as legacy's `CAN_GO`: not through a closed one, and not to a room that doesn't
  exist. Two exits to the same room give the line twice, as in legacy.
- **A mob is "he", "she" or "it" as its zone file says.** 2,536 mobs had a `Sex` that nothing read. Every text that names a
  mob's pronoun now follows it, such as a kick's "made him die". The line about how hard a blow was still says "they".
- **The victim's `[12/100 HP]`** stays after an ordinary blow and after a miss. A killing blow has none.
- **Legacy's texts as they are,** also "You tear away $N face, body and life." and the small "he" in "Your sting is too much
  for the orc.  he is dead."
- **"The halfling" is "the halfling" inside a sentence,** chosen by the owner. 708 mobs and 113 objects are written with a
  capital article. As legacy does when it reads them (db.c:1434 and 1784), a short description whose first word is "a", "an"
  or "the" gets a small first letter, in `TextCleaner`, for mobs and objects alike. The zone files stay as they are, and so
  does "Theodore". A line that begins with the name gets its capital back, from `act()` or, where a command writes the line
  itself, from `TextCleaner.Capitalize`. Lists show the small letter, as legacy's.
- **The capital comes after a color code too,** chosen by the owner: "A rat bites you hard." It was "a rat bites you hard.",
  which was thought to be legacy's. Legacy skips the code (`perform_act`, comm.c:1719).

## Scenarios

1. **Killed by a sword.** Thor kills the halfling. He and Runa read the slash's kill text, and nothing about how hard it was.
   Then the lines above, in that order.
2. **Every type.** Each of the eleven has its own kill and its own miss for the attacker, the victim and the room. `stab` and
   `pierce` have the same.
3. **A miss.** "Your slash misses the orc and you nearly cut off your own leg." An orc that has `bite` "snaps his teeth after
   you, but misses."
4. **An ordinary hit** reads as before.
5. **Two weapons.** Each blow has its own weapon's text, the off hand's too.
6. **A defence.** With nothing left of the damage, only the dodge's lines. With damage left, those and then how hard it was. If
   what is left kills, those and then the type's kill.
7. **A player is killed.** They read the victim's kill text, "You are dead!  Sorry..." and what they lose, and not their own
   death cry. Those left in the room hear it.
8. **Killed by a skill or a spell.** Its own texts, then "is dead!  R.I.P." and the cry.
9. **Bled to death.** The room reads what it did, and then the cry, which is heard next door too. The same when someone who is
   dying quits.
10. **Next door.** Whoever is north through an open exit hears it. Whoever is behind a closed door doesn't, nor two rooms away.
    An exit to a room that doesn't exist does nothing.
11. **A player who dies comes back in the temple.** The cry is heard around the room they died in, and not around the temple.
12. **Sex.** The halfling, a male, spills "his blood and life", a female "her" and a mob without a sex "its". A misspelled
    `Sex` in a zone file is reported as the file's other mistakes are.
13. **"is DEAD!!"** is nowhere in the game.
14. **Written "The halfling".** "You disembowel the halfling with your slash", and "The halfling is dead!  R.I.P." A crown
    written "The crown" is "You drop the crown." and "The crown cannot be worn.", and "the crown" in the inventory. Whoever
    the halfling bites reads "The halfling bites you", in color.

## Tests

- `DeathAndMissTests`: scenarios 1 to 3, 5 to 7, 9 to 12 and 14, as players read them.
- `ShortDescriptionTests`: scenario 14 in the commands. `TextCleanerTests`: the names that change and those that stay, and
  every mob and object in the zone files. `ActMessengerTests` and `TextCleanerTests`: the capital after a color code.
- `DamageStepTests`: the death cry's step on its own, and its place among the steps.
- `MobSexContentTests`: `Sex` through both loaders, its mistakes, and every mob in the zone files.
- `CastDamageTests`, `DamagePathTests`: scenario 8. `DamageTypeMessageTests`, `CombatTickTests`: scenario 4.

What changed in the earlier tests. Unless something else is said, only the text they expect: the kill, the miss, "is dead!
R.I.P." or the cry.

| Test | What changed, and why |
|---|---|
| `CastDamageTests`, `CombatRoundPassTests`, `DamagePathTests`, `DamageStepTests`, `DyingTests`, `FirstAttackTests`, `HelpersTests`, `SkillTriggerTests`, `ContentSkillTests`, `KillExperienceIntegrationTests`, `FormulaLimitInGameTests`, `NumericRangeInGameTests` | The text |
| `CombatTickTests` | The text. The test that a killing blow is shown against the hit points with gear now says that it shows none |
| `DamageTypeMessageTests` | The text of a miss. The formatter isn't asked about 0 damage, which it no longer words |
| `MobDefenseTests`, `KillCommandTests` | The text. A dodge that takes all of the damage is the only line |
| `BashKeepsYouDownTests`, `CombatTickTests`, `FirstAttackTests`, `HelpersTests`, `MobTriggerOrBlowTests`, `MobTriggerTests`, `SkillTriggerTests` | The capital that begins a victim's line: "A rat bites you" |

## Not this time

Legacy's own texts for a dodge or a parry that lets damage through or doesn't save its user, and those of the spells. Whether
the damage a mob has done counts in its killer's reward. Death traps (#70), and deaths that leave no ordinary corpse. The order
of the texts, and who hears them asleep.
