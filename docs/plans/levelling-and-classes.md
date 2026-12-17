# Finish character progression

[Tracking issue #10](https://github.com/xergon85/EliteMUD-CS/issues/10) · Partly implemented

A player can already earn XP, level up and see a title. The remaining work is to
start characters with the right racial values and let them accumulate practice
sessions. The [training plan](class-training.md) separates the session balance from
class access, improvement through use and spending sessions at a guild.

## What already works

- [Class, race and progression content](../content-schema.md#classes-races-and-progression)
  supplies allowed classes, menu letters, XP thresholds, titles and gain formulas.
  Preserve the legacy creation choices even where a familiar class is unavailable.
- `CombatExperience` handles combat rewards. `ExperienceService` calculates gains
  and losses. A gain must **exceed** the threshold to level up. It awards at most
  one level and resets XP to zero. Mortals stop gaining at 109. Levels 110 and
  above are reserved for immortals.
- `PlayerProgression` applies level gains and titles and requests a save.
  Permanent growth reads stored abilities. Temporary gear and buffs can change
  an effective stat without granting permanent growth.
- `score` shows XP to the next level. Characters missing a stored title can display
  the class title for their level. `setlevel` uses the progression rules and can
  rebuild from level 1.

See the [progression tests](../../tests/EliteMud.Tests/Progression/) and the C
entry points `limits.c:149` (threshold), `:245` (level-up) and `:376` (gain).

## Race at creation

[Issue #25](https://github.com/xergon85/EliteMUD-CS/issues/25)

- Replace the fixed starting HP, mana and movement in `CharacterStart` with
  the selected race's `start` values. Creation and a level-1 rebuild must agree.
- Assign the level-1 title at creation. Keep the fallback for older characters.
- Preserve the racial limits already applied on read by stats such as Strength.
  Check that removing equipment restores the underlying value.

Prove this with two races whose starting values differ. Create, save and reload
each character. Compare with a rebuild and verify that an existing character's
earned gains survive a change to the starting values.

## Practice sessions

[Issue #27](https://github.com/xergon85/EliteMUD-CS/issues/27)

- Award sessions on level-up, cap the balance and display it in `stat`. Check
  [legacy practice rules](../reference/legacy-skills-and-spells.md#learning-and-improvement)
  for the calculation.
- Persist the balance with an [additive migration](../database-migrations.md).
  Verify an existing character can still load, a level-up survives reconnect
  and a failed gain awards nothing. Include a character near the cap.
- Check repeated level gains and a level-1 rebuild before deciding how admin
  level changes should affect a spendable balance.

## Deferred decisions and related work

Keep starting attributes at 11 until stat rolling is designed. Multiclass and
dual-class play are deferred. Keep class and level explicit in XP calculations
so a future caller can supply a particular class slot.

[Editor and rules publishing](../vision/content-tooling-and-export.md#editing-and-publishing-rules)
covers changes to live definitions. Group XP, guild training, remort and clan
progression have their own gameplay decisions.

Retire this plan once the creation and practice scenarios pass and any remaining
work has a tracked home.
