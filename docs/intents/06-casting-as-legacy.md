# Casting works as in legacy

## Why

> spells have drifted from legacy

What was wrong before:

- A spell never fails. Every `successFormula` is `return true`, so how well you know a spell makes no difference.
  Legacy rolls against it (`number(1, 101) > GET_SKILL`, spell_parser.c:866) and takes half the mana on a failure.
- The numbers differ both ways (`content/spells/spells.json` against magic.c:142, 163, 171, 430, 433, 526, 534, and the
  `spello` lines in spell_parser.c).
- Bless gives only its hitroll bonus: `SpellCasting.GiveAffect` uses the first affect only, so the save is lost (#56).
- Nobody resists a spell (legacy `magic_resist` and `saves_spell`, spell_parser.c:328 and 372).
- A no-magic room doesn't stop magic (legacy `call_magic`, spell_parser.c:409).
- The room doesn't hear the magic words (legacy `say_spell`, spell_parser.c:241).

## Shape

What every spell has in common is in one place, `SpellCasting`, for any character. A spell class says only what its own magic
does, with its numbers from `spells.json`.

```csharp
if (WhyNot(spell, caster) is { } why) ...          // position, known, mana: legacy's texts
if (Roll(1, 101) > caster's proficiency)
    "You lost your concentration!"                 // waits, pays half the mana
if (room is no-magic)  "Your magic fizzles out and dies."   // waits, pays no mana
```

`CanCast`, `GetCannotCastMessage`, `RollSuccess` and `successFormula` go. The order is legacy's.

| Spell | Legacy number | Effect | Mana | Lowest position |
|---|---|---|---|---|
| armor | 1 | -20 AC for 24 hours | 12 | standing |
| bless | 3 | 6 hours | 8 | standing |
| burning hands | 5 | 3d8 + 3 | 12 | fighting |
| cure critic | 15 | 3d8 + 3 | 25 | fighting |
| cure light | 16 | 1d8 + 1 + level / 16 | 8 | fighting |
| lightning bolt | 30 | (2d8 + 4) x (level, at most 60, / 4) | 22 | fighting |
| magic missile | 32 | 4d6 + 2 x (level, at most 15) | 6 | fighting |

Divisions round down. The wait is 12 beats, 1.2 seconds, so one round of ours. Sources: magic.c:142-534, spell_parser.c:998-1084.

## Choices

- **How to cut it.** The whole drift is too big for one pull request. The owner chose A: failing, half mana, the numbers,
  no-magic rooms and legacy's refusal texts now; resisting and bless next; the magic words last. Not only the numbers, since
  legacy's strong spells belong with its chance to fail.
- **Where the shared rules live.** Each of the seven spell classes had its own copy of who may cast and whether it fails. The
  owner chose one place, without copies. Not an optional `successFormula` per spell, since legacy has no such thing and
  nothing uses it; and not seven edits, which #31 would have to clean up.
- **Cure serious becomes cure critic**, with legacy's name and numbers. Legacy has no cure serious. Not our name with legacy's numbers, since porting cure critic would then give the same spell twice; and not a spell
  of our own.
- **How a known spell is saved.** The owner: "we should probably not save it by name later, but rather have it as an ID with
  reference or something?" Yes, but as its own job with spells as data (#31), since it changes every saved character. This job
  only gives the spells legacy's numbers, so the ID is right when it comes. Today nothing saves the number.
- **A spell is named as in legacy.** The owner: "kind of prefer it to handle casting of spells like legacy, so cast 'spell name'
  or cast X, mm should be a personal alias". So the built-in short names go from `spells.json`. Personal aliases (legacy
  `do_alias`, modify.c:792) are their own job, since we have none today and they must be saved per character.
- **A helpful spell without a target is for yourself**, as today. The owner chose this over legacy's "Who should the spell be cast
  upon?", which makes you type your own name to heal yourself.

## Scenarios

The tests are in `CastCommandTests` unless another class is named.

1. **Knowing a spell matters.** A caster who knows a spell at 50% fails about half the time: "You lost your concentration!",
   half the mana (rounded down), and the wait. Nothing happens to the target, no fight starts and the spell doesn't improve.
   - Tests: `Cast_RollingAboveWhatYouKnow_LosesConcentration_ForHalfTheMana`,
     `Cast_RollingExactlyWhatYouKnow_Works`,
     `Cast_AHealingSpell_LosingConcentration_HealsNobody_AndRoundsTheManaDown`
2. **The numbers are legacy's.** Each spell does what the table under Shape says, at a low and a high level. Lightning bolt below
   level 4 does no damage, but still starts the fight.
   - Tests: `Cast_ADamageSpell_DoesLegacysDamage_AndStartsTheFight`,
     `Cast_AHealingSpell_HealsAsMuchAsLegacy`,
     `Cast_AProtectiveSpell_LastsAsLongAsLegacy`
3. **You are told why not, in legacy's words.** Not known: "Sorry, you can't do that." Too little mana: "You can't summon enough
   energy to cast the spell." Resting: "You can't concentrate enough while resting.", and so on per position. It costs nothing.
   There is no level check when casting, only whether you know the spell.
   - Tests: `Cast_WhenNotOnYourFeet_SaysWhyNot`,
     `Cast_TakesEnoughMana`,
     `Cast_WithoutASpellYouKnow_SaysSo`,
     `Cast_BelowTheLevelToLearnIt_WorksIfYouKnowIt`
