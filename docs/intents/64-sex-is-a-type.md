# A sex is one type that knows its words, for players and mobs alike

## Why

What it means to be male was written in six switches. `ActMessageService` had three, for he, him and his. `StatCommand` had
one, `CharacterMapper` two. A mob's sex was an enum and a player's a `byte`, so half of the code said `Sex.Male` and the other
half `1`, with a cast wherever they met. Someone who wanted a new text with "himself" had to write a seventh switch, and to
know that 2 means female.

Now Thor and the halfling have a sex of the same type, and whoever writes a text asks it for the word.

## Shape

`Sex` in `EliteMud.Game` is `Male`, `Female` or `Neutral`. Its constructor is private, so there are no others. Each has:

| | Male | Female | Neutral | In `act()` texts |
|---|---|---|---|---|
| `Name`, in zone files and saved characters | Male | Female | Neutral | |
| `Subject` | he | she | it | `$e`, `$E` |
| `Object` | him | her | it | `$m`, `$M` |
| `Possessive` | his | her | its | `$s`, `$S` |

`Sex.Find` finds one by its name, in upper or lower case, and gives null when there is none.

Everyone in a fight has one, `ICombatant.Sex`, so a text needs no question about who it is: `who.Sex.Possessive`. It is never
null. Whoever is given none is neutral.

## Choices

- **A class and not an enum,** chosen by the owner, for the same reason as [the damage type](51-damage-type.md): an enum's
  words end up in switches around the code.
- **One type for players and mobs,** chosen by the owner. No number for a sex is left outside the legacy import
  (`LegacyImportLookup`).
- **On `ICombatant`,** so that nobody asks who is a mob to find the right word.
- **The database is unchanged.** It already held "Male", "Female" and "Neutral".
- **Titles stay where they are.** A class has a male and a female title for each step. That is the class's knowledge, and
  `ExperienceService.Title` picks the male one for `Sex.Male` and the female one otherwise.
- **Nothing that players read changes.**
- **The closest name is found whatever the case.** `ClosestName` counted a capital in the known name as a wrong letter, so
  "Mael" was too far from "Male" to be suggested. This holds for every name it suggests.

## Scenarios

1. Every text with he, him or his reads as before, for a male, a female and a neutral one, whether player or mob, and "you" and
   "your" for whoever reads about themselves.
2. `stat` says "male", "female" or "neutral" as before.
3. Freja is saved as "Female", and is female when she comes back. A saved character with "female" in lower case is read the same
   way. One without a sex, or with a text that is none, is neutral.
4. A new character who answers M or F gets that sex and the right title, and is saved with it.
5. A mob gets the sex its zone file says, in upper or lower case. A misspelled one is reported at its place, with a suggestion
   as for damage types: `'Mael' is not a sex (did you mean 'Male'?)`. The mob is then neutral.
6. No `switch` on a sex, no cast to it and no number for it is left in `src`, except for legacy's numbers in
   `LegacyImportLookup`.

## Tests

- `SexTests`: the names, and scenario 1 for players and mobs.
- `StatCommandTests`: scenario 2. `CharacterMapperPersistenceTests`: scenario 3. `CharacterCreationRulesTests`: scenario 4.
- `MobSexContentTests`: scenario 5, through both loaders.
- `ExperienceServiceTests`: the title, for a neutral one too.

What changed in the earlier tests: 79 files give a sex as `Sex.Male` or `Sex.Female` and not as a number, or, where
`InlineData` can't hold a class, by its name. What they expect is the same, except in `MobSexContentTests`, where the message
has its suggestion and no longer lists the three names.

## Not this time

"their" and "they" in the lines about how hard a blow was ("Thor scratches you with their slash."). Legacy says "his". Other
bytes and texts on `PlayerState`, such as race and class.
