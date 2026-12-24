using System.Text.Json;
using EliteMud.Application.Session;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using EliteMud.Data;
using EliteMud.Data.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Session;

public sealed class LegacySkillResetTests : IDisposable
{
    private const string Previous = "20261211182758_AddAliases";
    private const string Reset = "20261218120000_ResetLegacySkillIds";
    private const string GainTime= "2026-01-23T12:34:56Z";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-skill-reset-");

    private readonly string _contentRoot;

    public LegacySkillResetTests()
    {
        _contentRoot = Directory.CreateDirectory(Path.Combine(_folder.FullName, "content")).FullName;
        var shippedContent = Path.Combine(RealWorld.RepositoryRoot, "content");
        foreach (var folder in new[] { "rules", "classes", "races", "progression" })
        {
            Directory.CreateSymbolicLink(Path.Combine(_contentRoot, folder), Path.Combine(shippedContent, folder));
        }
    }

    [Fact]
    public void Upgrade_RemovesOnlyTheOldSkillsAndTimes_AndRunsOnlyOnce()
    {
        using var db = Open();
        MigrateTo(Previous);
        var numberKeys = new[] { "326", "327", "328", "329", "330", "360", "361", "362" };
        var nameKeys = new[] { "SecondAttack", "ThirdAttack", "FourthAttack", "DualWield", "Track", "Dodge", "Parry", "Tumble" };
        var keep = new[] { "315", "323", "324", "325", "999", "dodge", "0330" };
        var numbers = Row(db, "Numbers", Fields(numberKeys.Concat(keep), 57), Fields(numberKeys.Concat(keep), GainTime));
        Row(db, "Names", Fields(nameKeys, 45), Fields(nameKeys, GainTime));
        Row(db, "Mixed", """{"326":37,"Parry":46,"Kick":58}""", Fields(["ThirdAttack", "330", "Kick"], GainTime));
        Row(db, "Lone", """{"328":66}""", Fields(["328"], GainTime));
        Row(db, "TimeOnly", null, Fields(["Tumble"], GainTime));
        Row(db, "Empty", "", "{}");
        Row(db, "Escaped", """{"\u0033\u0032\u0038":11,"328":22,"328":33,"999":123456789012345678901}""", null);
        db.SaveChanges();
        db.ChangeTracker.Clear();

        Start();

        var rows = db.Characters.ToDictionary(row => row.Name);
        Assert.Equal(Fields(keep, 57), rows["Numbers"].Skills);
        Assert.Equal(Fields(keep, GainTime), rows["Numbers"].LastSkillgainTimes);
        foreach (var name in new[] { "Names", "Lone" })
        {
            Assert.Equal("{}", rows[name].Skills);
            Assert.Equal("{}", rows[name].LastSkillgainTimes);
        }
        Assert.Equal("""{"Kick":58}""", rows["Mixed"].Skills);
        Assert.Equal(Fields(["Kick"], GainTime), rows["Mixed"].LastSkillgainTimes);
        Assert.Null(rows["TimeOnly"].Skills);
        Assert.Equal("{}", rows["TimeOnly"].LastSkillgainTimes);
        Assert.Equal("", rows["Empty"].Skills);
        Assert.Equal("{}", rows["Empty"].LastSkillgainTimes);
        Assert.Equal("""{"999":123456789012345678901}""", rows["Escaped"].Skills);
        Assert.Equal(numbers.Spells, rows["Numbers"].Spells);
        Assert.Equal(numbers.LastSpellgainTimes, rows["Numbers"].LastSpellgainTimes);
        Assert.Equal(numbers.Gold, rows["Numbers"].Gold);
        Assert.Equal(numbers.Aliases, rows["Numbers"].Aliases);

        foreach (var name in new[] { "Numbers", "Names", "Mixed", "Lone", "TimeOnly" })
        {
            var player = Load(rows[name]);
            foreach (var skill in new[]
            {
                new SkillId(304), new SkillId(326), new SkillId(327), new SkillId(317),
                new SkillId(333), new SkillId(318), new SkillId(328), new SkillId(338)
            })
            {
                Assert.False(player.HasSkill(skill));
                Assert.DoesNotContain(skill, player.GetAllSkillgainTimes().Keys);
            }
        }

        var lone = Load(rows["Lone"]);
        var gain = DateTime.Parse(GainTime, null, System.Globalization.DateTimeStyles.RoundtripKind);
        lone.SetSkill(new SkillId(328), 82);
        lone.SetSkillgainTime(new SkillId(328), gain);
        CharacterMapper.UpdateCharacterFromPlayerState(rows["Lone"], lone);
        db.SaveChanges();
        using var restarted = Open();
        Start();
        var learned = restarted.Characters.Single(row => row.Name == "Lone");
        Assert.Equal("""{"328":82}""", learned.Skills);
        Assert.Equal(Fields(["328"], GainTime), learned.LastSkillgainTimes);
        var reloaded = Load(learned);
        Assert.Equal(82, reloaded.GetSkill(new SkillId(328)));
        Assert.Equal(gain, reloaded.GetAllSkillgainTimes()[new SkillId(328)]);
    }

