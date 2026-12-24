using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EliteMud.Data.Migrations
{
    /// <summary>
    /// What a character knows becomes one row per ability, and the four text columns go without being converted: the
    /// owner clears a database with characters from before (docs/intents/41-ability-rows.md). Every character's name
    /// gets an index, beside the unique one for living characters.
    /// </summary>
    /// <remarks>
    /// The server checks for such characters before it runs any migration. The check here is for whoever migrates
    /// without the server. The columns are dropped in SQL, as in <see cref="NamesIgnoreCase"/>: EF would copy the table,
    /// with foreign keys turned off outside the transaction.
    /// </remarks>
    public partial class AddCharacterAbilities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // RAISE is only available in a trigger
            migrationBuilder.Sql("""
                CREATE TEMP TABLE OldCharacter (CharacterId INTEGER NOT NULL);
                CREATE TEMP TRIGGER RefuseOldCharacter
                BEFORE INSERT ON OldCharacter
                BEGIN
                    SELECT RAISE(ABORT, 'The database has characters from before abilities were rows; it has to be cleared');
                END;
                INSERT INTO OldCharacter SELECT CharacterId FROM "Characters" LIMIT 1;
                DROP TABLE OldCharacter;
                """);

            migrationBuilder.CreateTable(
                name: "CharacterAbilities",
                columns: table => new
                {
                    CharacterId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    Number = table.Column<int>(type: "INTEGER", nullable: false),
                    Proficiency = table.Column<byte>(type: "INTEGER", nullable: false),
                    ImprovedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CharacterAbilities", x => new { x.CharacterId, x.Kind, x.Number });
                    table.CheckConstraint("CK_CharacterAbilities_ImprovedAt",
                        "\"ImprovedAt\" IS NULL OR (typeof(\"ImprovedAt\") = 'text' AND length(\"ImprovedAt\") = length(CAST(\"ImprovedAt\" AS BLOB)) AND substr(\"ImprovedAt\", 1, 4) >= '0001' AND datetime(substr(\"ImprovedAt\", 1, 19), '+0 days') IS substr(\"ImprovedAt\", 1, 19) AND (length(\"ImprovedAt\") = 19 OR (length(\"ImprovedAt\") BETWEEN 21 AND 27 AND substr(\"ImprovedAt\", 20, 1) = '.' AND substr(\"ImprovedAt\", 21) NOT GLOB '*[^0-9]*')))");
                    table.CheckConstraint("CK_CharacterAbilities_Kind", "\"Kind\" IN ('skill', 'spell')");
                    table.CheckConstraint("CK_CharacterAbilities_Number",
                        "typeof(\"Number\") = 'integer' AND \"Number\" BETWEEN 1 AND 2147483647");
                    table.CheckConstraint("CK_CharacterAbilities_Proficiency",
                        "typeof(\"Proficiency\") = 'integer' AND \"Proficiency\" BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_CharacterAbilities_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "CharacterId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                ALTER TABLE "Characters" DROP COLUMN "Skills";
                ALTER TABLE "Characters" DROP COLUMN "LastSkillgainTimes";
                ALTER TABLE "Characters" DROP COLUMN "Spells";
                ALTER TABLE "Characters" DROP COLUMN "LastSpellgainTimes";
                CREATE INDEX "IX_Characters_Name_All" ON "Characters" ("Name");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Restore the database backup taken before abilities were rows.");
    }
}
