# Account and character names are unique whatever their case, and a deleted character's name is held for its account

Closes #46.

## Why

If McGregor existed, another account could create mcgregor, and the game treated
them as two players. `tell mcgregor` could reach either. Someone registered as
`xergon` who typed `Xergon` was offered a new account. A deleted character's name
was reported as free, but saving a new character with it failed. A player should
be able to trust that a name means one character, find it however they type it,
and reroll a deleted character under the same name.

## Shape

Names keep the player's spelling and are compared ignoring case, in the database
as well as in code.

| Who holds the name Thor | My account asks for `thor` | Another account asks |
|---|---|---|
| A living Thor | Taken | Taken |
| My Thor, deleted less than 90 days ago | Free | Taken |
| My Thor, deleted 90 days ago or more | Free | Free |

- `Accounts.Username` and `Characters.Name` use SQLite's `NOCASE`. The unique
  index on character names covers living characters only.
- `DeletedAt` replaces `IsDeleted`. The hold is worked out from it when someone
  asks for a name.
- `CharacterNameRule` in the Data project holds the whole rule, including the 90
  days. `IsNameFreeAsync` asks it for the name prompt. `CreateAsync` asks it again
  inside the transaction that saves, and returns `Created` or `NameTaken`.
- After login the session uses the account's stored spelling. `AdminPolicy`
  ignores case.

## Choices

- **After deletion: held for the account, then released.** Reserving the name
  forever would block a player's own reroll. Freeing it at once, as legacy nearly
  does, lets a stranger pass as a well-known character.
- **90 days for every character, whatever the level.** A living character's name
  never expires. Only the name expires; the deleted character stays stored.
- **A held name gets the same refusal as a living one**, so strangers don't learn
  that Thor was deleted.
- **Keep the player's spelling.** #46 suggested capitalising as legacy does. The
  owner has since chosen to keep the spelling.
- **`NOCASE` rather than a normalised column.** It covers A to Z only, so names
  are now A to Z only. `TelnetSession` already drops everything else.
- **The check and the save are one write transaction.** SQLite begins one at a
  time, so nobody can take a name, or take and delete it, in between. A unique
  index alone wouldn't see the second case.
- **Each connection has its own database context.** `AuthenticationHandler` was a
  singleton holding scoped repositories, so every login shared one. It now comes
  from the connection's scope, and startup's container refuses a singleton that
  holds a scoped service.
- **The login's reads don't track.** The login now shares its context with the read
  that enters the game. A tracked character would be played as it was listed, not
  as it was last saved.
- **A save never changes `DeletedAt`.** A save that read the character before it was
  deleted would otherwise revive it, or clash with its reroll.
- **The migration is SQL in one transaction.** EF would copy both tables and turn
  foreign keys off outside the transaction, so a clash would leave the database
  half changed. The replaced columns keep an unused default of `''`.
- **No clash report.** If names clash, the unique index refuses them and the
  migration stops with every row as it was.
- **The migration can't be undone.** `Down()` always refuses with
  `NotSupportedException`, leaves the data and migration history unchanged and says
  to restore a database backup, as `ResetLegacySkillIds` does. The owner decided
  this in review; the job first asked for a `Down()` that restored `IsDeleted`.
  [Back up first](../database-migrations.md#back-up-before-names-ignore-case).
- **Letters outside A to Z are lost over telnet before the name check.** Someone who
  types `Håkan` is asked whether `Hkan` is correct, and confirms or rejects it. The
  owner accepted this in review, so `TelnetSession` stays as it is. The name check
  itself refuses such a letter if one ever reaches it.

## Related

[#110](https://github.com/xergon85/EliteMUD-CS/issues/110) stays open. This job gives
each connection its own `DbContext` and validates scopes. It doesn't add the
`ValidateOnBuild` check #110 also asks for.

## Tests

- `UniqueNamesTests`: case, accounts, reroll, the hold with a controlled clock,
  races, failed saves, the character limit and which names are allowed.
- `UniqueNamesMigrationTests`: the upgrade, clashes, the refusal to undo it, and the
  hand-written designer file and snapshot against the model.
- `UniqueNamesConnectionTests.TwoConnections_NeverShareADatabaseContext`: the real
  server over two sockets.
- `AdminCommandTests.TheAdminList_IgnoresCase_ButNotAnotherName` replaces
  `LookAlikeAccount_IsNotAdmin`.

## Not this time

Restoring a deleted character, erasing deleted characters, reserved words as names,
renaming, deleting accounts, a safer delete confirmation, deleting a character who
is online on another connection, and `skillset`.