    [Theory]
    [InlineData("328", true)]
    [InlineData("328", false)]
    [InlineData("FourthAttack", true)]
    [InlineData("FourthAttack", false)]
    public void Upgrade_PreservesKeysThatOnlyShareAnOldKeyPrefix(string key, bool unknownFirst)
    {
        using var db = Open();
        MigrateTo(Previous);

        var unknownSkill = $"\"{key}\\u0000more\":77";
        var oldSkill = $"\"{key}\":1";
        const string otherSkills = "\"323\":88,\"304\\u0000more\":91";
        var unknownTime = $"\"{key}\\u0000more\":\"{GainTime}\"";
        var oldTime = $"\"{key}\":\"{GainTime}\"";
        const string otherTime = "\"unknown\":\"\\u0001A\\u0000\\\\u0000\"";
        var skills = unknownFirst ? new[] { unknownSkill, oldSkill, otherSkills } : [oldSkill, unknownSkill, otherSkills];
        var times = unknownFirst ? new[] { unknownTime, oldTime, otherTime } : [oldTime, unknownTime, otherTime];
        Row(db, "Prefixes", $"{{{string.Join(",", skills)}}}", $"{{{string.Join(",", times)}}}");
        db.SaveChanges();
        db.ChangeTracker.Clear();

        Start();

        var row = db.Characters.Single();
        Assert.Equal($"{{{unknownSkill},{otherSkills}}}", row.Skills);
        Assert.Equal($"{{{unknownTime},{otherTime}}}", row.LastSkillgainTimes);
    }

    [Theory]
    [InlineData("\u00a0", "\f")]
    [InlineData("\v\u0085\u1680\u2000\u200a", "\u2028\u2029\u202f\u205f\u3000")]
    public void Upgrade_LeavesWhitespaceOnlyFieldsExactlyAsSaved(string skills, string times)
    {
        using var db = Open();
        MigrateTo(Previous);
        Row(db, "Whitespace", skills, times);
        db.SaveChanges();
        db.ChangeTracker.Clear();

        Start();

        var row = db.Characters.Single();
        Assert.Equal(skills, row.Skills);
        Assert.Equal(times, row.LastSkillgainTimes);
    }

    [Theory]
    [InlineData("Skills", """{"304":75}""", "304")]
    [InlineData("Skills", """{"\u0033\u0031\u0037":75}""", "317")]
    [InlineData("Skills", """{"318":75}""", "318")]
    [InlineData("Skills", """{"333":75}""", "333")]
    [InlineData("LastSkillgainTimes", """{"338":"2026-01-23T12:34:56Z"}""", "338")]
    [InlineData("Skills", """{"328":""", "malformed")]
    [InlineData("Skills", "{\"328\":1}\0garbage", "malformed")]
    [InlineData("LastSkillgainTimes", "{}\0garbage", "malformed")]
    [InlineData("LastSkillgainTimes", "[]", "object")]
    public void Upgrade_RefusesUnsafeData_AndPreservesBothRowsAndHistory(string field, string input, string reason)
    {
        using var db = Open();
        MigrateTo(Previous);
        var good = Row(db, "Good", """{"328":93}""", Fields(["Dodge"], GainTime));
        var bad = Row(db, "Bad", field == "Skills" ? input : "{}", field == "LastSkillgainTimes" ? input : null);
        db.SaveChanges();
        var history = db.Database.GetAppliedMigrations().ToArray();
        db.ChangeTracker.Clear();

        var error = Assert.Throws<SqliteException>(Start);

        Assert.Contains($"Character {bad.CharacterId}", error.Message);
        Assert.Contains(field, error.Message);
        Assert.Contains(reason, error.Message);
        Assert.Equal(history, db.Database.GetAppliedMigrations());
        var unchanged = db.Characters.Single(row => row.Name == "Good");
        Assert.Equal(good.Skills, unchanged.Skills);
        Assert.Equal(good.LastSkillgainTimes, unchanged.LastSkillgainTimes);
        var refused = db.Characters.Single(row => row.Name == "Bad");
        Assert.Equal(bad.Skills, refused.Skills);
        Assert.Equal(bad.LastSkillgainTimes, refused.LastSkillgainTimes);

        if (field == "Skills")
        {
            refused.Skills = "{}";
        }
        else
        {
            refused.LastSkillgainTimes = "{}";
        }
        db.SaveChanges();
        db.ChangeTracker.Clear();
        Start();
        Assert.Contains(db.Database.GetAppliedMigrations(), id => id.EndsWith("_ResetLegacySkillIds", StringComparison.Ordinal));
        var afterRetry = db.Characters.Single(row => row.Name == "Good");
        Assert.Equal("{}", afterRetry.Skills);
        Assert.Equal("{}", afterRetry.LastSkillgainTimes);
    }

