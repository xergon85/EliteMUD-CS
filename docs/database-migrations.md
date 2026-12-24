# Database Migrations

When creating EF Core migrations that change storage format or schema:

**CRITICAL: Never drop tables/columns with data without migration**

**Correct migration pattern (preserves data):**
1. Add new column/table FIRST
2. Write SQL migration script to convert old format → new format
3. Verify migration on test data
4. THEN drop old column/table after data is migrated
5. Test rollback (`Down()` migration)

**Example - Safe data format migration:**
```csharp
protected override void Up(MigrationBuilder migrationBuilder)
{
    // Step 1: Add new column
    migrationBuilder.AddColumn<string>(
        name: "NewFormatColumn",
        table: "TableName",
        type: "TEXT",
        nullable: true);

    // Step 2: Migrate existing data
    migrationBuilder.Sql(@"
        UPDATE TableName 
        SET NewFormatColumn = (/* SQL to convert old → new format */)
        WHERE OldFormatColumn IS NOT NULL;
    ");

    // Step 3: Drop old column/table (only after migration)
    migrationBuilder.DropColumn(name: "OldFormatColumn", table: "TableName");
}
```

**Early development exception:**
- During early development, a direct schema change that loses data is acceptable only when no database it will run
  against holds data worth keeping. The server applies pending migrations at startup (`ServerBootstrap`), so a local
  development database with characters in it counts.
- Document in commit message when data loss occurs
- Example: Commit 77cc072 dropped `CharacterInventory` without migration; use this pattern only with a disposable
  database.

**Production rule:**
- Always preserve existing data through migration scripts
- Test migration on copy of production database first
- Keep backup before applying destructive migrations


## Clear the database before abilities as rows

The [ability rows](intents/41-ability-rows.md) migration, `20261224180000_AddCharacterAbilities`,
drops `Skills`, `LastSkillgainTimes`, `Spells` and `LastSpellgainTimes` without converting them.
It loses data on purpose: the game had no players, and the owner agreed to clear the database.

The server doesn't start on a database that has characters from before it, also deleted ones. It
names the file and leaves it as it was. To clear it:

1. Stop the server.
2. Move `elitemud.db`, and `elitemud.db-wal` and `elitemud.db-shm` if they are there, to another
   folder, or delete them. Moving them keeps a copy the previous version can still use.
3. Start the server. It creates a new database, without accounts or characters.

A database without characters needs nothing: it is migrated and keeps its accounts.

The two sections below are about older versions. A database with characters that has yet to go
through those migrations is refused before they run.

## Back up before the legacy skill ID reset

Stop the old server. The server stores `elitemud.db` beside its `content/` folder.
From that directory, use SQLite to back up the database to a separate path. Run the integrity check against the backup and expect `ok`.

```sh
sqlite3 elitemud.db '.backup /path/to/backup/elitemud-before-skill-ids.db'
sqlite3 /path/to/backup/elitemud-before-skill-ids.db 'PRAGMA quick_check'
```

Start the upgraded server. The first startup applies the
[legacy skill ID reset](intents/31-legacy-skill-ids.md) before accepting logins.
If it reports malformed JSON or a key that has acquired a skill meaning, inspect
the row and field it names before retrying. The failed reset leaves the character
fields and migration history intact.

To return to the old numbering, stop the upgraded server. Keep a separate backup
of the upgraded database if it has new progress. Restore the pre-upgrade backup
while the server is stopped, then start the old server version. The restore takes
character progress back to the time of the backup.

```sh
sqlite3 elitemud.db '.restore /path/to/backup/elitemud-before-skill-ids.db'
```

## Back up before names ignore case

The [unique names](intents/37-unique-names.md) migration can't be undone either. Back up,
check and restore as above, with a file name of its own. If two accounts or two living
characters have names that differ only by case, the first startup stops with
`UNIQUE constraint failed` and leaves the data and migration history intact.
