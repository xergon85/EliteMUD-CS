# World Content Schema (v1)

This schema stores game content as versioned files so Git can track changes. The runtime loads these files to build the world state. Player/runtime data remains in SQLite.

## Directory Layout
```
content/
  rooms/
    rooms.json
  mobs/
    mobs.json
  mob-classes/
    <id>.json          one file per mob class
  objects/
    objects.json
  zones/
    zones.json
  scripts/
    scripts.json
  rules/
    affects/
      **/<name>.json   one file per affect that skills can give, in any folder
    skills/
      **/<name>.json   one file per skill, in any folder
    spells/
      **/<name>.json   one file per spell, in any folder
  classes/
    <id>.json          one file per class
  races/
    <id>.json          one file per race
  progression/
    rules.json         experience rules shared by all classes
    xp-curves/<id>.json
    level-up/<id>.json
  meta/
    schema.json
```

## Common Conventions
- All entities include a numeric `id` that matches legacy vnums where applicable.
- All files use UTF-8 encoded JSON.
- `schema.json` declares schema version and optional build metadata.
- Bitfields in legacy data are stored as named flags.

## Schema Metadata
**File:** `content/meta/schema.json`
```json
{
  "version": 1,
  "createdUtc": "2026-01-17T00:00:00Z",
  "notes": "Initial schema for rooms/mobs/objects/zones/scripts."
}
```

## Rooms
**File:** `content/rooms/rooms.json`
```json
{
  "rooms": [
    {
      "id": 1,
      "name": "The Entry Hall",
      "description": "A simple stone hall with torchlight flickering along the walls.",
      "zoneId": 0,
      "sector": "Inside",
      "flags": ["Indoors"],
      "exits": [
        {
          "direction": "North",
          "targetId": 2,
          "description": "",
          "keywords": [],
          "exitFlags": ["IsDoor"],
          "keyId": null
        }
      ],
      "extraDescriptions": [
        {
          "keywords": ["torch", "light"],
          "description": "The torches burn steadily."
        }
      ],
      "specialProc": null,
      "roomPrograms": [],
      "crashRoom": false
    }
  ]
}
```

### Notes
- `zoneId` is the legacy zone number (from the `.zon` header), not the table index.
- `sector` maps to the legacy `SECT_*` enums.
- `flags` maps to legacy `room_flags` bits.
- `exitFlags` maps to legacy `EX_*` bits.
- `targetId` and `keyId` are legacy vnums (not rnums).

## Mobs (NPCs)
**File:** `content/mobs/mobs.json`
```json
{
  "mobs": [
    {
      "id": 1001,
      "name": "training dummy",
      "shortDescription": "a worn training dummy",
      "longDescription": "A worn training dummy stands here.",
      "description": "Stuffed with straw and stitched roughly.",
      "level": 1,
      "race": "Human",
      "class": "Warrior",
      "flags": ["Sentinel"],
      "affects": ["DetectInvis"],
      "alignment": 0,
      "stats": {
        "strength": 10,
        "dexterity": 10,
        "intelligence": 10,
        "wisdom": 10,
        "constitution": 10,
        "charisma": 10
      },
      "resources": {
        "hitDice": "1d1+1",
        "mana": 100,
        "move": 80
      },
      "combat": {
        "armor": 100,
        "hitroll": 1,
        "damroll": 1
      },
      "attacks": [
        {
          "type": "hit",
          "chance": 100,
          "damageDice": "1d1+1"
        }
      ],
      "triggers": { "kick": 5, "bash": 12 },
      "skills": { "dual-wield": 90, "parry": 0 },
      "saves": { "magic": 30, "magicResistance": 50 },
      "resists": [
        { "type": "CharmPerson", "percent": 100 },
        { "type": "Summon", "percent": "Level3" }
      ],
      "gold": 0,
      "experience": 0,
      "defaultPosition": "Standing",
      "sex": "Neutral",
      "actionScript": null,
      "specialProc": null,
      "programs": []
    }
  ]
}
```

### Notes
- `shortDescription`, a mob's or an object's, is most often read inside a sentence. When its first word is "a", "an" or "the",
  the game makes its first letter small, and gives a line that begins with it a capital. "The halfling" and "the halfling"
  read the same.
- `flags` maps to legacy `MOB_FLAGS` bits.
- `affects` maps to legacy `affected_by` bits.
- Mob format is normalized across legacy `S`, `A`, and classic layouts. The import writes only what the legacy file
  says: no `stats` for `S` and `A`, and for `A` no `resources`, `combat`, `attacks`, `gold` or `experience` either.
- **What a mob's file leaves out comes from its level** ([a mob by its level](intents/52-mob-by-level.md)), each value
  on its own, so write only what is special about the mob. A written `0` is 0. The divisions of the abilities round down.

  | Field | From the level | Level 1 | 10 | 30 | 109 |
  |---|---|---|---|---|---|
  | `resources.hitDice` | `1d<level>`, + level × 15 + 25 | 41 | 176-185 | 476-505 | 1661-1769 |
  | `combat.armor` | 100 - 10 × level / 1.8, decimals cut off | 94 | 44 | -66 | -505 |
  | `experience` | a tenth of what `mobXpCurve` needs at the level | 266 | 2,133 | 100,000 | 4,000,000 |
  | `gold` | level × level | 1 | 100 | 900 | 11,881 |
  | `stats.strength` | 9 + level / 10 | 9 | 10 | 12 | 19 |
  | `stats.intelligence`, `stats.wisdom` | 9 + level / 12 | 9 | 9 | 11 | 18 |
  | `stats.dexterity`, `stats.constitution` | 9 + level / 8 | 9 | 10 | 12 | 22 |
  | `stats.charisma` | 9 + level / 16 | 9 | 9 | 10 | 15 |
  | `combat.hitroll` | level / 1.9, decimals cut off | 0 | 5 | 15 | 57 |
  | the blow's dice | `1d6` to level 12, then `1d<level / 2>`; plus level / 2 | 1-6 | 6-11 | 16-30 | 55-108 |

