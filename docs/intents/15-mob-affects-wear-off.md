# Spells on mobs wear off as they do on players, and last as long as in legacy

## Why

> mobs' spells should wear off like players' do

Only players' affects were counted down by the tick (`GameTickService.cs:176`); a mob's affects never ended. Since #169
spells land on mobs, so a mob given armor or bless kept it for good. The affect code was also copied in `PlayerState` and
`MobInstance`.

## Shape

This is #58. #59 (the affect redesign) lists it as a small fix that doesn't wait for the redesign.

How legacy does it (`affect_update`, spell_parser.c:43, called once a mud hour from comm.c:604): every character in
`character_list`, players and mobs alike, is ticked. The wear-off message goes only to the character itself (`act ... TO_CHAR`),
so for a mob nobody sees anything.

```
EliteMud.Game: AffectList            // one character's affects and their rules, like AliasList
    Add(IReadOnlyCollection<Affect>) // one cast's affects; replaces earlier ones of the same types
    Remove(AffectType)
    Tick() -> expired affects
PlayerState and MobInstance both hold one; the copied code in each goes.
The tick ticks every player and every mob; only players are told what wore off.
```

## Choices

- **One list for players and mobs, now.** The add, remove and tick code was copied line for line in `PlayerState`
  (WorldModels.cs:671) and `MobInstance` (IWorldState.cs:149). Options were: A, only #58, tick the mobs and keep both copies;
  B, one `AffectList` in Game that both use, like `AliasList`, the first step to #59 without deciding #59's design; C, #59's
  `AffectService` now, which #59 says needs a design agreed first. The owner chose B.
- **An affect lasts one tick past 0, as in legacy.** Legacy subtracts 1 while the duration is 1 or more and removes the affect
  on the tick after it reached 0, so armor (24) lasts 25 ticks; ours removed it at 0, one mud hour early, for players too.
  Options were: A, as legacy, in `AffectList.Tick`, with saved affects at 0 hours still loading; B, keep ours and write it
  down as different on purpose. The owner: "A, as legacy".

## Scenarios

1. **A spell on a mob wears off.** A mob given armor for 2 hours has it after 1 and 2 ticks, and not after the 3rd. Nobody in
   the room is told, as in legacy. Its armor class is back to what it was.
   - Tests: `AffectTickTests.ASpellOnAMob_WearsOffOnTheThirdTick_WithoutAWord`,
     `AffectListTests.Tick_CountsDownToZero_AndRemovesTheAffectOnTheTickAfter`
2. **Players' spells wear off as before, one tick later.** A player with armor for 2 hours has it for 3 ticks, with
   `affects` showing "0 hours" during the last, and then "Your armor spell wears off." (or the spell's own message), once per
   spell, as #169 made it.
   - Tests: `AffectTickTests.APlayersSpell_LastsATickPastZero_ThenTellsThem`,
     `CombatTickTests.ASpellThatWearsOff_TellsOnlyThatPlayer`
3. **Bless wears off whole, on mobs too.** Both of bless's affects go on the same tick; a player gets the message once.
   `ResistanceTests.Bless_WearsOffWhole` keeps passing.
   - Tests: `AffectTickTests.Bless_WearsOffWhole_OnAMobToo`, `ResistanceTests.Bless_WearsOffWhole`,
     `AffectListTests.Tick_ASpellsAffects_ExpireTogether`
4. **The rules are the same for both.** Casting again replaces the earlier affects of the same types, as today; removing by
   type works; a mob and a player given the same spell lose it on the same tick. The add, remove and tick code exists once,
   in `AffectList`.
   - Tests: `AffectListTests.Add_ReplacesTheEarlierAffectsOfTheSameTypes_AndKeepsTheRest`,
     `AffectListTests.Remove_TakesEveryAffectOfThatType`,
     `AffectTickTests.AMobAndAPlayer_GivenTheSameSpell_LoseItOnTheSameTick` (armor cast on both lasts 25 ticks)
5. **Saved affects at 0 hours load.** A player saved with armor at 0 hours logs in with it, and loses it at the next tick.
   Below 0 is not loaded.
   - Tests: `CharacterMapperPersistenceTests.Load_AnAffectAtZeroHours_LastsUntilTheNextTick`,
     `CharacterMapperPersistenceTests.Load_AnAffectBelowZeroHours_IsNotLoaded`
6. **Every mob in the world is ticked**, also those in rooms with no player, and one ticking mob that fails is logged and
   doesn't stop the others, as for players.
   - Tests: `AffectTickTests.AMob_IsTicked_WithNoPlayerInTheGame`,
     `AffectTickTests.AMobThatFails_IsLogged_AndTheOthersAreStillTicked`

What must stay the same: what a spell does while it lasts; `affects` and `stat` output apart from "0 hours"; mob twins
(`WorldPopulation.IsTwin`) compare affects as today; save format.

What players notice: spells last one mud hour longer, as in legacy, and a mob you blessed or armored doesn't keep it forever.

## What changed

- `AffectList` (Game) holds one character's affects: `Add` (one cast, replacing earlier affects of the same types),
  `Remove` by type, and `Tick`, which removes the affects already at 0 and then counts the rest down by 1. `PlayerState`
  and `MobInstance` each hold one, and their `ICombatant` affect methods only hand over to it, so no caller changed.
- `GameTickService.ProcessAffects` ticks every player and every mob in the world, once a game hour, before regeneration
  (legacy calls `affect_update` before `point_update`). It sends the wear-off message to each character; for a mob that
  reaches nobody, as legacy's `act` TO_CHAR. A character whose tick throws is logged as "[Affects] Error ticking the affects
  of ..." and the others go on. Regeneration no longer ticks affects, and still skips the pass when no player is online;
  the affects don't.
- `CharacterMapper` loads saved affects at 0 hours; below 0 is still dropped.
- `CombatTickTests.ASpellThatWearsOff_TellsOnlyThatPlayer` and `ResistanceTests.Bless_WearsOffWhole` set their affects to 0
  hours instead of 1 before the one tick they run: 0 is now the last hour. Both assert the same as before.
- `TestGame.Regenerate` runs the affects and then regeneration, as the game hour does, and `TestGame.Log` shows what the
  game logged.

## Different on purpose

- Affects tick before regeneration within the game hour; before, a player's regeneration used the affects of the hour that
  was ending. This is legacy's order.

## Left for later

- #59's `AffectService`, stat resolver and effect hooks; spells as data (#31).
- Recasting merging with the affect you have, legacy's `affect_join` (parked).
- Permanent and innate durations (legacy `DURATION_PERMANENT`, `DURATION_INNATE`): nothing of ours sets them yet.
- Mobs' innate affects from content flags: they aren't `Affect`s and aren't touched.
