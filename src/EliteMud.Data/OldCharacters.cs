using Microsoft.Data.Sqlite;

namespace EliteMud.Data;

/// <summary>
/// Characters saved before what they know was stored as one row per ability (docs/intents/41-ability-rows.md). They
/// can't be loaded any more.
/// </summary>
public static class OldCharacters
{
    /// <summary>
    /// Whether the database holds any, living or deleted. Asked before the migrations run, of a connection that can't
    /// write, so the file stays as it was. A file that doesn't exist holds none, and isn't created.
    /// </summary>
    public static bool AreIn(string databasePath)
    {
        if (!File.Exists(databasePath))
        {
            return false;
        }

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        connection.Open();

        return Any(connection, "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'Characters'")
            && !Any(connection, "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'CharacterAbilities'")
            && Any(connection, "SELECT 1 FROM \"Characters\"");
    }

    private static bool Any(SqliteConnection connection, string query)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT EXISTS ({query})";
        return (long)command.ExecuteScalar()! == 1;
    }
}
