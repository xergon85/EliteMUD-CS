# skillset says how it is written, and class lists only name who can learn

## Why

An administrator who wants to try a skill types `skillset unfair-fight 100`, and is told "Proficiency must be a whole number
from 0 to 100." They try 99, and get the same answer. What is missing is who gets the skill: the command took "unfair-fight"
as the player, 100 as the skill, and found no percentage. The answer sends them looking in the wrong place. This happened to
the owner.

The second part is about the files. Kick's file listed all 17 classes, and 8 of those rows only said that the class can't
learn it. A class that isn't listed can't learn it either, so the rows said nothing, and hid the nine that do.

## Shape

```
> skillset unfair-fight 100
Usage: skillset <online-player|me> <ability> <proficiency>
The ability is a skill's or spell's full name, slug or number. Put a name of several words in quotes: ...

> skillset "unfair fight" 100
Usage: skillset <online-player|me> <ability> <proficiency>
...
```

Track's whole list, which had 17 rows:

```json
"classRestrictions": [
  { "class": "ranger", "minLevel": 1, "maxProficiency": 95, "difficulty": 8 }
]
```

## Choices

- **Without a percentage, the command shows how it is written,** whatever else was typed. It doesn't guess what was meant:
  `skillset thor dodge` and `skillset dodge 75` look the same to it.
- **A quote first means that the player is missing.** No name starts with one.
- **A percentage that is there but wrong** keeps its answer, "Proficiency must be a whole number from 0 to 100."
- **Rows for a class that can't learn are removed,** agreed with the owner: 118 of 187 in 11 skill files, and 9 of 29 in 7
  spell files. All 127 had no level, 0 in proficiency and 0 in difficulty, so nothing is lost.
- **A test guards the shipped files, and the loader stays as it is.** The lists are to move into the class files
  ([class training](../plans/class-training.md)), and their reader goes away then. That plan also leaves out what a class
  can't teach.

## Scenarios

1. `skillset unfair-fight 100`, `skillset "unfair fight" 100`, `skillset 'unfair fight' 100` and `skillset thor dodge` each
   show the two lines about how to write it. Nobody's skill changes, and nothing is saved.
2. `skillset me unfair-fight 100` and `skillset me "unfair fight" 100` work as before.
3. `skillset thor dodge abc`, and `101`, `-10`, `75.5` and `50 60`, still say that the proficiency must be a whole number.
4. `skillset thor mag 50` still says that there is no such skill or spell, and `skillset nobody dodge 50` that nobody by that
   name is in the game.
5. In the shipped skills and spells, every class listed has a level and a proficiency above 0. The test names the file and the
   class if one doesn't.
6. Those who can learn a skill or a spell can still do so, with the same level, proficiency and difficulty: 69 rows for skills
   and 20 for spells.
7. `--validate` finds nothing new.

## Tests

- `SkillsetCommandTests`: scenarios 1 to 4. `SkillsetPersistenceTests`: nothing is saved.
- `ClassListTests`: scenario 5. The rows in 6 were compared before and after, and no test locks how many there are.

What the earlier tests expected and no longer do:

| Test | What changed, and why |
|---|---|
| `SkillsetCommandTests`, `SkillsetPersistenceTests` | Without a percentage, the answer is the two lines of how to write it |
| `SkillFileTests`, `SpellValidationTests` | Rows have other places in shorter lists, and track's first class is the ranger |
| `SkillMetadataLoaderTests` | Kick has no row for the magic-user |

## Not this time

- Moving the lists into the class files.
- Refusing such a row when a file is read.
- Other fields in the skill files that may say nothing.
