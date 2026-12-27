# A mob knows the skills of its class and its own

> Later changed by [a skill can trigger instead of a blow](56-triggers.md): `Skill` is no longer a field in the attack
> list. Skills a mob uses instead of a blow are in `Triggers`.

## Why

Runa fights a level 50 mage. In legacy it dodges about 3 of 10 blows, and an elite guard bashes its victim to the ground.
In our game no mob knew any skill, so they only stood there and hit. The zone files say what 360 of them have learned on
their own, and legacy also gives every mob the skills of its class. The server read neither (#72). Now every mob knows what
its class and its own file say. Those that have kick or bash in their list use them, and mobs dodge, and parry if they have
a shield.

## Shape

**The same store for everyone.** Thor and the cityguard both have an `AbilityStore`, and it is filled the same way. Only
the source differs:

```csharp
player.Abilities.Load(character.Abilities.Select(KnownFrom)); // the database: what has happened to him
Abilities.Load(definition.Skills);                            // the content: what a mob of its kind is
```

A mob's store is filled when it enters the world, as its hit points are rolled, so what later changes one mob never changes
another.

**A mob class is a file in the content,** `content/mob-classes/warrior.json`, with a percent for each skill. `Level`,
`Level2` and `Level3` are the mob's level once, twice or three times, at most 100. Legacy's five:

| Class | Skills |
|---|---|
| `normal`, `magic-user`, `cleric` | second-attack Level3, third-attack Level2, fourth-attack Level, dodge Level2, parry Level, tumble Level, martial-arts Level, scout 95, track 95 |
| `thief` | second-attack Level, circle-around Level, scout 95, track 95 |
| `warrior` | second-attack Level3, third-attack Level2, fourth-attack Level, kick 60, bash 60, disarm-foe 75, scout 95, track 95 |

**A mob's own skills look the same and win, one at a time:** `"Skills": { "dual-wield": 90, "parry": 0 }`. A written `0`
means that it doesn't know it.

**A skill in the attack list says that it is one:** `{ "Skill": "circle-around", "Chance": 20 }`. Blows keep
`"Type": "bite"`, and spells `"Type": "Attack_28"` with their numbers.

**One reader for both,** the class's and the mob's own (`MobSkillBinder`): a skill's name from `content/rules/skills`, and a
percent. The percents are worked out when the mob is loaded, since its level is known then (`MobClass.KnownBy`).

**A mistake is one error at its field,** such as `Skills.doge` or `Attacks[0].Skill`, with the closest name when one is near.
Only that skill or line is left out.

Legacy's rules are in `npc_skill_table` (constants.c:2292), `to_percentage` and `get_mob_skill` (utility.c:74-97),
`load_mobiles` (db.c:1504) and `hit` (fight.c:1523-1545).

## Choices

- **Mobs' skills come from the content, and characters' from the database,** chosen by the owner. The database holds what
  has happened to a character. A mob is made new each time, and in the database there would be two places that say what a
  cityguard is. From the store inwards they are the same.
- **Class skills in the content and not in the code,** chosen by the owner, so that they can be tuned without a programmer.
- **Names and not legacy's numbers,** chosen by the owner, in both places.
- **`Skill` is a field of its own in the attack list.** Five skills have the same name as a blow (`claw`, `bite`, `slash`,
  `stab`, `pierce`), and three mobs have the skill claw in their list.
- **A skill line has no damage type and no dice.** Legacy never reads them for a skill.
- **Parrying takes a shield, for everyone,** as in legacy. Thor could parry without one before.
- **Everyone sees a dodge.** Only the one who dodged was told before, so Thor would only have seen that he hit less hard.
  The texts are legacy's. It has none for a parry, so those follow the dodge.
- **Skills the game doesn't have yet are known all the same.** They do nothing until they are built, and then work without a
  change here.
- **A mob whose class isn't there is normal,** with a warning. The horse (9903, `Class_7`) is the only one, and accepted.
- **A skill file with a mistake keeps its name.** Its own error is enough; the mobs that know the skill aren't mistakes too.

## Tests

- `MobSkillContentTests`: the classes, a mob's own skills, the mistakes through both loaders, the class files and the real
  content.
- `MobDefenseTests`: dodging and parrying as Thor, the mob and those around them read it, the shield, and one attack a round.
- `AbilityStoreTests`: the shared method, and that each mob has its own store.
- `MobAttackContentTests` and `MobAttackTurnTests`: skills by name in the attack list, and real mobs that kick and bash.
- `BashCommandTests`: a mob gets the same answers as a player.
- `LegacyMobSkillTests` and `LegacyImporterTests`: the import, and the names against `content/rules/skills`.

## Not this time

Several attacks a round and waiting after a skill, the next job. Disarm and circle, the one after that. Tumble, martial arts
and critical hits. Whether parry goes before dodge, as in legacy (on the design card *Can we add Tumble without changing
combat code?*). Mobs casting spells: every mob still knows all of them at 100. Names for spells in the attack list. Mobs
getting better at a skill by using it.
