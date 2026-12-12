# The room hears the magic words of a spell, and those who know understand them, as in legacy

## Why

> magic words

> "The room hears the magic words; your own class and those good at spellcraft understand them" (parked 2026-12-11)

Legacy says a spell aloud when it is cast (`say_spell`, spell_parser.c:241); ours casts in silence.

## Shape

How legacy does it (`say_spell`, spell_parser.c:241, called from `do_cast` before the concentration roll, :854, and from
`mob_cast_spell`, :959; not for ventriloquate):

1. The spell's name is turned into syllables from a fixed table, first match in table order: `bless`->`fido`, `ar`->`abra`,
   `light`->`dies`, ..., then letter by letter (`a`->`a`, `c`->`q`, ...). Copy the table exactly.
2. Each character of the result has a 1 in 6 chance of becoming a random letter `a`..`z` (`!number(0, 5)`).
3. To each other character in the room: same class as the caster -> "$n {utters^mumbles^recites} the {words^formula},
   '<real name>'"; else if `number(1, 85) + caster's level < listener's spellcraft` -> the real name, and the listener's
   spellcraft may improve; else the same line with the scrambled words. The caster gets nothing.
4. `{a^b^c}` is legacy `act()`'s random choice (comm.c:1535 `arss_counter`, `arss_forward`); socials use it 263 times.

```
SpellCasting.Cast: before the concentration roll -> MagicWords.Say(caster, spell)
MagicWords:        the syllable table, the scramble, and one line per other character in the room:
                   same class -> real name; spellcraft roll -> real name (+ improve); else -> the words
ActMessenger:      {a^b^c} picks one at random, as legacy act(), for every message
```

Spellcraft doesn't exist yet in our skills, so the roll reads 0 and only the caster's own class understands for now.

## Choices

