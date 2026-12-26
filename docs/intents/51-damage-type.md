# A weapon's damage type is a type of its own, and Thor's sword slashes

## Why

Thor swung his long sword at the troll, and read "You hit the troll very hard." Every weapon hit: the sword, the whip
and the warhammer. In legacy the sword slashes. A builder who made a sword wrote `"DamageType": 3` and needed a table to
know what that meant, and a sword with type 57 loaded without a word. In the code the number was an `int`, so whoever
needed to know what it meant had to know the table too. Now the damage type is one type that knows its own words and
what it can do, the zone files say `"slash"`, and a misspelled one is reported.

## Shape

**One type says what kind of blow it is,** from a weapon, from bare hands, or later from a mob's own claws and teeth:
`DamageType` in `EliteMud.Game`. Its constructor is private and adds each type to the list, so there is no damage type
that isn't in it, and a new type is one line that nothing else has to know about.

**It knows its words, not the sentence.** How hard the blow was, the colours and who reads it stay in
`CombatMessageFormatter`, whose templates have the gaps `$w` ("slash") and `$W` ("slashes"). Legacy's `#w` and `#W` are
colour codes here.

| Before | After, with a long sword |
|---|---|
| You hit the troll very hard. | You slash the troll very hard. |
| Thor misses the troll with their hit. | Thor misses the troll with their slash. |
| Thor scratches you as they hits you. | Thor scratches you as they slash you. |

**Which type a blow has** is answered by `MeleeRoll.BlowType`, next to the choice of weapon:

- a player's weapon has its own type; with two weapons, each blow has its own weapon's;
- bare hands are a `hit`;
- a mob's blow is a `hit`, with or without a weapon, until mobs have their own attacks (#34). Legacy too takes a mob's
  word from its attack and never from its weapon.

**Backstab asks the weapon:** `weapon.DamageType.CanBackstab`. What it answers is unchanged.

**In the content it is a name.** Legacy's numbers are known only by the legacy import
(`LegacyImportLookup.DamageTypeFromIndex`). The table is in the [content schema](../content-schema.md).

**A mistake in the content is an error at its field,** at startup and in `--validate`, as with item bonuses: `'slahs' is
not a damage type (did you mean 'slash'?)`. The same goes for a number, and for a weapon without the field. The weapon
then loads as a `hit`, and the rest of the item and its zone load as usual. `ContentLoader.ReadDetails` sees the value as
written, for both loaders, and `DamageTypeBinder` judges it. The search for the closest name is shared with item bonuses
(`ClosestName`).

## Choices

- **A class and not an enum.** An enum would check the name too, but its words and `CanBackstab` would end up in
  `switch` statements around the code, which is what the owner wanted to avoid.
- **Names in the zone files,** chosen by the owner. The numbers then exist in one place only. Legacy's 0, 1 and 2 become
  one name, since nothing found in legacy tells them apart. The same goes for 4 to 6 and 8 to 10.
- **`stab` and `pierce` are two types with the same words.** Only 11 can backstab (`act.offensive.c:225`), and legacy's
  skills for them are Stab and Pierce (`fight.c:1280-1289`). So `stab` is legacy's `TYPE_PIERCE`, which a mob's `resists`
  list calls `WeaponPierce`.
- **One type for weapons and mobs.** Legacy has one list of words for both (`attack_hit_text`, `fight.c:49`). `claw`,
  `bite` and `sting` are there from the start, though no mob uses them until #34.
- **It says what a blow is, not what it does to someone.** How much a backstab hurts belongs to backstab. That a
  skeleton hardly notices a dagger belongs to the skeleton.
- **"as they slash you".** The line for a scratch said "they hits", since legacy's "he" became "they".
- **The strongest line keeps the singular.** Legacy's attacker reads "your mindblowing #W", a slip.

## Tests

- `DamageTypeMessageTests`: Thor with the real long sword, as he, the troll and Freja read it; and every line for a hit
  and a slash.
- `DamageTypeContentTests`: every type in the list by its name, the mistakes through both loaders, the real content, and
  the import.
- `CombatTickTests` (two weapons, a mob with a sword), `MeleeRollTests` (which type a blow has) and
  `BackstabCommandTests` (`stab`, `pierce` and `slash`).

## Not this time

Mobs' own attacks and their words (#34), and the number called `DamageType` on `MobAttack`, which means something else
(500 for a plain hit). `ObjectMissile`, which no item in the world is. Weapon skills, poison, and mobs' resistance to a
type (parked). The words for martial arts. An item's raw `Values`, which keep legacy's numbers.
