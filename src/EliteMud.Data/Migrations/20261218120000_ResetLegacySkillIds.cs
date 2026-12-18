using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EliteMud.Data.Migrations;

[DbContext(typeof(EliteMudDbContext))]
[Migration("20261218120000_ResetLegacySkillIds")]
public sealed class ResetLegacySkillIds : Migration
{
    // These are the keys understood by the previous release, regardless of future enum changes.
    private const string OldKeys = """
        '326', '327', '328', '329', '330', '360', '361', '362',
        'SecondAttack', 'ThirdAttack', 'FourthAttack', 'DualWield', 'Track', 'Dodge', 'Parry', 'Tumble'
        """;

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // RAISE is only available in a trigger. The temporary table and trigger
        // report the first unsafe field within the same transaction as the reset.
        migrationBuilder.Sql("""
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
                CASE WHEN NOT json_valid(Value) THEN 'malformed JSON' ELSE 'expected a JSON object' END
            FROM SavedSkillFields
            WHERE CASE
                WHEN trim(Value, char(9, 10, 13, 32)) IS NULL
                    OR trim(Value, char(9, 10, 13, 32)) = '' THEN false
                WHEN NOT json_valid(Value) THEN true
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
        // Delete top-level keys without reconstructing the other JSON values
        // through SQL types. Repeat for duplicate old keys if present.
        migrationBuilder.Sql($$"""
            WITH RECURSIVE reset(CharacterId, Value, OldKey) AS (
                SELECT CharacterId, {{field}}, (
                    SELECT key FROM json_each(CASE WHEN json_valid({{field}}) THEN {{field}} ELSE '{}' END)
                    WHERE key IN ({{OldKeys}}) LIMIT 1
                )
                FROM Characters

                UNION ALL

                SELECT CharacterId, json_remove(Value, '$."' || OldKey || '"'), (
                    SELECT key FROM json_each(json_remove(reset.Value, '$."' || OldKey || '"'))
                    WHERE key IN ({{OldKeys}}) LIMIT 1
                )
                FROM reset
                WHERE OldKey IS NOT NULL
            )
            UPDATE Characters
            SET {{field}} = reset.Value
            FROM reset
            WHERE Characters.CharacterId = reset.CharacterId
              AND reset.OldKey IS NULL
              AND Characters.{{field}} <> reset.Value;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore the database backup taken before resetting legacy skill IDs.");
}