    [Fact]
    public void FreshDatabase_AppliesTheResetMigration()
    {
        using var db = Open();
        Start();
        Assert.Contains(db.Database.GetAppliedMigrations(), id => id.EndsWith("_ResetLegacySkillIds", StringComparison.Ordinal));
        Assert.Empty(db.Characters);
    }

    [Fact]
    public void Downgrade_ToAddAliases_RequiresBackupAndLeavesDataAndHistoryIntact()
    {
        using var db = Open();
        MigrateTo(Reset);
        var learned = Row(db, "Learned", """{"328":82}""", Fields(["328"], GainTime));
        db.SaveChanges();
        db.ChangeTracker.Clear();
        var history = db.Database.GetAppliedMigrations().ToArray();

        var error = Assert.Throws<NotSupportedException>(() => MigrateTo(Previous));

        Assert.Contains("Restore the database backup", error.Message);
        Assert.Equal(history, db.Database.GetAppliedMigrations());
        var row = db.Characters.Single();
        Assert.Equal(learned.Skills, row.Skills);
        Assert.Equal(learned.LastSkillgainTimes, row.LastSkillgainTimes);
        Assert.Equal(learned.Spells, row.Spells);
        Assert.Equal(learned.Gold, row.Gold);
    }

    private void Start() => ServerBootstrap.CreateServer(0, _contentRoot);

    private static PlayerState Load(Character row) =>
        CharacterMapper.ToPlayerState(row, 1, RealWorld.State, TestAffects.Definitions, NullLogger.Instance);

    private EliteMudDbContext Open() => new RowsOfAnyVersion(Options);

    private void MigrateTo(string migration)
    {
        using var db = new EliteMudDbContext(Options);
        db.Database.Migrate(migration);
    }

    private DbContextOptions<EliteMudDbContext> Options => new DbContextOptionsBuilder<EliteMudDbContext>()
        .UseSqlite($"Data Source={Path.Combine(_folder.FullName, "elitemud.db")};Pooling=False").Options;

    /// <summary>
    /// Reads and writes characters before and after the upgrade: it leaves out the column a later migration adds.
    /// </summary>
    private sealed class RowsOfAnyVersion(DbContextOptions<EliteMudDbContext> options) : EliteMudDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<Character>().Ignore(character => character.DeletedAt);
        }
    }

    private static string Fields<T>(IEnumerable<string> keys, T value) =>
        JsonSerializer.Serialize(keys.ToDictionary(key => key, _ => value));

    private static Character Row(EliteMudDbContext db, string name, string? skills, string? times)
    {
        var row = new Character
        {
            Account = new Account { Username = name, PasswordHash = "test" },
            Name = name,
            Race = "Human",
            CharacterClass = "Warrior",
            Skills = skills,
            LastSkillgainTimes = times,
            Spells = """{"32":77}""",
            LastSpellgainTimes = Fields(["32"], GainTime),
            Gold = 184,
            Aliases = """[{"Name":"k","Text":"kill"}]"""
        };
        db.Characters.Add(row);
        return row;
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
