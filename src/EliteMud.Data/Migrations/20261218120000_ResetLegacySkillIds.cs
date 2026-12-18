using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EliteMud.Data.Migrations;

[DbContext(typeof(EliteMudDbContext))]
[Migration("20261218120000_ResetLegacySkillIds")]
public sealed class ResetLegacySkillIds : Migration
{
    // These are the keys understood by the previous release, regardless of future enum changes.
    private static readonly string[] OldKeys =
    [
        "326", "327", "328", "329", "330", "360", "361", "362",
        "SecondAttack", "ThirdAttack", "FourthAttack", "DualWield", "Track", "Dodge", "Parry", "Tumble"
    ];

    // Match the whitespace accepted as an empty field by SavedJson.
    private const string Whitespace = """
        char(0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x20, 0x85, 0xA0, 0x1680,
             0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006, 0x2007, 0x2008, 0x2009, 0x200A,
             0x2028, 0x2029, 0x202F, 0x205F, 0x3000)
        """;

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // RAISE is only available in a trigger. The temporary table and trigger
        // report the first unsafe field within the same transaction as the reset.
        migrationBuilder.Sql($$"""
            CREATE TEMP TABLE SkillResetFailure (Message TEXT NOT NULL);
            CREATE TEMP TRIGGER RefuseSkillReset
            BEFORE INSERT ON SkillResetFailure
            BEGIN
                SELECT RAISE(ABORT, NEW.Message);
            END;

            CREATE TEMP VIEW SavedSkillFields AS
                SELECT CharacterId, 'Skills' AS Field, Skills AS Value FROM Characters
                UNION ALL
                SELECT CharacterId, 'LastSkillgainTimes', LastSkillgainTimes FROM Characters;

            INSERT INTO SkillResetFailure
            SELECT 'Character ' || CharacterId || ', ' || Field || ': ' ||
                CASE
                    WHEN instr(Value, char(0)) > 0 THEN 'malformed JSON (embedded NUL)'
                    WHEN NOT json_valid(Value) THEN 'malformed JSON'
                    ELSE 'expected a JSON object'
                END
            FROM SavedSkillFields
            WHERE CASE
                WHEN Value IS NULL OR trim(Value, {{Whitespace}}) = '' THEN false
                WHEN instr(Value, char(0)) > 0 OR NOT json_valid(Value) THEN true
                ELSE json_type(Value) NOT IN ('object', 'null')
            END
            LIMIT 1;

            INSERT INTO SkillResetFailure
            SELECT 'Character ' || CharacterId || ', ' || Field ||
                ': previously unknown skill key ' || entry.key || ' now has a meaning'
            FROM SavedSkillFields, json_each(
                CASE WHEN json_valid(SavedSkillFields.Value) THEN SavedSkillFields.Value ELSE '{}' END
            ) AS entry
            WHERE entry.key IN ('304', '317', '318', '333', '338')
            LIMIT 1;

            DROP VIEW SavedSkillFields;
            DROP TABLE SkillResetFailure;
            """);

        ResetField(migrationBuilder, "Skills");
        ResetField(migrationBuilder, "LastSkillgainTimes");
    }

    private static void ResetField(MigrationBuilder migrationBuilder, string field)
    {
        var keys = string.Join(", ", OldKeys.Select(key => $"'{key}'"));
        var paths = string.Join(", ", OldKeys.Select(key => $"'$.\"{key}\"'"));

        // SQLite's path matcher can stop at an escaped NUL in a property name.
        // Protect the offending escape with \u0001A and encode existing \u0001
        // sequences as \u0001B so the replacement is reversible. json_remove
        // preserves these escapes and the other JSON values, including big numbers.
        // Each pass removes one copy of each old key. The greatest copy count
        // bounds the number of passes even when old keys are repeated.
        migrationBuilder.Sql($$"""
            WITH RECURSIVE reset(CharacterId, Value, Passes) AS (
                SELECT CharacterId,
                    replace(replace({{field}}, '\u0001', '\u0001B'), '\u0000', '\u0001A'),
                    (
                        SELECT max(Copies)
                        FROM (
                            SELECT count(*) AS Copies
                            FROM json_each(CASE WHEN json_valid({{field}}) THEN {{field}} ELSE '{}' END)
                            WHERE key IN ({{keys}})
                            GROUP BY key
                        )
                    )
                FROM Characters

                UNION ALL

                SELECT CharacterId, json_remove(Value, {{paths}}), Passes - 1
                FROM reset
                WHERE Passes > 0
            )
            UPDATE Characters
            SET {{field}} = replace(replace(reset.Value, '\u0001A', '\u0000'), '\u0001B', '\u0001')
            FROM reset
            WHERE Characters.CharacterId = reset.CharacterId
              AND reset.Passes = 0;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore the database backup taken before resetting legacy skill IDs.");
}
