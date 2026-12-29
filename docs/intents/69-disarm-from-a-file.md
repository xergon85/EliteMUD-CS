# Disarm knocks the weapon out of someone's hand

## Why

Thor fights an orc with a sword, and would rather it didn't have one. Legacy has `disarm`. Ours was planned and did nothing.
26 mobs have it as a trigger, among them the Cityguards in Midgaard, and gave an ordinary blow instead.

Legacy: `do_disarm`, act.offensive.c:797.

## Shape

Disarm is a file. These parts are new, and any skill can use them:

| Part | What it does |
|---|---|
| `"targetType": "Opponent"` | The one the user fights, whatever is typed after the word. `SingleEnemy` is as before |
| `"victim": "wielding"` in `requires` | The victim wields something, in one hand or both |
| `victimLevel` | In the chance of any skill's roll or trigger |
| Effect `disarm` | What the victim wields ends up on the floor of the room they are in |
| `$P` | What the victim wielded when the attack began. `$p` is the attacker's weapon, as before |
| A miss with a line for the attacker only | Nobody else reads of it |

`Attack` keeps what both wield when it begins, because the texts are told after the weapon has fallen.
`IWorldState.DropEquipment` moves something from a slot to the floor, for players and mobs alike. What the fields take is in
[the schema](../content-schema.md#a-skill-made-by-its-file).

## Choices

- **Only the one you fight,** as in legacy. A name after the word doesn't matter.
- **A weapon for both hands is knocked away too.**
- **A mob whose victim has no weapon gives its blow.** Legacy loses the attack (interpreter.c:1234).
- **A weapon in the other hand stays.**
- **Nobody but the attacker reads of a miss,** and a miss is no attack for 0 damage.
- **`$P` is a name of its own,** so that a text can name both weapons.
- **What the weapon is doesn't matter.** A thing that isn't a weapon, or that can't be dropped, falls too.
- **The victim's name can stand in a refusal:** "$N isn't wielding anything." is worded as the texts are.

## Scenarios

1. Thor fights an orc with a long sword and types `disarm`, and the roll passes. He reads "You send his weapon flying.", and
   Runa reads "Thor easily disarms the orc, sending a long sword flying." The sword is on the floor, once, and the orc no
   longer has it. Thor waits two rounds.
2. The orc fights on without it, and doesn't pick it up. Its corpse doesn't have it.
3. The roll fails: Thor reads "You try to disarm your opponent but fail.", and nobody else reads anything. He waits two
   rounds, and the orc keeps its sword.
4. The roll is below the skill minus the victim's level. A skill of 95 against level 20 passes with 74 and not with 75. A
   skill that isn't above the level never succeeds.
5. Thor, disarmed by a Cityguard, reads "The Cityguard makes a quick manouver, disarming you." He can `get sword` and
   `wield sword`, and Runa can take it first. Until then he fights with his fists, and whatever the sword gave him is gone.
6. `disarm runa` while he fights the orc disarms the orc.
7. When he fights nobody: "You are not fighting anyone.", also with a name, and nothing happens to whoever he names.
8. When the orc wields nothing: "The orc isn't wielding anything.", and no wait.
9. Refused without a wait, in this order: sitting or lower, no movement ("You are too exhausted."), no opponent, nothing
   wielded.
10. A weapon for both hands falls. One in the other hand stays.
11. A mob with the trigger, that knows it, disarms instead of giving its blow. When its victim wields nothing, or it doesn't
    know the skill, it gives its blow. So it does in the attack that starts the fight: it has no opponent yet.
12. Thor gets better at it only when it works.
13. A disarmed player who quits doesn't have the sword when they come back, and there aren't two.
14. Reported at its place, with the skill left out: `disarm` in a spell, `$P` in a file that doesn't require the victim to be
    wielding, another `targetType` or `victim` than there are, and a miss without a line for the attacker. `$p` and `$P`
    are also reported in what is told when the skill isn't used.
15. Kick, bash, backstab, circle, unfair fight, tail lash and pounce do and read as before.

## Tests

- `DisarmCommandTests`: scenarios 1 to 10 and 12. In 5 it is Runa who disarms him.
- `MobTriggerTests`: scenario 11, with a guard, and with the real Cityguard, whose text is in scenario 5.
- `CharacterMapperPersistenceTests`: scenario 13.
- `ContentSkillTests`: scenario 14, and another skill with the new requirement, both weapons in its text and `victimLevel`.
- `DamageSpellTests`: a spell with `disarm`.
- `EffectRuleTests`: the runner, the command and the reader still know no kind of effect.
- Scenario 15: the tests of those skills, unchanged.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `MobTriggerTests`, `CombatRoundPassTests`, `HelpersTests` | Their made-up skills had disarm's number, and now have taunt's (357), which is still planned, and its name |
| `SkillFileTests`, `LegacyAbilityInventoryTests`, `SkillMetadataLoaderTests`, `SkillMetadataRegistryTests` | One more skill is active, and one fewer is planned |
| `ContentSkillTests` | Disarm has a word too. A miss may leave out the victim's line, so the missing line is the attacker's |
| `EffectCatalogTests`, `MeadowMendTests` | The kinds of effect include `disarm` |

## Not this time

- Weapons Thor can't see.
- Mobs that take up their weapon again.
- Which classes learn disarm.
- Claw.
