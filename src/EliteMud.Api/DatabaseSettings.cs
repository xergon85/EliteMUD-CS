using EliteMud.Data;
using Microsoft.Data.Sqlite;

namespace EliteMud.Api;

internal static class DatabaseSettings
{
    /// <summary>
    /// <c>ConnectionStrings:EliteMud</c> when set, otherwise the game folder's <c>elitemud.db</c> (the same file the
    /// game server uses). The database must already exist: the game server creates and migrates it, the API doesn't.
    /// </summary>
    public static string ConnectionString(IConfiguration configuration, IHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString("EliteMud")
                               ?? $"Data Source={GameFolder.DatabasePath(environment.ContentRootPath)}";

        var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;
        if (!File.Exists(dataSource))
        {
            throw new InvalidOperationException(
                $"No database at '{Path.GetFullPath(dataSource)}'. Start the game server once to create it, " +
                "or point ConnectionStrings:EliteMud at an existing elitemud.db.");
        }

        return connectionString;
    }
}