- **The spellcraft rule without the skill.** Options were: A, the roll in the code, reading a spellcraft nobody has yet, so
  only your own class understands until it can be learned; B, add spellcraft as a skill too, which needs the class tables
  and practising (#27). The owner: "a, park spellcraft". Parked.
- **Spaces and stray braces as legacy.** The scenarios first said spaces in the words never change and a brace without
  `^` or a lone `^` stays as text, "as legacy"; that was wrong. Legacy scrambles spaces too, shows `{x}` as `x`, and a lone
  `^` cuts the rest of the line (`arss_findend`). Options were: A, both as legacy; B, keep them as built; C, spaces as
  legacy, braces as built. The owner: "a".

## Scenarios

Tests drive `SpellCasting` with a fixed `Random`, as `ResistanceTests` does. With every die showing 1, no letter is
scrambled and the line reads "mumbles the formula".

1. **The words are legacy's.** With no letter scrambled, "magic missile", "armor", "bless", "cure light" and "burning hands"
   come out as legacy's table makes them: "waouq wuggurz", "abrazak", "fido", "judicandus dies" and "mosailla paieg",
   worked out by hand from the table. With every character scrambled, each is a random letter, the space too, as legacy.
   - Tests: `MagicWordsTests.TheWords_AreLegacys`,
     `MagicWordsTests.EveryCharacterScrambled_IsARandomLetter_TheSpaceToo`
2. **The room hears them.** When a magic-user casts magic missile at a guard, a warrior in the room gets "Caster mumbles the
   formula, 'waouq wuggurz'" (with one of utters/mumbles/recites and words/formula), another magic-user gets the same line
   with "magic missile", and the caster gets no such line. Then the hit messages as today. A mob's class is compared with a
   player's as legacy's numbers do: a magic-user mob is understood by a magic-user player.
   - Tests: `MagicWordsTests.TheRoomHearsTheWords_YourOwnClassUnderstandsThem_AndTheCasterHearsNothing`,
     `MagicWordsTests.AMobsClass_IsComparedWithAPlayersAsInLegacy`,
     `MagicWordsTests.ASleepingListener_HearsNothing`
3. **Every cast is heard, also a failed one.** A cast that loses its concentration, and one in a no-magic room, are still
   spoken; a cast refused before it starts (no mana, wrong position, unknown spell) is not.
   - Tests: `MagicWordsTests.ACastThatLosesConcentration_IsStillHeard`,
     `MagicWordsTests.ACastInANoMagicRoom_IsStillHeard`,
     `MagicWordsTests.ACastRefusedBeforeItStarts_IsNotHeard`,
     `MagicWordsTests.ACasterInTheWrongPosition_IsNotHeard`
4. **Spellcraft is asked.** A listener with spellcraft above the roll understands; with 0, never. A test with a stand-in
   value proves the rule: with a roll of 1 and a level 10 caster, 12 understands and 11 doesn't. Nobody has spellcraft yet.
   - Tests: `MagicWordsTests.Spellcraft_UnderstandsTheWords_AboveTheRoll`
5. **`{a^b^c}` in any message** picks one of the choices, each possible, for each viewer on their own; a choice may hold
   another, as legacy's own "Sim Sala Bim" line does (spell_parser.c:892). Text without braces is unchanged. The rest is
   read as legacy reads it: `{x}` shows as `x`, a `^` outside braces cuts off the rest of the line, a lone `}` is left out,
   and braces never closed run to the end of the line.
   - Tests: `ActMessengerTests.AChoiceInBraces_PicksOne`,
     `ActMessengerTests.AChoiceInBraces_IsPickedForEachViewer`,
     `ActMessengerTests.AChoiceInsideAChoice_IsPickedToo`,
     `ActMessengerTests.TextWithoutBraces_IsUnchanged`,
     `ActMessengerTests.StrayBracesAndCarets_AreReadAsLegacyReadsThem`,
     `ContentInActMessagesTests.ASpellNameWithACaret_IsShownWhole`,
     `ContentInActMessagesTests.AContainerWithACaretInItsName_IsShownWhole`,
     `ContentInActMessagesTests.TextFilledIn_IsNotReadForCodes`
6. **Spells on yourself are heard too:** armor on yourself, cure light on yourself.
   - Tests: `MagicWordsTests.ASpellOnYourself_IsHeardToo`

What must stay the same: what a spell does and costs; the hit, heal and affect messages; who sees them.

What players notice: casting is heard in the room; your own class knows which spell it was.

## What changed

- `MagicWords` (Application/Spells) holds legacy's syllable table, in its order, and says a spell to the room: one line to
  each other character who is awake (legacy act()'s `SENDOK`, comm.c:1615), through `ActMessenger.ToVict`, so only
  players read it. As in legacy, a syllable match doesn't start
  the table over: the scan goes on down the table from where the match ended. Then 1 character in 6, a space too, becomes
  any letter.
- `SpellCasting.Cast` calls `MagicWords.Say` first, before the wait and the concentration roll, so the words come before
  any other message of the cast, failed or not. `SpellCasting` is shared, so a mob that casts is heard too.
- `ICombatant.CharacterClass` is the class by content id. A player's is what it was; a mob's legacy classes 1-4 (`MagicUser`,
  `Cleric`, `Thief`, `Warrior` in the content) become `magic-user`, `cleric`, `thief` and `warrior`, since legacy numbers
  them as the player classes (structs.h:232, constants.c:2282) and compares the numbers.
- `ActMessenger` reads `{`, `^` and `}` in every act message as legacy's `arss_counter`, `arss_forward` and
  `arss_findend` do, picking anew for each viewer as legacy's `perform_act` does. It picks in the template before `$n`,
  `$p`, `$t` and the rest are filled in, so only the template is read for choices. It takes an optional `Random`, as
  `SpellCasting` does. No template today has a `{`, `^` or `}` in it.
- Text from the content or from a player no longer goes into a template; it is filled in as `$t`, as legacy act() fills
  in its text arguments. `SkillMessage` and `Attack.Messages` carry that text. It covers the spell's name in every cast
  message and the magic words line, the container in "You get $p from the $t.", the door in "$n bashes down the $t.",
  the ally in rescue's "But nobody is fighting $t!" and the name typed to track. `$t` and `$T` are filled in in one pass,
  so a code inside the text is copied as it is.
- The spellcraft a listener has is a function `MagicWords` is given, 0 for everyone unless a test gives another.
- Tests that list every line a player in the room sees now start with the magic words: `CastCommandTests`,
  `CastDamageTests` and one in `ResistanceTests`.

## Different on purpose

- **A cast the attack rules refuse is not heard.** Legacy says the words before `pkok_check` (spell_parser.c:851 and 861),
  so a cast refused for a peaceful room is still spoken. Here the attack rules come before `SpellCasting`, as the shape puts
  the words in `SpellCasting.Cast`.
- **A character the table doesn't have is left out of the words.** Legacy would loop forever on one; no spell name has one.

## Question

The melee hit lines (`MeleeHit`, through `CombatMessageFormatter.FormatCombatMessage`) still have the attacker's and the
victim's names put into the template before `ActMessenger` reads it for choices. A mob whose short description holds a
`^`, `{` or `}` would have its hit lines cut or changed; no mob in the content has one today. Two names don't fit the one
`$t`, and handing them to `$n` and `$N` changes the hit texts, since `CombatMessageFormatter` says "them" and "their"
where `ActMessageService` says "him", "her" or "it". Options:

- A: leave the hit lines as they are for now, and note it under Left for later.
- B: let `ActMessenger` fill in `$n` and `$N` in the hit lines, as legacy act() does; the hit texts' pronouns change
  ("their" becomes "his", "her" or "its").
- C: a second text substitution, as legacy act() has `$t` and `$T` for two texts; ours treats both as the same one.

## Left for later

- Spellcraft as a skill, and improving it when you understand the words (parked).
- Legacy's own hit and heal texts, which would stop "casts magic missile at $N!" giving the name away (parked).
- Ventriloquate (we have no such spell) and mobs casting on their own (#72).
- Two mobs in zone 099 have legacy class 7, which legacy would take for a bard; here they match no player class.
- Messages that pick their own words could now use `{a^b}`: the level-up line in `ExperienceService` ("You
  {rise^gain^advance} a level!"), and the reply to an unknown spell, which in legacy is a `{...}` line of nonsense words
  (spell_parser.c:892) and here is always "Sim Sala Bim Bam Bom???".