4. **Armor and bless need you to stand.** In a fight: "Impossible!  You can't concentrate enough!" The other five work in a fight.
   - Tests: `Cast_AProtectiveSpell_InAFight_IsImpossible`,
     `Cast_TheOtherSpells_WorkInAFight`
5. **A no-magic room stops all magic.** "Your magic fizzles out and dies.", and the room sees it. You wait, but pay no mana.
   - Tests: `Cast_InARoomWithoutMagic_Fizzles_AndCostsNoMana`,
     `Cast_InARoomWithoutMagic_CanStillLoseConcentration`
6. **Cure serious is cure critic.** A saved character who knew cure serious knows cure critic as well after logging in, with the
   time of its last improvement.
   - Tests: `CharacterMapperPersistenceTests.Load_CureSeriousWounds_IsCureCritic_AndIsSavedAsThat`
7. **The numbers match legacy's.** `cast 1` is armor and `cast 32` is magic missile, as the scrolls in our world already expect.
   - Tests: `ASpell_HasLegacysNumber`,
     `Cast_ADamageSpell_HurtsTheGuard_AndStartsTheFight` (`cast 32 guard`)
8. **A spell is typed as in legacy**: `cast 'magic missile' guard` or `cast 32 guard`. As an extra, the start of the name works
   too (`cast 'mag' guard`); if several fit, the lowest number wins (legacy `search_block`, interpreter.c). `cast mm guard` and
   `cast armor` answer "Magic must always be enclosed by the holy magic symbols: '", and so does a missing last quote. `cast`
   alone answers "Cast which what where?". Cure light wounds is called cure light, as in legacy. `setspell` finds spells by the
   same names and numbers, and its list is right.
   - Tests: `Cast_WithoutASpellYouKnow_SaysSo`,
     `Cast_BySeveralNamesThatFit_TakesTheLowestNumber`,
     `SetSpell_TakesTheSameNamesAndNumbers_AndListsWhatThereIs`
9. **A harmful spell without a target hits whoever you're fighting.** `cast 'magic missile'` in a fight goes at your opponent, as
   today. Outside a fight: "Who should the spell be cast upon?", and it costs nothing. A name that isn't here answers "Nobody
   here by that name.", also in a fight, and doesn't fall back on your opponent.
   - Tests: `Cast_ADamageSpell_AtNobody_HitsTheOpponent`,
     `Cast_ADamageSpell_AtNobody_OutsideAFight_AsksWhom`,
     `Cast_AtSomeoneWhoIsNotHere_LeavesTheOpponentAlone`

What must stay the same: attack rules come first and a refusal costs nothing; a mob can cast; targets are found as today; saved proficiencies of the other six spells.

## What changed

- `SpellCasting` decides for every spell: `WhyNot` (position, known, mana) before there is a target, then the roll, the room
  and the cost. The seven spell classes only hold their own formulas. `ISpellHandler` reads what they all have (name, mana,
  position, wait, target) from the spell's metadata, so no class repeats it.
- A spell that does 0 damage is no longer taken for one that only gives an affect: `CalculateDamage` and `CalculateHealing`
  answer null when the spell does neither.
- `ICombatant` has `GetSpell` and `HasMana`. A mob knows every spell at 100 and always has mana. The seven spell classes no
  longer depend on the player, so they left `player-only-types.json`.
- `spells.json` has legacy's numbers, names, dice, mana and wait, and a new field, `minimumPosition`. `aliases` and
  `successFormula` are gone.
- `SpellMetadataRegistry.Find` is the one lookup, for `cast` and `setspell`: a number or a name.
- The start of a name works too, as in legacy, though legacy's help never mentions it.
- `CharacterMapper` reads the saved name `CureSeriousWounds` as cure critic, and saves it as `CureCritic`. The database is
  unchanged.

## Different on purpose

Kept from today or from #162:

- Casting a healing or protecting spell without a name is for yourself. Legacy asks "Who should the spell be cast upon?"
- A refused attack, or a name that isn't here, costs no wait. In legacy it does.

New:

- An unknown spell always answers "Sim Sala Bim Bam Bom???". Legacy makes up a new line each time, with a notation for random
  words that our messages don't have.
- The start of a name is matched against the seven spells we have. `cast 'cure'` is cure critic here and cure blind (14) in
  legacy, until that one is ported.
- A number between quotes, `cast '32' guard`, works as well. Legacy takes it for a name.

## Left for later

- Resisting (`magic_resist`, `saves_spell`), the saving throw, and bless's lost bonus. Bless waits because today's saving
  throw counts a bonus backwards, so restoring it first would hurt whoever is blessed.
- The magic words: each listener hears something different, which our messages can't do yet.
- Spells as data (#31), and saving a known spell by its ID.
- Legacy's texts for a hit and a healing ("You burn $N with your hot little hands!").
- How fast a spell improves, and the highest your class can reach.
- `AffectType`, whose numbers aren't legacy's either.
- Personal aliases, such as `mm` for `cast 'magic missile'`.
