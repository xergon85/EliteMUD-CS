using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EliteMud.Data.Migrations
{
    /// <summary>
    /// Account and character names are compared ignoring case, and DeletedAt replaces IsDeleted. Only living
    /// characters have to have different names.
    /// </summary>
    /// <remarks>
    /// Written as SQL so that it is one transaction. For these changes EF would copy the tables, and turns foreign keys
    /// off outside the transaction to do so; a name clash found after that would leave the database half changed. Here
    /// the unique index refuses the clash and everything is rolled back. It can't be undone: a backup is the way back.
    /// </remarks>
    public partial class NamesIgnoreCase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            ReplaceNameColumn(migrationBuilder, "Accounts", "Username");
            migrationBuilder.Sql("""CREATE UNIQUE INDEX "IX_Accounts_Username" ON "Accounts" ("Username");""");

            // The time a character was deleted isn't known, so its name is held from now
            migrationBuilder.Sql("""
                ALTER TABLE "Characters" ADD COLUMN "DeletedAt" TEXT NULL;
                UPDATE "Characters" SET "DeletedAt" = datetime('now') WHERE "IsDeleted";
                ALTER TABLE "Characters" DROP COLUMN "IsDeleted";
                """);

            ReplaceNameColumn(migrationBuilder, "Characters", "Name");
            migrationBuilder.Sql(
                """CREATE UNIQUE INDEX "IX_Characters_Name" ON "Characters" ("Name") WHERE "DeletedAt" IS NULL;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Restore the database backup taken before names ignored case.");

        /// <summary>
        /// Makes the column compare ignoring case: a new column with the same values takes its place. Its index is
        /// dropped, for the caller to create again. A column added to a table with rows needs a default, which stays in
        /// the table's definition; EF always writes the name, so it is never used.
        /// </summary>
        private static void ReplaceNameColumn(MigrationBuilder migrationBuilder, string table, string column) =>
            migrationBuilder.Sql($"""
                DROP INDEX "IX_{table}_{column}";
                ALTER TABLE "{table}" ADD COLUMN "New{column}" TEXT COLLATE NOCASE NOT NULL DEFAULT '';
                UPDATE "{table}" SET "New{column}" = "{column}";
                ALTER TABLE "{table}" DROP COLUMN "{column}";
                ALTER TABLE "{table}" RENAME COLUMN "New{column}" TO "{column}";
                """);
    }
}
