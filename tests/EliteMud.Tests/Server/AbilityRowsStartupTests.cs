using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Server;
using EliteMud.Tests.Session;
using Microsoft.EntityFrameworkCore;

namespace EliteMud.Tests.Server;

/// <summary>
/// The server doesn't start on a database with characters from before abilities were rows, and leaves it as it was
/// (docs/intents/41-ability-rows.md).
/// </summary>
public sealed class AbilityRowsStartupTests : IDisposable
{
    private const string JustBefore = "20261224120000_NamesIgnoreCase";
    private const string LongBefore = "20261211182758_AddAliases";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-old-database-");
    private readonly string _contentRoot;

    public AbilityRowsStartupTests()
    {
        _contentRoot = Directory.CreateDirectory(Path.Combine(_folder.FullName, "content")).FullName;
        foreach (var folder in new[] { "rules", "classes", "races", "progression" })
        {
            Directory.CreateSymbolicLink(
                Path.Combine(_contentRoot, folder), Path.Combine(RealWorld.RepositoryRoot, "content", folder));
        }
    }

    public void Dispose() => _folder.Delete(recursive: true);

    [Theory]
    [InlineData(JustBefore)]
    [InlineData(LongBefore)] // the migrations in between would change the file before the last one refused it
    public void AnOldCharacter_StopsTheServer_AndTheFileIsAsItWas(string migration)
    {
        AddOldCharacter(migration);

        AssertRefused();
    }

    /// <summary>It could still be brought back, and would then know nothing.</summary>
    [Fact]
    public void ADeletedOldCharacter_StopsTheServerToo()
    {
        AddOldCharacter(JustBefore);
        using (var db = Open())
        {
            db.Database.ExecuteSqlRaw("UPDATE Characters SET DeletedAt = '2026-12-24 12:00:00'");
        }

        AssertRefused();
    }

    [Fact]
    public void ANewDatabase_JustStarts_AndStartsAgainWithTheCharactersItGot()
    {
        ServerBootstrap.CreateServer(0, _contentRoot);
        using (var db = Open())
        {
            db.Characters.Add(new Character
            {
                Account = new Account { Username = "owner", PasswordHash = "x" }, Name = "Thor", Race = "human",
                CharacterClass = "ranger"
            }.WithSkill(333, 75));
            db.SaveChanges();
        }

        ServerBootstrap.CreateServer(0, _contentRoot);

        using var after = Open();
        Assert.Equal("skill 333 75%", after.Characters.Include(thor => thor.Abilities).Single().AbilityRows());
    }

    [Theory]
    [InlineData(JustBefore)]
    [InlineData(LongBefore)]
    public void AnOldDatabaseWithoutCharacters_JustStarts_AndKeepsItsAccounts(string migration)
    {
        MigrateTo(migration);
        using (var old = OldDatabase.In(DatabaseFile))
        {
            old.Accounts.Add(new Account { Username = "owner", PasswordHash = "x" });
            old.SaveChanges();
        }

        ServerBootstrap.CreateServer(0, _contentRoot);

        using var db = Open();
        Assert.Empty(db.Database.GetPendingMigrations());
        Assert.Equal("owner", db.Accounts.Single().Username);
    }

    private void AssertRefused()
    {
        var before = File.ReadAllBytes(DatabaseFile);

        var error = Assert.Throws<OldDatabaseException>(() => { ServerBootstrap.CreateServer(0, _contentRoot); });

        Assert.Contains(DatabaseFile, error.Message);
        Assert.Contains("skills and spells", error.Message);
        Assert.Contains("has to be cleared", error.Message);
        Assert.Equal(before, File.ReadAllBytes(DatabaseFile));
        using var old = OldDatabase.In(DatabaseFile);
        var thor = old.Characters.Single();
        Assert.Equal(("Thor", """{"333":75}"""), (thor.Name, thor.Skills));
    }

    private void AddOldCharacter(string migration)
    {
        MigrateTo(migration);
        using var old = OldDatabase.In(DatabaseFile);
        old.Characters.Add(new OldCharacter
        {
            Account = new Account { Username = "owner", PasswordHash = "x" }, Name = "Thor", Skills = """{"333":75}"""
        });
        old.SaveChanges();
    }

    private void MigrateTo(string migration)
    {
        using var db = Open();
        db.Database.Migrate(migration);
    }

    private string DatabaseFile => Path.Combine(_folder.FullName, "elitemud.db");

    private EliteMudDbContext Open() => new(new DbContextOptionsBuilder<EliteMudDbContext>()
        .UseSqlite($"Data Source={DatabaseFile};Pooling=False").Options);
}
