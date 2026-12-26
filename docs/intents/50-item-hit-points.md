# A sword's own durability no longer counts as Thor's hit points

## Why

Thor was level 1 and had 20 max HP. He wielded a long sword, and then he had 120. With a bronze breast plate
too he had 570, and a troll that should kill him in a few rounds needed a hundred. The 100 and the 450 are how
much the sword and the breast plate can take before they break, and the game gave that to whoever wore them.
It was worst for new players, since the basic gear in Midgaard has the highest numbers. Now gear only gives the
hit points it is meant to give.

## Shape

**What an item can take is the item's.** `ReadModifiers` in `ContentLoader.ItemModifiers.cs` no longer
binds the hit points in an item's armor and weapon details to `max_hit`, and nothing replaces that. The field is
called `Durability` now, in the code and in the zone files, so that nobody reads it as the wearer's again.

| Thor, level 1, 20 max HP | Before | After |
|---|---|---|
| Wields a long sword (3022) | 120 | 20 |
| Wears a bronze breast plate (3046) | 470 | 20 |
| Wears a white shield (1809): a bonus of 30, and 27 of its own | 77 | 50 |

- A bonus written on the item, in `modifiers` or the old `Affects`, still counts.
- The armor rating of the same details still counts, times its slot's factor.
- The number stays in the zone files and on `ObjectWeapon` and `ObjectArmor`. Nothing uses it yet.

## Choices

- **Only the wrong hit points go.** In legacy a parry wears down the attacker's weapon and the defender's
  shield until they break (`fight.c:1528-1535`). That needs objects that remember and save their own state,
  which is #120. The owner chose to park it, so that easy fights don't have to wait for it.
- **As legacy.** `equip_char` (`handler.c:842`) gives the armor rating and the bonuses written on the item. It
  never reads the item's hit points.
- **The numbers in the content stay as they are.** Only the reading and the name were wrong. Breaking needs them
  later.
- **Nothing is done for characters who have too many hit points now.** Someone saved at 120 of 20 keeps them
  until they lose them, as when anyone takes off gear that gave max HP
  (`EquipmentModifierTests.TakingOffMaxHitPoints_LeavesTheCurrentOnes`).

## Tests

- `EquipmentModifierTests`: Thor with the real sword, breast plate and shield.
- `ItemModifierContentTests`: an item's durability is no bonus through either loader, and is still on the loaded
  definition.

## Not this time

Weapons and shields that wear out and break (parked, with #120). The armor rating of something held in the
hand, which legacy doesn't count. The cash machine you can pick up. Any other change to
zone files.
