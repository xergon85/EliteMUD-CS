# Spells can be resisted as in legacy, and bless gives both its bonuses

## Why

> "I want legacy functionality"

In casting-as-legacy (#163) the owner chose "resisting and bless next". Today nobody resists a spell (legacy `magic_resist` and
`saves_spell`, spell_parser.c:328 and 372), and bless gives only one of its two bonuses (#56). Bless was held back because our
saving throw counts a bonus backwards, so restoring it first would hurt whoever is blessed.

## Shape

Legacy: every character has five resistances, each a percent chance, higher is better: physical, mental, magic, poison and
magic resistance (`specials2.resistances`, changed by `APPLY_SAVING_*` and `APPLY_MAGIC_RESISTANCE`, handler.c:170-178).
Players start at 0 (db.c:3191); mobs at level / 2 for the four saves and 0 magic resistance (db.c:1669).

```
resistance(ch, kind)  = base + affects + gear          EffectiveStats.Get, which already adds affects and gear;
                                                       the base for a mob becomes level / 2 (magic resistance 0)
MagicResists(caster, victim):  d100 < MIN(85, victim's magic resistance)          spell_parser.c:372
Saves(victim, kind):           d100 <= victim's resistance of that kind           spell_parser.c:328, SAVE_HALF / SAVE_NEGATE
```

| Spell | Legacy (magic.c) |
|---|---|
| magic missile | magic resistance first: "Your magic fails to affect $N." and nothing more, no damage and no fight (`:138`; the fight start after a cast is commented out, spell_parser.c:879). Then a **magic** save halves the damage |
| burning hands, lightning bolt | the same, with a **physical** save |
| armor, bless, cure light, cure critic | nothing resists them |
| bless | +2 hitroll **and** +5 saving magic (`:534`), both |

The two rolls replace `CombatCalculator.MakesSavingThrow`, a d20 roll where lower is better that subtracts each bonus, so
+5 saving magic made you resist worse. The flaming weapon's physical save (`CombatCalculator.cs:162`, legacy fight.c:1466)
uses the new roll. Bless keeps both affects: one cast adds all its affects, replacing an earlier cast of the same spell once
(#56).

## Choices

- **Split in two.** This job: resistances on every character, legacy's two rolls, damage spells resisted and halved, bless
  with both bonuses; mobs use legacy's defaults (level / 2, magic resistance 0). Mobs' own resistances need the import fixed
  first (the content holds values like `Resist_0:524432`), so they are their own job, parked. Not one job, which would mix combat
  rules and parser fixes in one pull request; not the import first, since players would notice nothing until this one. The
  owner chose the split.

## Scenarios

1. **A save halves the damage.** Magic missile at a mob whose magic save is 100 always does half (rounded down, as legacy's
   `>>= 1`); at one whose save is 0, full. Burning hands and lightning bolt use the physical save instead.
   - Tests: `ResistanceTests.ASave_HalvesTheDamage`
2. **Magic resistance stops the spell.** A target with magic resistance 100 (from an item or an affect) is never touched by a
   damage spell: the caster sees "Your magic fails to affect $N.", the target "$n's magic fails to affect you.", the room
   "$n's spell fails to affect $N." No damage, and no fight starts. The caster still pays the mana and waits. Magic resistance
   counts at most 85: at 85 or more, 15 casts in 100 still get through (a test with a fixed roll).
   - Tests: `ResistanceTests.MagicResistance_StopsTheSpell_WithoutAFight_ButTheCasterStillPays`,
     `ResistanceTests.MagicResistance_CountsAtMost85`
3. **Mobs resist as legacy's defaults.** A level 20 mob has 10 in each of the four saves and 0 magic resistance; a player has
   0 plus what items and affects give.
   - Tests: `EffectiveStatsTests.AMobsResistance_StartsAtLegacysDefault`,
     `EffectiveStatsTests.APlayersResistance_IsAffectsPlusGear`
4. **Bless gives both its bonuses.** After bless: +2 hitroll and +5 saving magic, both shown in `affects`, both gone together
   when it wears off. Casting it again replaces both, as today. Bless makes you resist magic better, not worse.
   - Tests: `ResistanceTests.Bless_GivesBothItsBonuses`,
     `ResistanceTests.Bless_CastAgain_ReplacesBoth`,
     `ResistanceTests.Bless_WearsOffWhole`,
     `ResistanceTests.Bless_HelpsAgainstMagic`,
     `CharacterMapperPersistenceTests.Load_KeepsEveryAffectOfASpell`
5. **Helpful spells can't be resisted.** Armor, bless and the cures work on a target with magic resistance 100.
   - Tests: `ResistanceTests.HelpfulSpells_CannotBeResisted`
6. **The flaming weapon uses the same save.** A victim with physical save 100 never takes the fire damage; with 0, always.
   - Tests: `MeleeRollTests.AFlamingWeapon_BurnsUnlessTheVictimSaves`
7. **`stat` shows the real numbers**, base included: a level 20 mob shows 10 / 10 / 10 / 10 and magic resistance 0.
   - Tests: `StatCommandTests.Stat_ShowsTheResistances`, for a player only: see Question.

What must stay the same: the attack rules come first and a refusal costs nothing; a damage spell that isn't resisted starts the
fight as today; failing, half mana, no-magic rooms and the numbers from casting-as-legacy (#163); healing amounts.

What players notice: damage spells sometimes do half, against tougher mobs more often; bless works fully and helps against
magic.

## What changed

- `EffectiveStats` counts a mob's four saves from its level (level / 2) and rolls both of legacy's checks: `MagicResists`
  and `Saves`. It takes a `Random` for that, as `SpellCasting` already does; tests give it fixed rolls.
- A damage spell names the save that halves it (`ISpellHandler.DamageSave`): magic for magic missile, physical for burning
  hands and lightning bolt. `SpellCasting` checks magic resistance first; a resisted spell gives only the three "fails to
  affect" lines and never reaches `CombatDamage`, so no fight starts. Mana, wait and improving are as for any cast.
- `CombatCalculator.MakesSavingThrow` and the `SavingThrowType` enum are gone. The flaming weapon's save moved from
  `CombatCalculator.ApplyWeaponEffects` to `MeleeRoll.Damage`, which has the victim's effective stats.
- `ICombatant.AddAffects` adds one cast's affects together and replaces earlier ones of the same type once. `SpellCasting`
  gives every affect a spell makes, not only the first, and a player who logs in gets all their saved affects back.
- When a spell with several affects wears off, the player gets its message once (legacy `affect_update`,
  spell_parser.c:43).
- Test mobs in `CastCommandTests` and `AliasCommandTests` are level 1, so their save is 0 and their damage numbers stay the
  same; `CastDamageTests` gives the victims rolls that never resist.

## Different on purpose

- The damage is rolled before magic resistance is checked; legacy checks first. Nobody can tell the difference.
- `stat` lists bless twice under "Magic:", once per affect. Legacy's `do_stat_character` does the same.

## Left for later

- Mobs' own resistances from content, and the import of them (parked).
- Casting armor or bless again merging with the one you have, as legacy's `affect_join` (parked, #59).
- The affect redesign (#59) and spells as data (#31).
- Other uses of `saves_spell` in legacy (bash, poison weapons, sleep, charm).

## Question

Scenario 7 can't be shown as written. `stat` refuses a mob ("You are a mob without intelligence :(", legacy
act.informative.c:1066), and an existing test holds that: `MobCommandTests.Score_AndStat_RefuseAMob`. Legacy shows a mob's
resistances only through the gods' `stats mob <name>` (act.wizard.c:1497, `do_stat_character`), which we don't have. For a
player `stat` already showed the effective numbers (`EffectiveStats.Get`), and a player's base is 0, so "base included" only
shows on a mob.

Options:

- **A.** Keep `stat` as it is: a player sees their own resistances (bless shows Magic: 5), and a mob's legacy defaults are
  proved by `EffectiveStatsTests.AMobsResistance_StartsAtLegacysDefault` (scenario 3). Scenario 7 is reworded to the player.
  Nothing more to build.
- **B.** Add legacy's `stats mob <name>` for admins in this job, so an admin sees a level 20 mob's 10 / 10 / 10 / 10 and
  magic resistance 0. A new command form, and `StatCommand` would describe any character.
- **C.** As A now, and `stats mob <name>` as its own job.
