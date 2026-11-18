using EliteMud.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EliteMud.Tests.Api;

/// <summary>
/// Runs the API in memory against its own SQLite file, migrated the way the game server leaves it. Each factory has
/// its own database; seed it through <see cref="CreateDbContext"/>.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"elitemud-api-test-{Guid.NewGuid():N}.db");

    public ApiFactory()
    {
        using var db = CreateDbContext();
        db.Database.Migrate();
    }

    private string ConnectionString => $"Data Source={_databasePath}";

    public EliteMudDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<EliteMudDbContext>().UseSqlite(ConnectionString).Options);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:EliteMud", ConnectionString);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        // Pooled connections keep the file open
        SqliteConnection.ClearAllPools();
        File.Delete(_databasePath);
    }
}