- **`attacks` is the blows the mob gives** ([a mob attacks the way its file says](intents/53-mob-attacks.md)). One line
  is drawn at each blow: `chance` is how many of 100 rolls draw it, in order. The rest up to 100 goes to the first line,
  and what is above 100 is never drawn. A line is one of these:
  - **a blow**, by the same names as [a weapon's damage type](#a-weapons-damage-type-detailsweapondamagetype):
    `{ "type": "bite", "chance": 100, "damageDice": "6d20+30" }`. The name gives the word everyone reads, with a weapon in
    the mob's hand too. The dice are its damage, on top of its strength, `combat.damroll` and its weapon's dice;
  - **a spell**, `Attack_1` to `Attack_299`. No mob casts one yet, so it gives its first blow. `damageType` and
    `damageDice` stay as legacy wrote them; its dice are other numbers, and nothing checks them.
- A mob without `attacks`, or with no blow among them, has one blow from its level and its race: `Catbeast`, `Hound`,
  `Bird`, `Mount`, `MountFly` and `Flybeast` `bite`, `Bearbeast` `claw`, `Giant` `crush`, `Dragon` `whip`, `Insect`
  `sting`, and all others `hit`.
- A mistake in a line is an error at its field, such as `zones/zone_030_Test.json, mob 3098 (a troll), Attacks[1].Type`:
  a name that is none of these, a number, `null`, a skill as `Attack_372`, or no `type`
  (`Unknown mob attack`, with the closest name when one is near), or a `skill`, which goes in `triggers`, or a `chance` or
  a blow's `damageDice` that can't be read (`Malformed mob attack`). That line is left out, and the rest of the mob and its
  zone load.
- **`triggers` (optional) is the skills the mob may use instead of a blow**
  ([a skill can trigger instead of a blow](intents/56-triggers.md)): `{ "kick": 5, "bash": 12 }`. The name is the `slug` of
  the skill's file in `content/rules/skills`, and the number its chance, 0 to 100, at each attack the mob has.
  - The number replaces the chance the skill may have in its own file (`trigger`, see
    [A skill made by its file](#a-skill-made-by-its-file)). `30` is 30 of 100 rolls, whatever the percent the mob knows the
    skill at, and `0` is never. A skill without a chance in either place never triggers.
  - They are tried in the order they are written, and each rolls for itself. After them come the other skills the mob knows
    that have a `trigger` of their own, by number. The first that succeeds takes the place of the blow. With none, the mob
    gives a blow from `attacks`.
  - One is passed over, without a roll, unless the mob knows the skill (see
    [What a mob knows](#what-a-mob-knows-skills)) and can use it right now: bash takes a shield, `circle-around` a stabbing
    weapon, and `disarm-foe` a victim it can see wield something. So is one whose skill the game can't use as an attack, such as
    `taunt`, which is planned. It can be written all the same.
  - A skill that costs waiting (`waitStateRounds` in its file) can't trigger while the mob waits. After a bash in round 1
    it can bash again in round 3. It gives its blows meanwhile.
  - A mistake is an error at its trigger, such as `zones/zone_030_Test.json, mob 3098 (a troll), Triggers.bahs`: a name that
    is no skill (`Unknown mob trigger`, with the closest name when one is near), or a chance that isn't a whole number from 0
    to 100, or something else than an object (`Malformed mob trigger`). Only that trigger is left out.
- `resources.hitDice` is dice in quotes (`"60d10+10"`, `"2d6"`, `"3d8-4"`), or a whole number, with or without quotes
  (`5000` or `"5000"`), for a mob that always has the same. Each mob rolls its own hit points when it enters the world,
  at least 1. Anything else, such as an empty text, `null`, `-5`, `5.5` or `1e3`, is an error at the field, and the mob
  gets its level's hit dice.
- `gold` is the coins the mob has, and leaves in its corpse ([mobs carry gold](intents/74-mobs-carry-gold.md)): a whole
  number from 0, without quotes. `0` is none. Anything else, such as `-5`, `5.5`, `"55"` or `null`, is an error at the field
  (`Malformed gold`), and the mob gets its level's gold.
- `sex` is `Male`, `Female` or `Neutral`, in upper or lower case, and says whether texts call the mob "he", "she" or "it"
  ("spilling his blood and life"). Left out, it is `Neutral`. Anything else is an error at the field (`Unknown sex`), such as
  `zones/zone_030_Test.json, mob 3098 (a troll), Sex`, with the closest name when one is near. The mob is then `Neutral`,
  and the rest of it loads.
- `saves` (optional): the mob's own saves and magic resistance, each a percent chance, higher is better:
  `physical`, `mental`, `magic`, `poison`, `magicResistance`. From the legacy `R` line. One left out has legacy's
  default: level / 2 for the four saves, 0 for magic resistance. Leave the whole field out for all defaults.
- `resists` (optional): the legacy resistance list, one entry per spell, skill or weapon type. Loaded but not used
  yet. `percent` is -100 to 100, or `Level`, `Level2` or `Level3` (the mob's level once, twice or three times). An
  entry with another `percent` is skipped with a warning. `type` is:
  - a spell or skill by its legacy name in PascalCase (`CharmPerson`, `Sleep`, `Bash`, `Pierce`);
  - a weapon type as `Weapon` and its attack name (`WeaponPierce`, `WeaponHit`);
  - a save, as legacy lists them too (`SavingPhysical`, `SavingMental`, `SavingMagic`, `SavingPoison`,
    `MagicResistance`); an entry here doesn't change `saves`, as in legacy;
  - a legacy number with no name, as that number (`"614"`).
- `resistances` (string list) was written before `saves` and `resists`. It is ignored, with a warning when it isn't
  empty.

### What a mob knows (`skills`)
**A mob knows the skills of its class, and its own go before them, one skill at a time**
([a mob knows the skills of its class and its own](intents/54-mob-skills.md)). Each mob gets them when it enters the
world.

- `skills` (optional) is what is special about the mob: `{ "dual-wield": 90, "parry": 0 }`. The name is the `slug` of the
  skill's file in `content/rules/skills`, written exactly. The percent is 0 to 100, or `"Level"`, `"Level2"` or
  `"Level3"`: the mob's level once, twice or three times, at most 100. A written `0` says that the mob doesn't know a skill
  its class has. Leave the field out when the class says it all.
- `class` names the mob class. `MagicUser` is the class `magic-user`; upper and lower case and the hyphen don't matter. A
  mob without a class is `normal`. So is one whose class isn't there, with a warning (`Unknown mob class`).
- Mobs dodge if they know `dodge`, and parry if they know `parry` and wear a shield. A mob with `kick`, `bash`,
  `circle-around` or `disarm-foe` among its `triggers` uses it if it knows it. One that circles stabs only as well as it knows `backstab`.
  `unfair-fight`, `tail-lash`, `claw` and `pounce` happen by themselves for a mob that knows them,
  with nothing in `triggers`. `second-attack`, `third-attack` and `fourth-attack` give it more attacks in a round,
  by chance, and so does `dual-wield` with a weapon in the off hand, as for players. The other skills do nothing
  yet. They can be written all the same, and work the day the game has them.

**File:** `content/mob-classes/<id>.json`
```json
{
  "version": 1,
  "id": "thief",
  "name": "Thief",
  "skills": {
    "second-attack": "Level",
    "circle-around": "Level",
    "scout": 95,
    "track": 95
  }
}
```

- `id` is the file's name. `skills` is read just as a mob's own.
- `normal`, `magic-user`, `cleric`, `thief` and `warrior` must be there. One that is missing or can't be read is an error
  (`Broken mob class`), and its mobs get the skills of `normal`. Two files for one class, such
  as `magic-user.json` and `magicuser.json`, are an error too, and neither is used. Another class is a new file, with
  nothing to change in the code.
- A mistake in `skills`, a class's or a mob's, is an error at the skill, such as
  `zones/zone_030_Test.json, mob 3098 (a troll), Skills.doge` or
  `mob-classes/warrior.json, class warrior (Warrior), skills.doge`: a name that is no skill (`Unknown mob skill`, with the
  closest name when one is near), or another percent, such as `101`, `"90"` or `null` (`Malformed mob skill`). Only that
  skill is left out. `skills` that isn't an object is one error, and counts as not written.

## Objects
**File:** `content/objects/objects.json`

For `hold`, an object of type `Light` with the `Take` wear flag uses the light slot
(`act.obj2.c:914–916`). Preserve the imported flags. The game selects the slot at runtime.

```json
{
  "objects": [
    {
      "id": 2001,
      "name": "practice sword",
      "shortDescription": "a practice sword",
      "longDescription": "A practice sword rests here.",
      "description": "Blunted steel with a wrapped grip.",
      "type": "Weapon",
      "level": 1,
      "antiClass": "None",
      "extraFlags": ["NoDrop"],
      "wearFlags": ["Wield"],
      "values": [0, 1, 4, 3, 0, 20],
      "details": {
        "weapon": { "diceCount": 1, "diceSides": 4, "damageType": "slash", "durability": 20 }
      },
      "weight": 3,
      "cost": 10,
      "costPerDay": 0,
      "extraDescriptions": [
        {
          "keywords": ["sword"],
          "description": "The edge is blunted from practice."
        }
      ],
      "modifiers": [
        { "stat": "strength", "modifier": 1 }
      ],
      "bitvectors": [],
      "specialProc": null
    }
  ]
}
```

### Notes
- `extraFlags` maps to legacy `extra_flags` bits.
- `wearFlags` maps to legacy `wear_flags` bits.
- An object of type `Money` is coins: `details.money.amount`, or the first of `values` without it. A player who gets it has
  that much more gold, and no thing. Without an amount above 0 it is a thing like any other.

### A weapon's damage type (`details.weapon.damageType`)
What kind of blow the weapon gives, by name (upper and lower case are the same). It chooses the word everyone reads,
and the texts of a blow that kills or misses. A skill's file can require one (`wielding`, see
[A skill made by its file](#a-skill-made-by-its-file)), as backstab's requires `stab`. The types and their texts are
in `src/EliteMud.Game/DamageType.cs`; one added there can be used here at once.

| Name | Reads | Legacy's number |
|---|---|---|
| `hit` | hit | anything not below |
| `whip` | whip | 0, 1, 2 |
| `slash` | slash | 3 |
| `crush` | crush | 4, 5, 6 |
| `pound` | pound | 7 |
| `blast` | blast | 8, 9, 10 |
| `stab` | pierce | 11; the one a backstab takes. A mob's `resists` calls it `WeaponPierce` |
| `pierce` | pierce | 12; a mob's `resists` calls it `WeaponNoBsPierce` |
| `claw`, `bite`, `sting` | the same | none; for mobs' own `attacks` |

- Another name is an error (`Unknown damage type`, with the closest name when one is near), and so is a number, legacy's
  included, or `null`. A weapon without the field is an error too (`Missing damage type`). `--validate` reports each at
  its field, e.g. `zones/zone_030_Test.json, object 3061 (a sword), Details.Weapon.DamageType`. The weapon then loads as
  a `hit`, and the rest of the item and its zone load as usual.
- Only the legacy import knows the numbers. It writes the name, and a line in its log for a number not in the table. An
  item's raw `values` keep the number.
- A mob's blow has the same names, in its `type`. The `damageType` beside a mob's spell is something else: legacy's number
  for how it hurts. A blow and a skill have none.

### Bonuses (`modifiers`)
What an item adds to a stat while it is worn. Each entry names a stat by its key and gives the amount:

```json
"modifiers": [
  { "stat": "hitroll", "modifier": 3 },
  { "stat": "saving_magic", "modifier": 5 }
]
```

- `stat` is a key from the stat catalog (`EliteMud.Application.StatCatalog`, generated from the stats in
  `src/EliteMud.Application/Stats`), written exactly: `strength`, `dexterity`, `intelligence`, `wisdom`,
  `constitution`, `charisma`, `hitroll`, `damroll`, `armor_class` (flat; lower is better), `max_hit`, `max_mana`,
  `max_movement`, `saving_physical`, `saving_mental`, `saving_magic`, `saving_poison`, `magic_resistance`. A stat added
  to the catalog can be used here at once.
- A key that isn't a stat is an error (`Unknown item modifier`, with the closest key when one is near), and so is a
  stat items can't change, such as `to_hit` (`Read-only item modifier`), and so is an entry with no `stat` or no
  `modifier` (`Incomplete item modifier`; `0` written out is a bonus of 0), or one of the wrong JSON type, such as
  `"modifier": "3"` (`Malformed item modifier`; nothing is converted). A legacy bonus the game doesn't have yet
  (`age`, `weight`, `height`, `gold`, `experience`, `class`, `level`, the skill bonuses `jump` to `dive`,
  `bitvector2`) is a warning (`Inactive item modifier`) until the catalog has a stat with that key; `none` with 0 is
  nothing. The server still starts, without
  that one bonus; `--validate` reports each at its file, object and field, e.g.
  `zones/zone_030_Test.json, object 3050 (a ring), modifiers[1]`.
- Armor class from body armor isn't written here: an `Armor` item's `details.armor.armorClass` counts times its slot's
  factor (body 3, head and legs 2, others 1, from `wearFlags`).
- `details.armor.durability` and `details.weapon.durability` say how much the item can take before it breaks. They give
  the wearer nothing, and nothing uses them yet. An item that gives hit points has a `max_hit` bonus.
- The legacy import writes `modifiers`. The zone files it wrote before list bonuses as `affects`
  (`{ "location": "Hitroll", "modifier": 2 }`), which still load, with these spellings besides the keys (any case):
  `Str`, `Dex`, `Int`, `Wis`, `Con`, `Cha`, `Armor`/`AC`/`ArmorClass` (flat armor class), `SavingPhysical`,
  `SavingMental`, `SavingMagic`, `SavingPoison`, `MagicResistance`, `Hit`/`HP`/`MaxHit`, `Mana`/`MaxMana`,
  `Move`/`Movement`/`MaxMovement`. A number is not a location. An item with both lists is an error
  (`Mixed item modifier formats`) and only `modifiers` counts, except that an empty `"affects": []` beside
  `modifiers` is allowed (the import wrote one on every item). Either list, when written, must be a JSON array: one
  bonus without its brackets, or `null`, is a `Malformed item modifier` error at the list, and the item loads without
  it (and without the old list). An old entry needs its `location` and `modifier` too (`Incomplete item modifier`).
- An object is worn where `wearSlots` says, else `wearFlags` (both loaders), and its armor rating is scaled by the same
  slots.

## Zones (Resets/Spawns)
**File:** `content/zones/zones.json`
```json
{
  "zones": [
    {
      "id": 10,
      "name": "Training Grounds",
      "topRoomId": 1099,
      "lifespan": 60,
      "resetMode": "ResetAlways",
      "resetCommands": [
        {
          "command": "M",
          "ifFlag": 0,
          "arg1": 1001,
          "arg2": 1,
          "arg3": 2,
          "comment": "Load training dummy"
        }
      ]
    }
  ]
}
```

### Notes
- `resetMode` maps to legacy 0/1/2 values.
- `resetCommands` preserves the legacy tuple; loader can translate into typed actions.
- Optional `expanded` data can be added later for readability while keeping raw tuples.
- `ifFlag: 1` means "only run if the previous reset command succeeded" (legacy `last_cmd` in `reset_zone`).

### Grouped zone files (`zones/zone_NNN_Name.json`)
The server loads these. Each has a `Zone` block plus the zone's `Rooms`, `Mobs` and `Objects`.
Extra fields in the `Zone` block:
- `Active` (bool, default `true`): `false` keeps the zone's data but the server skips it. Zones the original
  game didn't load are imported as inactive (Clan Zone 1 and 2, the Dark Legion hall, Honeymoon Resort, Wedding
  Chapel). Set it to `true` to switch a zone on.
- `RoomRange` (`Min`, `Max`): the rooms the zone owns. Used to find a room's zone (e.g. `zreset` without a number)
  and to sweep objects from the zone's rooms on reset. Active zones use the legacy rule: from the previous zone's top
  room + 1 up to their own `TopRoomId`.
- `SourceFile`: the legacy file the zone was imported from, e.g. `zon/66.zon`.

### Legacy import decisions (`content/meta/legacy-import.json`)
The importer (`src/EliteMud.Cli`) follows the legacy `index` files, which list the files the original game loaded.
This config covers what the index can't decide:
- `skip`: files not to import at all, each with a reason (old copies of zones, e.g. Galaxy 93 and Gnome City 15).
- `activeZones`: zones missing from the snapshot's index that are live anyway (none at the moment; New Thalos turned
  out to be unfinished).
- `fixes`: corrections to legacy data, applied after parsing, each with a reason, e.g. setting an exit's door type.
  Every applied fix is written to `import-log.txt`.

### Content check (`content/meta/accepted-findings.json`)
The server checks the loaded world at startup and prints a summary (warning mode).
`dotnet run --project src/EliteMud.Server -- --validate` prints every finding and exits with the number of errors.
It reports broken references (exits, door keys, every reset type, portals), door keys nothing creates, zones that
can't be reached from the Temple, item bonuses that can't be bound to a stat, weapons without a known damage type (see
Objects), and hit dice, attacks, skills, sexes and mob classes that can't be read (see Mobs). Findings that were looked at and accepted go in
`accepted-findings.json`, each with a reason; an entry matches by category plus text in the location and message. An entry that matches nothing is
reported. A test fails on any open error or warning.

Each import writes `import-log.txt` next to its output, listing every skipped file, duplicate id and malformed
record, and prints a summary.

### Reset commands
| Command | Args (`arg1`, `arg2`, `arg3`) | Meaning | Server support |
|---|---|---|---|
| `M` | mob, max existing, room | Load a mob | Yes |
| `O` | object, spawn chance %, room | Load an object into a room | Yes |
| `G` | object, spawn chance % | Give an object to the last mob | Stub |
| `E` | object, spawn chance %, wear slot | Equip the last mob | Yes |
| `P` | object, spawn chance %, container object | Put an object in a container | Stub |
| `D` | room, direction, state (0 open, 1 closed, 2 locked) | Set one side of an exit's state. Works on any exit; closing a non-door makes a barrier that players can't open | Yes |
| `R` | room, number of exits | Shuffle the room's first N exits (mazes) | Yes |
| `L` | room, portal object, destination room | Load a portal (or reuse the one there) and set its destination | Yes |
| `A` | room, portal flags, key object | Set the room's portal state (1 closed, 2 locked) and the object needed to `activate` it (-1 none) | Yes |

### Portal objects
Objects of type `Portal` use their `values` as: `[0]` destination room, `[1]` flags (1 closed, 2 locked),
`[2]` key object needed to `activate` it (-1 none), `[3]` minimum level, `[4]` maximum level (-1 none),
`[5]` mud hours an activated portal stays open (-1 forever). Players use `enter <portal>` and `activate <portal>`.

## Scripts
**File:** `content/scripts/scripts.json`
```json
{
  "scripts": [
    {
      "id": "entry-hall-look",
      "hook": "OnLook",
      "when": { "roomId": 1 },
      "body": "emit('Dust motes drift lazily in the torchlight.')"
    }
  ]
}
```

## Ability identities

Every skill and spell file is version 1 and requires an integer `id`, a
nonblank `slug`, a nonblank `name` and an explicit `status`. Use the legacy
ID for game actions and saved practice. Use the case-sensitive slug for
builder references. Choose a stable slug such as `cure-light`. Neither the
filename nor the display name supplies it.

**No two abilities may share an ID, slug or name**, skills and spells together,
whatever their status, and whatever the case. Nor may one's name be another's
slug. Its own name and slug may be the same. Administrators type any of the
three (`skillset thor track 75`), so each must mean one ability. Abilities that
clash stop the server, and `--validate` reports each file, with the others:

```
Error  Abilities clash  rules/skills/shield.json, name (skill 900 'BLESS')  is 'BLESS', as at rules/spells/bless.json; the server doesn't start while two abilities share a number, name or slug
```

A file left out for another mistake still claims the ID, slug and name that can
be read from it. A file of another version claims only its ID.

- `active` defines an implemented ability available for play.
- `disabled` defines an implemented ability with the same mechanics and
  validation as an active one. Restoring `active` makes it playable on restart.
- `planned` accepts exactly `version`, `id`, `slug`, `name` and `status`, and for a
  skill `command` too, so that typing it says that it isn't available.
  Adding any other field is a validation error.

For example, a version 1 file for an ability whose implementation is pending
can contain only its identity.

```json
{ "version": 1, "id": 334, "slug": "hunt", "name": "Hunt", "status": "planned" }
```

Update earlier version 1 files with explicit slugs and statuses. The catalog
resolves planned and disabled entries for builder references. Game actions and
automatic skills require an active implementation. An administrator can set a
character's proficiency in a planned or disabled ability with `skillset`, which
warns that nobody can use it for now.
Saved proficiency and gain times remain keyed as before. During development,
`skills` and `spells` mark learned planned or disabled entries with a red `*`.

## Skills
**Files:** `content/rules/skills/`, one skill per JSON file, such as `kick.json`.

Each file has `version: 1` and one skill definition. The file name and its folder are for builders; the existing
integer `id` is the identity used by handlers and character saves. Move or rename a file without
changing that ID or the definition's meaning.

```json
{
  "version": 1,
  "id": 323,
  "slug": "kick",
  "name": "kick",
  "status": "active",
  "description": "A powerful kick attack that can start or continue combat",
  "waitStateRounds": 3,
  "command": "kick",
  "targetType": "SingleEnemy",
  "minimumPosition": "Fighting",
  "checks": [
    { "kind": "skill_roll", "chance": "return ((10 - div(victimAC, 10)) * 2) + random(1,101) <= skillPercent" }
  ],
  "onHit": [
    { "kind": "damage", "amount": "return math.max(1, level / 2)" }
  ],
  "messages": [
    {
      "hit": {
        "attacker": "Your boots need polishing again -- blood all over...",
        "victim": "$n wipes $s boots in your face!",
        "room": "$n wipes $s boots in the face of $N!"
      },
      "miss": {
        "attacker": "Your beautiful full-circle kick misses $N by a mile.",
        "victim": "$n makes a nice ballet step which plants a foot a mile above your head.",
        "room": "$n makes a nice ballet step which plants a foot a mile above $N's head."
      },
      "kill": {
        "attacker": "Your kick at $N's kidneys made $M die.",
        "victim": "$n kills you by kicking your kidneys in!",
        "room": "$N dies from $n's last kick in $S kidneys!"
      }
    }
  ]
}
```

(The real file has a second set of `messages`.) A skill is either made by its file, with `onHit`, or has a class in the
game, with `mechanics`. Backstab (315), kick (323), bash (324), disarm foe (345), unfair fight (363), circle around
(372), tail lash (377), claw (384) and pounce (385) are made by their files.

### Fields

- `version` - Required integer `1`.
- `id` - Required integer skill ID. IDs below 1 are warned and left out. A handler uses its existing `SkillId`.
  A file with `onHit` needs no handler, so a new attack skill is a file with a number of its own. A file with
  `mechanics` needs a class with its number.
- `name` - Required nonblank canonical name, looked up without regard to case. Two skills can't share a name (see
  Ability identities). What a skill can be typed as is its `command`.
- `description` - Optional. What the skill is, for its help text when skills get one. Nothing shows it yet.
- `waitStateRounds` - Optional, 0 without it. How many combat rounds, 0 or more, whoever uses a skill with `onHit` waits,
  player or mob; the other skills don't read it yet.
- `mechanics` - Required for active and disabled skills without `onHit`, and an error beside it. It has the formulas that
  the skill's class uses: `hitFormula` for rescue and track, and `activationFormula` and `effectFormula` for dodge and
  parry. `note` is optional, a comment for builders. The four extra attacks use CombatRound's legacy rolls and equipment
  check. Their recorded activation formulas remain out of execution. See [Formulas](#formulas).

A skill gets better at most once a minute, whichever it is, so no file says that. `type`, `category`, `skillgainCooldown`
and `minimumLevel`, and under `mechanics` `requirements`, `effects`, `damageFormula` and `damageMultiplierFormula`, are no
fields of a skill ([a skill file says only what the game reads](intents/66-skill-files-say-only-what-is-read.md)). A
file with one of them is reported, as for any unknown field, and the skill is left out. So is one with
`classRestrictions`: which classes learn a skill is in the [class files](#what-a-class-teaches-training).

### A skill made by its file

A file with `onHit` says what the skill does ([kick and bash from files](intents/60-kick-and-bash-from-files.md)).
These fields go with it, and are errors without it:

- `command` - Optional. The word that uses the skill when typed, of the letters a to z. It is also the
  one in "Backstab who?". A shorter word is up to each player's own `alias`. It takes the opponent's name, or nobody's in a fight: `kick orc`. A word that one of the
  game's commands has is an error. If two skills ask for the same word, both are left out. A
  file that is left out for another mistake asks for nothing. Without `command` the skill is only a trigger, or used by a
  command of the game, as `bash` is. A skill with `command` needs a `skill_roll` in `checks`.
- `onYourself` - Optional. What whoever types the skill at themselves is told. Without it that is "Aren't we funny
  today...".
- `onNobody` - Optional. What whoever types the skill is told when they name nobody who is there and are in no fight.
  Without it that is made from the word: "Kick who?".
- `trigger` - Optional. The skill happens by itself, instead of a blow, for any player or mob that knows it
  ([skills that trigger by themselves](intents/61-skills-that-trigger-by-themselves.md)). It is
  `{ "when": "attack", "chance": "return random(1,1000) < skillPercent" }`. `when` is the moment, and `attack` is the only
  one: the first blow of a fight, and every later one, the off hand's too. `chance` is a required formula of
  `SkillChanceInputs`, true if the skill happens. Skills are tried by number. A mob's own number in `triggers` replaces the
  chance. A skill that costs waiting isn't tried while its user waits. A formula that fails in play is logged, and the next
  skill is tried, or the blow comes.
- `targetType` - Required. `SingleEnemy`: the one who is named, or else the one the user fights. `Opponent`: the one the user
  fights, whatever is typed after the word. Whoever fights nobody is told `onNobody`, also when they name someone, and
  `onYourself` is never told.
- `minimumPosition` - Required: `Fighting` or `Standing`. Whoever is lower is told what every command tells them. A player
  without movement left is told "You are too exhausted.", whatever the skill, so no file says that.
- `requires` - Optional list of what it takes to use the skill, asked in order. When something is missing, whoever uses it is
  told its `message`, and nothing happens: no fight, and no wait. Each entry has a `message` and one of these:

  | Field | What it takes |
  |---|---|
  | `wearing` | something worn there, such as `Shield` or `Wield` |
  | `wielding` | a wielded weapon with this damage type, in one hand or both, by the type's name (see [A weapon's damage type](#a-weapons-damage-type-detailsweapondamagetype)) |
  | `victim` | `notFighting`: the victim is in no fight. `wielding`: the user can see that the victim wields something, in one hand or both, whatever it is ([something in your hands](intents/75-something-in-your-hands.md)) |

  The `message` of a `victim` entry can name the victim, with `$N` as in `messages`: "$N isn't wielding anything."

  What it takes of the user comes before the rules for who may be attacked, and what it takes of the victim after them. A
  trigger asks all of it too, and without it there is an ordinary blow.
- `checks` - Optional list of what decides whether the skill hits. They are asked in order, and the first that fails makes it a
  miss: the fight starts (see `missStartsFight`), and it costs the wait. Those after it aren't asked. Without `checks` the skill always hits, which is
  for one whose `trigger` has had its roll.

  | Kind | What it asks | Fields |
  |---|---|---|
  | `skill_roll` | the roll of the user's skill | `chance`: a formula of `SkillChanceInputs`, true if it passes |
  | `armor_roll` | whether the blow gets through the victim's armor, as any other blow has to. Someone asleep is always hit. A player's swing takes movement by the weapon's weight | none |

  The checks alone say whether it hits: whoever doesn't know the skill can try, with a `skillPercent` of 0. `level` is the
  user's and `victimLevel` the victim's. `victimAC` is the victim's armor class without spells and equipment. `victimAsleep` is true for whoever is asleep or worse, such as stunned.
  The user can get better at the skill when it hits, and also when it is `armor_roll` that fails after a `skill_roll` that passed.
- `onHit` - Required list of one or more effects, done in order. A hit always starts the fight first, whatever the effects
  are. An effect on a victim who has died or left by then isn't applied; one on the attacker is. They are
  described with the spells' (see [Spells](#spells)): `damage`, which spells use too, and `fall`, `wait`,
  `weapon_damage`, `use_skill`, `disarm` and `afflict`, which only skills can have. The `hit` text is read unless an effect
  tells the hit itself, as damage does. What `afflict` says only adds to it, so the `hit` is read before that.
- `missStartsFight` - Optional, `true` or `false`, and `true` without it. With `false` a miss is its text, its `onMiss` if it
  has one, and the wait: no attack, so no fight starts and nobody flees.
- `onMiss` - Optional list of effects. A miss is an attack for 0 damage first, which starts the fight, unless
  `missStartsFight` is `false`.
  A victim may flee from that by wimpy, and then, as for a hit, only the effects on the attacker are applied. Without
  `checks` nothing misses, so it is never used.
- `messages` - Required list of one or more sets of texts; one is drawn for each use. A set has `hit`, which is required,
  `miss`, which is required when the skill has `checks`, and `kill`, which may be left out: a kill is then told as a hit.
  Each has `attacker`, `victim` and `room`: a line, or a list of lines. `victim` in a `hit` may be left out, for a hit the
  victim doesn't notice, and `victim` and `room` in a `miss`, for one that only the attacker notices. They are act()
  templates (`$n` the attacker, `$N` the victim, `$p` the attacker's wielded weapon, `$P` what the victim wielded when the
  attack began). `$p` is an error in a skill that doesn't require a wielded weapon, and `$P` in one that doesn't require the
  victim to be `wielding`. Both are errors in `onYourself`, `onNobody` and the `message` of what a skill requires, where no
  weapon's name is filled in. The damage is added after the attacker's and the victim's last line, as in `[5]`, unless it is 0.

  A blind reader reads "someone" for `$n` and `$N`, and "something" for `$p` and `$P`. A line for the `room` that tells of something only seen is an object with
  the field `onlySeen`, and then whoever can't see the first one it names, `$n` or `$N`, doesn't read it at all. One that names
  neither is about the attacker ([who a blind character can see](intents/71-who-a-blind-character-can-see.md)). Only the `room` takes it: the attacker and
  the victim read all of theirs. It stands for one line, alone or in a list:

  ```json
  "room": [ { "onlySeen": "$n easily bashes $N." }, "$n sends $N sprawling with a powerful bash!" ]
  ```

Bash wears a shield, knocks its victim down for a round, and falls itself on a miss:

```json
"requires": [ { "wearing": "Shield", "message": "You need to have a shield, to bash something." } ],
"checks": [ { "kind": "skill_roll", "chance": "return random(1,101) <= skillPercent" } ],
"onHit": [
  { "kind": "damage", "amount": "return 10", "fallsTo": "Sitting" },
  { "kind": "wait", "rounds": 1 }
],
"onMiss": [ { "kind": "fall", "who": "self", "to": "Sitting" } ]
```

Backstab takes a stabbing weapon and a victim in no fight. Its own roll comes first, and then the blow has to get through the
armor ([backstab from a file](intents/65-backstab-from-a-file.md)):

```json
"command": "backstab",
"onYourself": "How can you sneak up on yourself?",
"requires": [
  { "wearing": "Wield", "message": "You need to wield a weapon to make it a success." },
  { "wielding": "stab", "message": "Only piercing weapons can be used for backstabbing." },
  { "victim": "notFighting", "message": "You can't backstab a fighting person, too alert!" }
],
"checks": [
  { "kind": "skill_roll", "chance": "return victimAsleep or random(1,101) <= skillPercent" },
  { "kind": "armor_roll" }
],
"onHit": [
  { "kind": "weapon_damage", "times": "return math.min(div(level, 10) + 1, 5)" }
]
```

Circle gets around behind someone in a fight, and then it is a whole backstab
([circle uses backstab](intents/68-circle-uses-backstab.md)):

```json
"command": "circle",
"onNobody": "Circle around whom?",
"requires": [ { "wielding": "stab", "message": "You have to wield a piercing weapon." } ],
"checks": [ { "kind": "skill_roll", "chance": "return victimAsleep or random(1,101) <= skillPercent" } ],
"onHit": [ { "kind": "use_skill", "skill": "backstab" } ],
"missStartsFight": false
```

Any skill can use another that way. The other skill has its own checks, effects and texts, and its user can get better at
both. The other's `requires`, `minimumPosition`, `trigger` and `waitStateRounds` don't count: the skill that uses it has
its own. On a hit its own `hit` is read first, and then the other skill's texts. Don't put `damage` or `weapon_damage` beside
`use_skill`: each of them tells the hit, so it would be read twice. If the other skill's texts name a weapon, with `$p` or
`$P`, require that weapon in the skill that uses it too: nothing else makes sure there is one.

Disarm takes the one its user fights, and only if they wield something. What they wield ends up on the floor, and nobody else
reads of a miss ([disarm from a file](intents/69-disarm-from-a-file.md)):

```json
"command": "disarm",
"onNobody": "You are not fighting anyone.",
"targetType": "Opponent",
"requires": [ { "victim": "wielding", "message": "$N isn't wielding anything." } ],
"checks": [ { "kind": "skill_roll", "chance": "return random(1,101) < skillPercent - victimLevel" } ],
"onHit": [ { "kind": "disarm" } ],
"missStartsFight": false,
"messages": [
  {
    "hit": {
      "attacker": "You send $S weapon flying.",
      "victim": "$n makes a quick manouver, disarming you.",
      "room": { "onlySeen": "$n easily disarms $N, sending $P flying." }
    },
    "miss": { "attacker": "You try to disarm your opponent but fail." }
  }
]
```

Tail lash can't be typed. It happens by itself, always hits when it does, and stuns:

```json
"waitStateRounds": 0,
"trigger": { "when": "attack", "chance": "return random(1,1000) < skillPercent" },
"onHit": [
  { "kind": "damage", "amount": "return level", "fallsTo": "Stunned" },
  { "kind": "wait", "rounds": 1 }
]
```

Claw hurts, and gives an affect that has [a file of its own](#affects), unless the victim's save helps them
([claw blinds](intents/70-claw-blinds.md)):

```json
"onHit": [
  { "kind": "damage", "amount": "return level" },
  { "kind": "afflict", "affect": "blindness", "duration": 1, "save": "saving_physical",
    "messages": { "victim": "You can't see!!!.", "room": { "onlySeen": "$N flails around blindly!" } } }
]
```

Every formula is worked out before anything happens, those of a skill that is used too. If one fails, nobody is hurt, falls, waits or loses movement, and the error is logged
with the skill and who used it.

### Moving from `skills/skills.json`

Move each existing entry to its own file under `content/rules/skills/`. Add integer
`"version": 1`, a stable slug and an explicit status to each entry;
remove the old bundle's envelope and its description. Keep the entry's ID, name, mechanics,
formulas and values, and leave out its `aliases` and the other fields that are none any more (see
[Fields](#fields)). Its class restrictions become rows in the [class files](#what-a-class-teaches-training). The retired `content/skills/skills.json` is reported once as an error and is never
read, even when it is alongside the new files. It cannot supply or restore a missing or invalid skill.

A missing or empty `rules/skills/` tree warns that there are no skill definitions; warnings alone pass `--validate`.
Each missing or invalid definition is unavailable. Character saves keep their proficiency and gain time by ID, so
restoring an active file makes the saved skill usable again without retraining.
Tumble is planned. It appears in the list once learned or set by an administrator, and does nothing yet.

### Checking the skill files

Startup and `--validate` use the same reader and report a finding once, with the content-relative file, the field as
written and the skill ID and name when they can be read:

```
Error  Malformed skill      rules/skills/defences/roll.json, mechanics.activatonFormula (skill 318 'dodge')  isn't a field of skill mechanics
```

| Finding | Severity | What it means |
|---|---|---|
| `Old skill file` | error | `skills/skills.json` exists. It is not read; move each entry under `rules/skills/`. |
| `Malformed skill file` | error | The file can't be read, isn't JSON, isn't an object, or discovery found a link or inaccessible entry. That file is left out. |
| `Malformed skill` | error | Missing or unsupported version, missing/invalid ID or name, unknown or repeated fields, wrong JSON types, null collection items, or invalid text. Also both `mechanics` and `onHit` or neither, an effect that doesn't bind, a missing text, a `command` without a `skill_roll` in `checks`, a `chance` outside `checks`, an unknown kind of check, a mistake in `requires` or `trigger`, `$p` or `$P` without the required weapon, an `onlySeen` for the attacker or the victim, without text or with another field beside it, another `targetType` than there are, or a `command` that is taken. Also a `use_skill` with a skill that can't be used, which may be left out for a mistake in its own file. The skill is left out. |
| `Abilities clash` | error | The file shares an ID, slug or name with another skill or a spell. Stops the server; see Ability identities. |
| `Skill left out` | warning | The ID is below 1, or the tree is missing or empty. |

Other readable files are still checked and loaded when one skill file is bad. A skill left out does not stop startup,
disable unrelated actions, or erase saved practice. Commands for unavailable skills are refused before costs, waits or
combat; a missing defence or extra swing is skipped. Broken formulas on loaded skills remain fatal startup rules and are
also reported by `--validate` at the file and field. So is a class that teaches a skill whose slug no file has (see
[What a class teaches](#what-a-class-teaches-training)): take the rows away with the file.

## Affects
**Files:** `content/rules/affects/`, one affect per JSON file, such as `blindness.json`
([claw blinds](intents/70-claw-blinds.md)).

An affect that several things can give, or that something can take away, has a file of its own. The file says what it is.
Whoever gives it, with the effect `afflict`, says for how long, what resists it and what is read then. An affect that only
one spell gives stays in that spell's file, with `apply_affect`.

```json
{
  "version": 1,
  "id": 1,
  "slug": "blindness",
  "name": "blindness",
  "blinds": true,
  "modifiers": [
    { "stat": "hitroll", "modifier": -4 },
    { "stat": "armor_class", "modifier": 40 }
  ],
  "wearOff": "You feel a cloak of blindness disolve."
}
```

- `version` - Required integer `1`.
- `id` - Required, 1 or more. Affects have numbers of their own, beside the skills' and the spells'. A save keeps it, so
  don't change it. No two affects can share one.
- `slug` - Required. What `afflict` names it by. No two affects can share one.
- `name` - Required. What `affects` shows, as "Blindness".
- `blinds` - Optional, `false` without it. Whoever has it is blind: `look` and `examine` show nothing, `score` says so, and
  they can't see anyone else ([who a blind character can see](intents/71-who-a-blind-character-can-see.md)), nor any thing
  ([something in your hands](intents/75-something-in-your-hands.md)).
- `modifiers` - What it changes, as in `apply_affect` (see [Spells](#spells)). Required unless it blinds.
- `wearOff` - Optional. What the one it was on reads when it ends.

Nobody has the same affect twice. Given again, it lasts the average of the hours left and the new ones, and its numbers
aren't doubled. Two different affects count together. A save keeps the affect's number, hours left and level, and the rest
comes from the file at login. If the file is gone by then, the affect is dropped, and the log says so.

A mistake is a `Malformed affect`, an error at its place in the file, at startup and in `--validate`. The affect is left out,
and so is every skill that gives it. An id or a slug that two files share leaves both out. The game starts all the same, but
a broken formula stops it, as elsewhere. No folder, or an empty one, is no mistake.

## Spells
**Files:** `content/rules/spells/`, one spell per file, such as `cure-light.json`

```json
{
  "version": 1,
  "id": 16,
  "slug": "cure-light",
  "name": "cure light",
  "status": "active",
  "description": "Channels healing energy to restore minor wounds",
  "type": "Healing",
  "school": "Healing",
  "manaCost": 8,
  "castTimeRounds": 1,
  "waitStateRounds": 1,
  "targetType": "SingleAlly",
  "minimumPosition": "Fighting",
  "effects": [
    { "kind": "heal", "amount": "return random(1, 8) + 1 + div(level, 16)" }
  ],
  "mechanics": {
    "note": "Cure Light heals 1d8 + 1 + level/16 HP"
  }
}
```

Each file is one spell, an object. Files can be in any folder under `rules/spells/` (`wards/divine/favor.json`),
named as the builder likes: the game reads every `.json` file there, and neither the name nor the folder means
anything to it. Moving or renaming a file changes nothing for players: a spell is its `id`. To make a new spell
from an old one, copy its file anywhere under `rules/spells/` and give the copy a fresh positive `id`, its own
`slug` and `name`. A link (to a folder or a file) isn't followed; it is an error at its path. A
file or folder whose name starts with a dot is skipped, so the `._bless.json` files macOS leaves beside copied files
aren't read. A `.json` name that isn't a regular file (a named pipe, a socket, a device) isn't opened; it is an
error at its path.

- `version` - `1`, the only version of a spell file, written as a number. A file without it, or with another (`"1"`,
  `2`, `99`), is an error at it, and nothing else in the file is read.
- `id` - the spell's legacy number (spells.h). Players can type it (`cast 16`), scrolls,
  wands and potions refer to it, and a character's spells are saved by it. Renaming a spell, or moving its file,
  keeps its `id`, so characters keep knowing it. Two files with one `id` stop the server (see Ability
  identities).
- `name` - legacy's name (`spells[]`, spellconst.c), which players type between quotes (`cast 'cure light'`). The start of
  it works too; if several playable spells fit, the lowest `id` wins. There are no aliases.
- Which classes learn the spell, and from which level, is in the [class files](#what-a-class-teaches-training). A spell
  with `classRestrictions` or `minimumLevel` is an error, and is left out. Casting it only takes knowing it.
- `manaCost` - what a cast costs. Losing concentration costs half, rounded down.
- `waitStateRounds` - combat rounds the caster waits, whether or not the spell works.
- `castTimeRounds` - not used yet.
- `targetType` - one of `Self`, `SingleEnemy`, `SingleAlly`, `AreaEnemy`, `AreaAlly`, `Room` (case doesn't matter;
  a number such as `"2"` isn't one). Missing: `Self`. Anything else: an error, and the spell is left out.
  `SingleEnemy` is a harmful spell, which the attack rules must allow. `SingleAlly` is for yourself if no one is named.
  What its effect does decides which it can be. `damage` takes `SingleEnemy` only, written out:
  missing, `null` or another target is an error at `targetType` (`is 'Self'; damage is for targetType SingleEnemy`), and
  the spell is left out. The other effects take `SingleAlly`.
- `minimumPosition` - the lowest position to cast it in: `Fighting` or `Standing` (so not in a fight). Missing or
  misspelled: a warning, and `Standing`. Not text: an error, and the spell is left out.
- `effects` - what the spell does, made of effects the engine knows, so a spell needs no code of its own. For now a
  spell has one effect:

  | Kind | What it does | Fields |
  |---|---|---|
  | `heal` | restores hit points, up to the target's maximum (legacy `mag_points`, magic.c:415); an amount below 0 restores nothing, and a target above their maximum keeps what they have; one that comes to no whole number fails as a duration does, below | `amount`: a number of `LevelInputs`, the hit points to restore. Casting supplies the caster's level, and a formula may use `random`: each cast rolls afresh. |
  | `damage` | takes hit points away from an enemy who doesn't resist it (legacy `mag_damage`, magic.c:125) | `amount`: a number of `LevelInputs`, at least 0, the damage before the save; a formula may use `random`. `save` (optional, `"none"`): the key of the saving throw that halves it. `resistedBy` (optional, `"none"`): `"magic"` lets magic resistance stop it. `fallsTo` (optional, `"none"`): the position it knocks the victim down to, `Stunned`, `Sleeping`, `Resting` or `Sitting`. |
  | `fall` | puts someone on the ground; whoever is stunned or worse stays as they are. Only for skills: in a spell it is an error at `kind`, and the spell is left out | `who`: `self`, the attacker, or `victim`. `to`: a position as in `fallsTo`. Both are required. A victim who is hurt by what knocks them down takes `fallsTo` instead, so that they fall before they try to flee. |
  | `wait` | makes the victim wait, and lose as many passes of the combat round. Only for skills, as `fall`: only someone in a fight loses passes, and a skill's hit has started one | `rounds`: a number of `LevelInputs`, at least 0; a formula may use `random`. |
  | `weapon_damage` | hurts an enemy as a blow with the attacker's weapon does, times a number: strength, damroll, the weapon's dice and effects, and more for a victim who lay down before the fight started. No save, dodge or parry. Only for skills, as `fall` | `times`: a number of `LevelInputs`, at least 0, made whole before the damage is multiplied; a formula may use `random`. |
  | `use_skill` | uses another skill on the same enemy: its checks, and then its hit or its miss, with its own texts. See [A skill made by its file](#a-skill-made-by-its-file). Only for skills, as `fall` | `skill`: the `slug` of an active skill with `onHit`. Not the skill itself, and not one that uses a skill. |
  | `disarm` | knocks what the victim wields, in one hand or both, to the floor of the room they are in, whatever it is (legacy `do_disarm`, act.offensive.c:797). What they hold in the other hand stays, and from empty hands nothing falls. It tells nothing itself, so the skill's `hit` is read. Only for skills, as `fall` | none |
  | `afflict` | gives an enemy an affect that has [a file of its own](#affects), unless a save helps them; one that is on is renewed to the average of the hours. Only for skills, as `fall` | `affect`: the affect's `slug`. `duration`: a number of `LevelInputs`, at least 0, the game hours it lasts; it may use `random`. `save` (optional, `"none"`): the key of the saving throw that keeps it away. `messages` (optional): `victim` and `room` text, read when it lands. `room` takes what it takes in a skill's `messages`: a line of text, or `{ "onlySeen": "..." }` for one that whoever can't see the first one it names doesn't read, or a list of these, each sent by itself. An empty list and a blank line are errors; `""` alone is no line. |
  | `apply_affect` | gives the target bonuses to stats for a time, as one affect of the spell with one timer (legacy `mag_affects`, magic.c:526); a recast while it is on renews its time | `duration`: a number of `LevelInputs`, at least 0, the game hours it lasts; it may use `random`, rolled once per cast. `modifiers`: a list of one or more `{ "stat", "modifier" }`, each a stat effects can change, by its key (as an item's bonuses), and a number of `LevelInputs` without `random`; each stat once per effect. `renewal` (optional, `"average"`): how a recast renews the time left. `messages` (optional): `recipient`, `room` and `wearOff` text. |

  **Damage.** Burning hands (5), lightning bolt (30), magic missile (32), mind jab (79) and gravity focus (90) are
  `damage`:

  ```json
  {
    "kind": "damage",
    "amount": "return random(1, 6) + random(1, 6) + random(1, 6) + math.min(level, 20)",
    "save": "saving_mental",
    "resistedBy": "magic"
  }
  ```

  `save` is `saving_physical`, `saving_mental`, `saving_magic`, `saving_poison` or `none`: any stat the game lists as a
  saving throw. Missing, it is `none`. Misspelled, or a stat that isn't a saving throw (`hitroll`, `magic_resistance`),
  is an error at the field and leaves the spell out, and no stat can have the key `none` (ESTAT010, when the game is
  built). **Magic resistance has to be asked for:** without `"resistedBy": "magic"` nobody resists the damage, so a new
  damage spell should have it.

  The content chooses how much, what resists it and which save; the game decides what they do. The attack rules must allow
  the target before anything is spent. Once the spell is paid for, the target's magic resistance comes first if
  `resistedBy` names it, whatever the `save`: a spell it stops does no damage and starts no fight. Then the save, if one is named, is rolled once and
  halves the damage, rounded down. A hit for 0 still starts the fight. An `amount` that comes to no number, below 0
  or beyond a whole number as it is cast is handled as a duration is, below: nothing is spent but the wait, and
  nothing is rolled against the target.

  Cure light (16) and cure critic (15) are heals; armor (1) and bless (3) are `apply_affect`:

  ```json
  {
    "kind": "apply_affect",
    "duration": 6,
    "renewal": "average",
    "modifiers": [
      { "stat": "hitroll", "modifier": 2 },
      { "stat": "saving_magic", "modifier": 5 }
    ],
    "messages": { "recipient": "You feel righteous.", "wearOff": "You feel less righteous." }
  }
  ```

  **Timed affects.** The affect lasts while its hours count down, one each game hour; the hour it is at 0 is its
  last, and it goes the hour after (legacy affect_update), so a duration of 6 lasts 7 ticks. A spell's affect is one
  per character: cast again while it is on, it gives the fresh bonuses, at the new caster's level, and its renewal
  policy decides the time. `average`, the only one, is halfway between the hours left and a fresh cast's, rounded
  down: bless with 2 hours left is renewed to (2 + 6) / 2 = 4, and with 6 left stays 6. Two spells that change the
  same stat both count. A save keeps the affect's spell, hours left and level, never its bonuses or its lines: they
  are the content's when the character logs in, so a changed bonus reaches everyone who has it, for the time they
  had left. A saved affect whose spell the content no longer has, or can't cast, is dropped when the character logs
  in, with a warning that has what was saved. Once the spell is back it has to be cast again; how well the character
  knows it is kept.

  **Each stat once.** One effect changes a stat once: a second `armor_class` in the same `modifiers` leaves the spell
  out (`effects[0].modifiers[1].stat (apply_affect) is 'armor_class' a second time; an effect changes each stat
  once`), so what a spell gives a stat is written in one place. Two spells that change the same stat still both
  count.

  **A duration that comes to no number of hours.** A `duration` formula is checked as it is worked out, before it is
  made whole: below 0 (`-0.5` included), not a number (`0/0`, `1/0`) or beyond what a whole number can hold
  (`1e12`, and `2147483647.5`, as the most is 2147483647) is the content's mistake. The cast then does nothing: the
  caster is told `Something is wrong with that
  spell, and nothing happens.`, pays no mana, learns nothing, and keeps the wait of a cast; the target keeps what
  they had; the error is logged with the formula's name (`<spell>.effects[0].duration`). A positive fraction is its
  whole hours (`3.7` is 3). A `modifier`, and a heal's `amount`, are checked the same way, but for the least: one
  that comes to no number or beyond a whole number fails, and a negative one is a bonus below 0 (`-3.7` is −3), or a
  heal that restores nothing. Any formula of a spell that gives
  an error as it is cast is handled so, before anything is spent. That includes one that loops or calls itself
  without end at the level it is cast at, which its limits stop (see Formulas); the check at startup works out one
  sample, so it needn't meet that branch.

  **Messages.** All three are optional; one left out, or `""`, is the game's own line. `recipient` is what the
  target is told instead of `You cast <spell> on <target>.`/nothing (the caster is still told that they cast it on
  someone else); `room` is what the others in the room see, besides the magic words; `wearOff` is what the target is
  told when it ends, instead of `The <spell> spell wears off.`, and a mob is told nothing. Each is an act() template
  (`$n` the caster, `$N` the target; in `wearOff` both are the one it was on, `you` to them, since a saved affect
  doesn't keep who cast it) and may hold a choice, `{less protected^little exposed^less armored}`, picked
  for each one who sees it, when they see it. A spell that has `effects` can be cast only if the engine
  can run all of them: an unknown `kind`, a field the kind doesn't take, a missing `amount`, a value of the wrong
  type, more than one effect, or another `targetType` leaves it out, an error (see Checking the spell file) naming
  its number, name and why (`effects[0] has unknown kind 'sparkle' ...`). It tells every problem of the effect, each
  at its path, such as `effects[0].amount (heal) is true; it takes a whole number, or a
  formula of level`. A field that is `null` counts as not written; a field written twice in one object leaves the spell
  out (`effects[0] (heal) has amount twice`), and so does `kind` written twice (`effects[0] has kind twice`). A field
  a kind lets the content leave out takes the kind's default, which is read like a written value and checked when the
  game starts. The rest of the content loads. A spell left out is
  still defined: `spells` shows it to those who know it, and characters keep knowing it, but `cast`
  doesn't offer it. A broken `amount` formula on a spell that can be cast stops the server, as any formula does.

  **Numbers.** A number field, such as `amount`, takes either form:

  | Written | Is |
  |---|---|
  | `"amount": 7` | the whole number 7 at every use. A fraction (`2.5`, `7.0`) or a number beyond what a whole number can hold (about ±2.1 billion) leaves the spell out. |
  | `"amount": "return 7 + div(level, 4)"` | a formula (see Formulas), worked out at each use with the field's inputs. |

  Text is always a formula: `"amount": "7"` isn't Lua and stops the server as a broken formula, named by its file
  and path (`rules/spells/meadow-mend.json, effects[0].amount (spell 999 'meadow mend')`). `true`, an object or a list is the wrong type. A kind says for each number
  whether its formula may use `random`; one whose number is kept and worked out again later, such as a bonus, may
  not, and the check refuses it by any name (`random`, `math.random`, `local m = math; m.random`), saying the formula
  `uses random, which it can't`; so does `randomseed`, and `math["random"]` (text elsewhere, as in `#"random"`,
  doesn't count); a name built or kept in a variable while it runs
  (`math["ran" .. "dom"]`) fails when it runs.
- `mechanics` - a `note` for builders, and the fields of content written before effects, below. A damage spell's
  `damageFormula` was one and is no longer read: it is an unknown field, which leaves the spell out. Write a `damage`
  effect with that `amount`, the `save` the spell's class used to choose, and `"resistedBy": "magic"`.
  Whether a cast fails is no formula: it is the same roll for every spell (`SpellCasting`).
- A spell without `effects` can't be cast, and is left out with an error.

**Content written before effects.** Before `effects`, a heal was `mechanics.healingFormula`. A spell written that way, without
`effects`, is still read as one `heal` with that `amount`, for a `targetType` of `Self` or `SingleAlly`, so older
content keeps working; its formula is checked as `<name>.mechanics.healingFormula`. Another target leaves it out
with an error. A spell with both `effects` and a `healingFormula` is left out with an error, since it says two
things.

Armor (1) and bless (3) were classes, with `mechanics.durationFormula` and `armorClassBonusFormula`, or
`hitrollBonusFormula` and `savingMagicBonusFormula`. Written that way, without `effects`, either is read as the
`apply_affect` above, its numbers the formulas where written and the class's numbers (24 and −20; 6, +2 and +5)
where not; a formula is checked as `<name>.mechanics.<field>` (`armor.mechanics.armorClassBonusFormula`). Either
with `effects` and one of those formulas is left out with an error (`it has effects and a mechanics.durationFormula, the old way to write a
timed affect; keep one`), and so is armor or bless without `effects` but with a `healingFormula` beside one of them
(`it has a mechanics.healingFormula and a mechanics.durationFormula, two ways to write what it does; keep one`).

Roll dice separately: 3d8 is `random(1, 8) + random(1, 8) + random(1, 8)`, not `random(3, 24)`.

#### Moving from `spells/spells.json`

Through [#184](https://github.com/xergon85/EliteMUD-CS/pull/184) every spell was an entry of `content/spells/spells.json`,
`{"version": 2, "description": ..., "spells": [...]}`. That file is no longer read: if it is there, it is one error,
`spells/spells.json: is no longer read: each spell is a file of its own under rules/spells/ now`, and none of its
spells counts, even one that has no file of its own. To move a spell, take its entry out of the list, add
`"version": 1`, a stable slug and an explicit status, and write it as a file of its own. Bless was:

```json
{
  "version": 2,
  "description": "Spell metadata for EliteMUD",
  "spells": [
    { "id": 1, "name": "armor", ... },
    { "id": 3, "name": "bless", "description": "Invokes divine favor to enhance combat prowess", ... }
  ]
}
```

and is `content/rules/spells/bless.json`:

```json
{
  "version": 1,
  "id": 3,
  "slug": "bless",
  "name": "bless",
  "status": "active",
  "description": "Invokes divine favor to enhance combat prowess",
  ...
}
```

When every spell has its file, delete `spells/spells.json`. Saves need nothing: they keep each spell's `id`.

#### Checking the spell files

Startup and `--validate` read the files the same way and tell the same findings. Each names the file, from the
content folder, the path in it, and the spell's id and name when they can be read, then what is wrong:

```
Error	Malformed spell	rules/spells/cure-light.json, manaCost (spell 16 'cure light')	is an object; it takes a whole number
Error	Spell can't be cast	rules/spells/wards/divine/bless.json, effects[0].renewel (spell 3 'bless')	effects[0] (apply_affect) has 'renewel', which apply_affect doesn't take
```

| Category | Severity | What it is |
|---|---|---|
| `Old spell file` | error | `spells/spells.json` is there. It isn't read; see Moving from `spells/spells.json`. |
| `Malformed spell file` | error | A file that can't be read, isn't JSON (with the parser's line and column) or isn't an object, or a folder under `rules/spells/` that can't be listed, a link there, or a `.json` name there that isn't a regular file. The file is left out; the other files are read. |
| `Malformed spell` | error | A file without `version` or of another version, without `id`, with a `targetType` that names no target, a field of the spell or of `mechanics` that is of the wrong JSON type, that it doesn't take, or that is written twice (names match without regard to case, as always, and the path names the field as written), or text that isn't valid Unicode (`"\uD800"`). The file is left out; the others are read. |
| `Abilities clash` | error | The file shares an `id`, `slug` or `name` with another spell or a skill, broken files included: each is told, with where the others are. Stops the server; see Ability identities. |
| `Spell can't be cast` | error | A spell that was read, but that has no effects, or whose effects don't bind or aren't for its `targetType` (each problem at its path, `effects[0]...`, or for content written before effects at the `mechanics` field it came from), or that writes a heal or timed affect two ways. It is left out of play as described above. |
| `Spell left out` | warning | An `id` below 1, or no spell file at all (`rules/spells` missing or empty, and no `spells/spells.json`). |
| `Spell default used` | warning | A missing or misspelled `minimumPosition`, read as `Standing`. |

An effect's fields are its kind's: the reader keeps them as written and the kind's declaration binds them, so a
misspelled optional field (`renewel`) is an error, never its default. A spell left out by any error is still
known to characters who learned it: a save keeps its number, proficiency and gain time, and a repaired file
gives them back. A spell left out when read isn't in `spells`; one left out when bound
is, as before. Each file left out, or refused when bound, is one disabled spell in the summary below.

At startup each finding is logged once, at its severity, then a summary: `*** Spell content: 4 error(s), 2 warning(s), 4 spell(s)
disabled. The game starts with the 3 it can use. For every detail run: dotnet run --project src/EliteMud.Server --
--validate ***`. `--validate` prints them with the world's, counts each error once in its summary and exit code,
and passes with warnings alone. With no skill definitions, handlers that need metadata are unavailable,
unrelated commands, combat and spells remain usable, and `--validate` has one `Skill left out` warning. A
broken formula on a loaded skill still stops startup, as do broken class, race and progression rules. A spell's broken formula is
told at its file and field, as a spell finding is: `rules/spells/magic-missile.json, effects[0].amount (spell 32
'magic missile')`.

### Formulas
- Formulas are Lua and must `return` a value: a number, or true/false for a `chance`.
- **Variables:** each formula slot gets a fixed set of variables, in camelCase, from its input record
  (`src/EliteMud.Application/Formulas/FormulaInputs.cs`, or a record nested in the skill/spell class):

  | Inputs | Variables | Used by |
  |---|---|---|
  | `LevelInputs` | `level` | skill damage formulas, the `amount` of a heal and of damage, a `wait`'s `rounds`, a `weapon_damage`'s `times`, and an `apply_affect`'s `duration` and `modifier` |
  | `SkillChanceInputs` | `skillPercent`, `level`, `victimLevel`, `victimAC`, `victimAsleep` (true or false) | the `chance` of a `skill_roll` and of a `trigger`, in a skill made by its file |
  | `SkillCheckInputs` | `skillPercent` | the hit checks of the other skills |
  | `DefenseCheckInputs` | `damage`, `skillPercent` | dodge/parry activation |
  | `DefenseEffectInputs` | `damage`, `level` | dodge/parry effect |
  | `GainCapInputs` | `needed`, `level` | the most XP one gain can give |
  | `LevelUpInputs` | `level`, `str`, `int`, `wis`, `dex`, `con`, `cha` | level-up gains (`level` is before advancing) |
  | `NoInputs` | none | constant formulas, e.g. `return 10` |
- **Built-ins:** `math` (Lua's), `random(min, max)` (inclusive, like legacy `number()`; a range it can't roll, such as `random(level, 10)` above
  level 10, is a formula error), and `div(a, b)`: integer
  division truncating toward zero, like C. Lua's `/` is real division, so use `div` where legacy C divides integers
  (e.g. kick: `div(victimAC, 10)`; -55 / 10 is -5 in C, -5.5 with `/`).
- **Sandbox:** formulas can only use their variables and the built-ins; there's no file, OS or code-loading access, and
  `math` is read-only.
- **Limits:** every formula has the same limits, set in the game and not in content: at most 100000 steps (Lua
  instructions) for one use, and calls 200 deep, the formula itself the first (see below). The longest shipped formula
  takes about 50 steps and calls nothing. One that reaches a limit is stopped there and fails, named by its slot:
  `formula kick.checks[0].chance ("...") didn't finish within 100000 steps; it may loop without end.` or `... went more
  than 200 calls deep; it may call itself without end.` It is never worked out again for that use, nor taken as 0,
  false or a success. Where it fails is as for any formula error: at startup and in `--validate` it is a broken formula;
  in a cast the spell does nothing but cost its wait; in any other command the player is told `Something is wrong
  with that, and it stops here.` and can go on; in a fight that swing ends, logged; in a kill's experience the killer gains
  nothing from that kill, logged; a saved affect at login is dropped, logged, and the others load. Steps are counted, not time or
  memory: a formula building a long string, and the time it takes to compile the text, aren't limited. The depth is
  read every 100 steps, and a formula fails when it is found deeper than 200: calls that go a little past 200 and come
  back between two reads pass, and none gets far past it.
- **Whole numbers:** a number formula's result is made whole, toward 0 (`3.7` is 3, `-3.7` is −3), but first it must
  be a number (not `0/0` or `1/0`) between −2147483648 and 2147483647, the fraction included: `2147483647.5` and
  `-2147483648.5` are beyond them. This holds for every number formula, a spell's, a skill's and a level gain alike;
  a field may ask for a least value on top (0 for damage and a duration), and no other. One that comes to another
  number fails, named by its slot, with the number and why: `Formula kick.damageFormula (return 1e12) came to
  1000000000000, beyond the whole numbers the game can count.` or `... came to NaN, which is no number.` It is
  never clamped or worked out again, and where it fails is as for a formula that doesn't finish, above. What Lua
  works out on the way, `level / 2` included, may be any number; only what the formula returns is checked.
- **Checked at startup:** every name a formula reads must be one of its variables or a built-in, checked in every branch
  without running it. Then one sample run catches syntax errors and the result type of the branch it takes. Any
  problem stops the server with a message naming the formula; `--validate` reports them too. The sample run checks a
  number as every use does (see Whole numbers): an `apply_affect`'s `"duration": "return -1"`, a `"modifier":
  "return 1e12"` or a level-up's `"manaGain": "return 1/0"` stops the server (`Formula bless.effects[0].duration (return -1) came to -1, below the least it
  takes, 0.`). A branch the sample doesn't take is still checked when it is cast. The result type of
  branches the sample doesn't take isn't guaranteed; the content editor's live preview covers that.


## Classes, Races and Progression

Generated from the legacy source by `elitemud-import rules <legacy> <content>` (log in
`content/meta/legacy-rules-import-log.txt`), then edited as content. One file per item; the file name is the `id`.
Loaded by `RulesContentLoader` into one `RulesContent` snapshot. Every problem below stops the server at startup and
is listed by `--validate`.

Class and race IDs are stable string keys. Preserve the legacy menu letters in
`menuKey` independently of the ID. A new entry can take an unused letter.
The [progression plan](plans/levelling-and-classes.md) distinguishes fields
already loaded from values still to be used at character creation.

### Class (`content/classes/<id>.json`)
| Field | Type | Notes |
|---|---|---|
| `id` | string | e.g. `paladin` |
| `name`, `abbreviation` | string | abbreviation keeps legacy colour codes (`#bPa#N`) |
| `legacyNumber` | int | the legacy CLASS_ number, for importing player files |
| `menuKey` | string | letter picked at character creation (legacy: `'a'` + class number − 1); unique |
| `xpCurve` | string | id of an XP curve; must exist |
| `levelUpProfile` | string | id of a level-up profile; must exist |
| `primeStats` | string[] | `str`, `int`, `wis`, `dex`, `con`, `cha` |
| `strengthBonus` | bool | gets exceptional strength (18/xx) |
| `thac0LevelDivisor` | int | THAC0 is 20 − level / this (legacy `get_thaco()`: 3 for fighters, 4 for the rest); at least 1 |
| `training` | `{skills, spells}` | what the class teaches, see below; not generated, and kept when the import writes the file again |
| `titles` | `{male, female}`[] | exactly 40 rows, one per 3 levels as in legacy `titles[][]` |

### What a class teaches (`training`)

```json
"training": {
  "skills": [
    { "skill": "backstab", "minLevel": 5, "maxProficiency": 95, "practiceFactor": 10 }
  ],
  "spells": []
}
```

A row is something the class can learn. A class that can't learn it has no row for it. A class that learns nothing yet has
two empty lists, or no `training`; a list that is left out is empty. The lists are checked, but nothing in play uses them yet
([a class says what it teaches](intents/67-class-says-what-it-teaches.md)). Every row has all four fields:

- `skill`, or `spell` in `spells` - The slug of the skill or spell, as its file has it. It can be planned, turned off, or left
  out for a mistake in its own file. The same one can't be twice in a list.
- `minLevel` - The level from which the class can learn it, 1 or more.
- `maxProficiency` - How well the class can learn it at most, 1 to 100.
- `practiceFactor` - 1 or more. A higher number is meant to give more for each practice, as legacy's `difficulty` did.

Each mistake is told with the file, the list, the row and the field:

```
Error	Broken rules content	classes/ninja.json: training.skills[0].skill is 'bakstab', but no skill has that slug
```

A slug isn't checked against skills when the content has no skill file at all, nor against spells when it has no spell file.
A skill or spell file of another version is left out, but the classes still know its slug.

No field of a class, race or progression file can be written twice, whatever the case: the second would silently replace the
first, such as everything a class teaches.

### Race (`content/races/<id>.json`)
| Field | Type | Notes |
|---|---|---|
| `id`, `name`, `titleName`, `legacyNumber` | | as for classes |
| `availability` | string | `creation`, `granted`, `remort`, `unused` or `unknown` |
| `availabilityNote` | string? | how a non-creation race is obtained |
| `menuKey` | string? | letter picked at character creation (legacy race menu); required and unique for `creation` races, absent for the others |
| `statMax` | `{str, int, wis, dex, con, cha}` | racial stat maximums |
| `start` | `{hp, mana, move}` | starting points |
| `allowedClasses` | string[] | class ids; each must exist |
| `averages` | `{age, heightInches, weightPounds}` | |

### XP curve (`content/progression/xp-curves/<id>.json`)
- `thresholds`: XP needed for each level 1–109, exactly 109 values (index 0 = level 1).
- `legacyRows`: the legacy XP column the thresholds were generated from (reference only).
- `classes`: the classes using this curve. Must match the classes whose `xpCurve` is this id.

### Level-up profile (`content/progression/level-up/<id>.json`)
- `hpGain`, `manaGain`, `moveGain`: number formulas with `LevelUpInputs` (see Formulas).
- `source`: where in legacy the formulas come from.
- `classes`: as for XP curves, must match the classes using this profile.
- All three formulas are required.

### Progression rules (`content/progression/rules.json`)
Hand-written, not generated by the import.
- `maxGainFormula` (required): the most XP one gain can give, with `GainCapInputs`. Legacy:
  `return div(needed, 10 + div(level, 15))`.
- `mobXpCurve` (required): id of the XP curve for mobs, since they have no class. A mob whose file gives no
  `experience` has a tenth of the curve's value at its level.
  Legacy: `fighter` (exp_needed uses the warrior row for NPCs).
- `source`: where in legacy the rules come from.

## Flag Maps (v1)

### Room Flags
- `Dark`, `Death`, `NoMob`, `Indoors`, `Lawful`, `Neutral`, `Chaotic`, `NoMagic`,
  `Tunnel`, `Private`, `GodRoom`, `ZeroMana`, `Dispell`, `Silent`, `InAir`,
  `PkOk`, `Arena`, `Regen`, `NoTeleport`, `NoScry`, `NoFlee`, `Damage`,
  `NoTrack`, `NoSweep`, `NoScout`, `NoSleep`, `NoSummon`, `NoQuit`, `NoDrop`

### Exit Flags
- `IsDoor`, `Closed`, `Locked`, `ResetClosed`, `ResetLocked`, `PickProof`,
  `Trap`, `Wall`, `BashProof`, `MagicProof`, `PassProof`, `TrapSet`, `Secret`, `Broken`

### Sector Types
- `Inside`, `City`, `Field`, `Forest`, `Hills`, `Mountain`, `WaterSwim`,
  `WaterNoSwim`, `Underwater`, `Air`, `Void`, `Desert`, `FoulWaste`,
  `FoulMountain`, `IcyUnderwater`, `FoulWaterNoSwim`

### Mob Flags
- `IsNpc`, `Sentinel`, `Scavenger`, `IsAggressive`, `StayZone`, `Wimpy`,
  `AggressiveEvil`, `AggressiveGood`, `AggressiveNeutral`, `Memory`, `Helper`,
  `NoCharm`, `NoSummon`, `NoSleep`, `NoBash`, `NoBlind`, `Hunter`, `Murderer`,
  `Wielding`, `AggressiveNeutral2`, `AggressiveGood2`, `AggressiveEvil2`,
  `AggressiveCleric`, `AggressiveMage`, `AggressiveThief`, `AggressiveWarrior`

### Affect Flags
- `Blind`, `Invisible`, `DetectAlign`, `DetectInvis`, `DetectMagic`,
  `SenseLife`, `Sanctuary`, `Group`, `Curse`, `Light`, `Poison`,
  `ProtectEvil`, `Sleep`, `Sneak`, `Hide`, `Charm`, `Infrared`,
  `Berserk`, `Hover`, `Fly`, `BreathWater`, `Regeneration`

## Future Extensions
- Split large files into sharded chunks per zone/area.
- Add localization dictionaries for multi-language text.
- Attach binary assets via `assets/` with manifest references.
