# Death takes Thor out of the game and leads to the main menu

## Why

The troll killed Thor, and at once he stood in the temple with all his hit points, still playing. Death was
hardly more than a free trip home. In legacy it is an end: the character is out of the game, and the player
reads that they have died, presses RETURN and is in the main menu. Now it is so here too, the way `quit`
[leads there](48-back-to-the-main-menu.md).

## Shape

**Death uses the same way out as `quit`, the idle count and a shutdown,** at once. `PlayerDeath` makes Thor
what he comes back as, and then he leaves:

```csharp
victim.HitPoints = 1;
victim.Position = Position.Standing;
victim.RemoveAllAffects();
population.Move(victim, CharacterStart.StartRoom);
wayOut.LeaveDead(victim);
```

`IWayOut` has that one method. `Departures` in Server implements it, and combat learns nothing about
connections or saving.

When the first try to save is done, whatever came of it, Thor has read:

```
You are dead!  Sorry...
You lose 3333 experience points.
You have died. Press RETURN to go to main menu...
```

- An empty line leads to the main menu. Anything else is ignored. "You have been resurrected..." is gone.
- He has 1 hit point, and the mana and movement he died with. His spells are gone, without a word.
- `1` puts him in the temple. The corpse and the penalty are as before.

`ConnectionContext.LeadsTo` replaces `HasQuit`: the end of a time in the game leads to the main menu after
`quit`, to RETURN after a death, and otherwise the window closes.

## Choices

- **As legacy**, with RETURN before the menu, so that he can read what killed him.
- **At once, and not by the tick.** Nobody can hit a dead player, and `GameTickService` gets no new rule.
- **One rule for every death:** a mob, a player, a spell, bleeding, and `quit` while dying.
- **Without a connection he only leaves,** and the next login is in the temple.
- **What he typed before he reads the question is dropped,** also while he is saved. After `quit` such lines go to the menu, but these were for the
  fight, and an empty line followed by `1` would take him past the question and into the game before he had
  read it.
- **If someone else logs in as Thor while he is saved,** the old window reads that the body has been usurped
  before it closes. One who has quit doesn't, but has read "Goodbye!".

## Tests

- `OneSessionTests` (`OneSessionTests.Death.cs`), over sockets: killed by a troll and back; bleeding, and
  `quit` while dying; lines typed ahead; without a connection; a save that fails; someone else who logs in;
  a shutdown. The test world has a temple now.
- `DyingTests`: two trolls, also in the temple, and a spell from another player.
- `DamageStepTests`: what he is like at the moment he leaves. `AffectListTests`: `RemoveAll`.

### Changed

These expected "You have been resurrected...", full hit points, or a player who still plays after a death:

- `DamageStepTests.PlayerDeath_LeavesACorpse_TakesThePenalty_AndTakesThemOutOfTheGame`, and
  `PlayerDeath_IsOnlyForPlayers` for the new constructor
- `DamagePathTests`: `KickKillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame`, the test of killing yourself,
  `AMobKillingAPlayer_TakesItsShare_LeavesACorpse_AndTakesThemOutOfTheGame` and
  `KillFirstHitKillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame`
- `CombatTickTests`: `MobKillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame` and
  `PlayerKillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame`
- `CastDamageTests.KillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame`
- `DyingTests`: `EachGameHour_HeLosesHitPoints_AndTheSixthKillsHim`,
  `BledToDeath_TheTrollStops_AndNobodyIsRewarded`, `Quitting_KillsHim_AsAnyOtherDeath` and
  `WithoutAConnection_HeBleedsOn_AndIsStillDyingWhenHisPlayerIsBack`
- `IdleCharactersTests.IfHeDiesInLimbo_AndIsBackBeforeHeIsSaved_HeStaysInTheTemple`, since he can only type
  again in the same life if the save fails
- `CharacterIdTests`: `AMobThatKilledThor_LeavesHimAlone_AfterANewLogin`,
  `WithoutAConnection_ALevelUpIsStoredAtTheNextTick_AndADeathWithoutOne` and
  `WithoutAConnection_ADeathTakesTheGoldAndTheExperience_AndIsSavedSo`

`KillExperienceIntegrationTests` only gets the new constructor.

## Not this time

The death cry. Another corpse for player killers, and `PKOK`. Beginners in room 2000. Bleeding as an affect.
At least 1 movement and mana at login.
