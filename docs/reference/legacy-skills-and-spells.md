# Legacy skills and spells

Use this index to find the original rule before porting it. Locations refer to
the frozen C source in `~/Dev/elitemud-index`. From there, run
`cscope -d -L -1 get_mob_skill` for a definition or `cscope -d -L -3 improve_skill`
for callers. For an `ACMD` or `SPECIAL`, search the macro invocation with `-4`.

These are legacy behaviours. Check the [intents](../intents/) for deliberate
differences and the [spell vision](../vision/content-driven-spells.md) for design decisions.
See the [implementation status tables](spell-and-skill-status.md) for current gameplay
coverage and the mapping between legacy and C# skill IDs.

## Numbers and lookup

| Source | What to check |
| --- | --- |
| `spells.h:15,170,195–196,264` | Armor is 1, skills begin at 300, kick is 323 and bash is 324. Combat message types begin at 400. |
| `utils.h:371` | `GET_SKILL` reads the character's array, falls back to the mob lookup, then to zero. |
| `spec_procs.c:120–151` | For table lookup, subtract one from a spell number or `SKILL_START` from a skill number. Check each eligible class at its own level. |

Keep those offsets in legacy readers. The port [remembers spells by number](../intents/19-spell-id.md)
even when a definition is absent. A display name or array index is a poor save key.

## Learning and improvement

| Question | Where to start | Behaviour worth testing |
| --- | --- | --- |
| Can this character learn it? | `spec_procs.c:120` (`know_skill`), `:202` (`get_skill_max`), `:239` (`get_skill_diff`) | Eligibility, ceiling and training rate are separate decisions. Check multiple classes and special cases. |
| How does use improve proficiency? | `act.other.c:52–74`, `limits.c:621–622` | Players above 1 and below their maximum must pass both rolls. Success adds one and resets the shared gain counter. It climbs to 100. |
| Where do practice sessions come from? | `limits.c:301–302` | Level-up awards at least one, using integer Wisdom divided by three. The balance caps at 100. |
| What can a player see? | `act.other.c:472`, `spec_procs.c:276` | Follow `do_practice` and `practices` separately from the guild's training transaction. |
| When does practice cost something? | `spec_procs.c:344–421` | Resolve the proficiency, check sessions, gold and maximum, then spend one session and the fee. Gain is integer `INT * difficulty / 5`, capped at the maximum. |
| Who teaches it? | `spec_procs.c:423` onwards | The four class guild specials delegate to `guild` after checking the command, player and awake trainer. Their membership checks are commented out. The generic trainer at `:2541` also delegates. |

The fee is **10 × the square of the lowest learning level** across the
character's classes (`spec_procs.c:158–200`). Eligibility checks each class
against its own level. The minimum, cap and practice factor are resolved
independently. The list and the purchase both call `skill_cost`. A level 22
Psionicist / level 5 Wizard pays 640 gold for Quick Fix because Wizard learns
it at 8. See [the worked example](../plans/class-training.md#how-class-contributions-combine)
for the proposed exception for classes without mortal access.

For [practice groundwork](https://github.com/xergon85/EliteMUD-CS/issues/27), distinguish
the balance a player earns and saves from the later command that spends it.

## Mob skills

In `db.c:1502–1517` and `1625–1640`, a mob without overrides shares the class
row of `npc_skills`. With overrides, the loader copies the row before writing
individual values. Test two mobs of the same class and change just one.

`utility.c:74–96` resolves `LVL`, `LVL2` and `LVL3` against the mob's level,
capped at 100. Literal values pass through. The reader accepts 300–399, while
the loader's override assertion uses a stricter upper bound. Check that edge
before choosing an import rule for [mob skills](https://github.com/xergon85/EliteMUD-CS/issues/72).

## Casting and timed effects

| Source | Behaviour worth testing |
| --- | --- |
| `spell_parser.c:657,851–879` | Follow target selection, spoken words, wait and the concentration roll. A roll of 101 fails even at 100 proficiency. Failure costs half mana. Successful `call_magic` costs full mana and attempts improvement. |
| `spell_parser.c:241,318,328–372` | Check what each listener understands separately from the victim's resistance and saving throw. |
| `spell_parser.c:401,556–638,959–968` | Trace spoken spells, items and mob casts into `call_magic`. Each caller supplies its own level and target. |
| `magic.c:125,415,499` | Damage, point changes and persistent affects have separate handlers. |
| `magic.c:526–544`, `handler.c:421–449` | Joining matches type and location. The function mutates the incoming record, caps combined duration at 999 and optionally averages. Bless reuses the record for its second bonus. |
| `spell_parser.c:43–64` | A counter dropping from 1 to 0 remains active. A normal affect starting the pass at 0 expires. Innate and permanent durations are exceptions. |

See [Armor and Bless](../vision/content-driven-spells.md#armor-and-bless) for the
port's choice of one timer across bonuses. Keep the two legacy join calls in mind
when comparing recasts.

## Combat and passive skills

| Source | What to trace |
| --- | --- |
| `act.offensive.c:484,648` | `do_bash` and `do_kick` are command entry points. Check target selection and refusals before comparing results. |
| `fight.c:1664–1729` | `perform_violence` iterates the combat list in passes. Check the ordinary attack, extra attacks and dual wield separately. |
| `fight.c:1137,1182–1243` | In `hit`, feline claw and pounce and dragon tail lash can return before the ordinary hit. Inspect their own improvement checks. |
| `fight.c:1365–1410` | Check mounted battle and blindfight around the hit calculation. |
| `fight.c:1523–1562` | Follow parry, dodge and tumble in order. A successful defence can still leave damage. Check what later branches get skipped. |
