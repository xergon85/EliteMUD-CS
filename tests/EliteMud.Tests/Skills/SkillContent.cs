using EliteMud.Application.World.Validation;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Skills;

/// <summary>Disposable content copies used to read, start and validate skill files.</summary>
internal sealed class SkillContent(string? repository = null) : IDisposable
{
    private readonly List<string> _roots = [];
    private readonly string _repository = repository ?? RealWorld.RepositoryRoot;

    public void Dispose() => _roots.ForEach(root => Directory.Delete(root, recursive: true));

    public string Folder(SkillTree? skills, bool zones = true, string? bundle = null, SpellTree? spells = null)
    {
        var root = Directory.CreateTempSubdirectory("elitemud-skillcheck-").FullName;
        _roots.Add(root);
        var content = Directory.CreateDirectory(Path.Combine(root, "content")).FullName;
        foreach (var folder in Directory.GetDirectories(Path.Combine(_repository, "content"))
                     .Where(folder => !new[] { "rules", "skills", "spells", "mob-classes" }
                         .Contains(Path.GetFileName(folder), StringComparer.OrdinalIgnoreCase)))
        {
            Directory.CreateSymbolicLink(Path.Combine(content, Path.GetFileName(folder)), folder);
        }

        RealWorld.CopyMobClasses(content);

        // Do not link rules or skills: the fixture writes beneath both, and case-only names alias on some file systems.
        if (skills is not null)
        {
            skills.WriteTo(content);
        }

        (spells ?? SpellTree.Shipped()).WriteTo(content);
        if (bundle is not null)
        {
            var old = Path.Combine(content, "skills", "skills.json");
            Directory.CreateDirectory(Path.GetDirectoryName(old)!);
            File.WriteAllText(old, bundle);
        }

        if (zones)
        {
            Directory.CreateSymbolicLink(Path.Combine(root, "zones"), Path.Combine(_repository, "zones"));
        }

        return content;
    }

    /// <summary>What the skill reader, startup report and --validate say about this disposable content tree.</summary>
    /// <param name="clashes">How many findings of abilities that share a number, name or slug, which stop startup</param>
    public static ServerBootstrap.LoadedRules Check(string content, int world = 0, int clashes = 0)
    {
        var read = ContentLoader.ReadSkills(content);
        var rules = ServerBootstrap.BuildRules(content);
        Assert.Equal(clashes, rules.AbilityClashes.Count);
        if (clashes == 0)
        {
            ServerBootstrap.StopOnBrokenRules(rules);
        }
        else
        {
            Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.StopOnBrokenRules(rules));
        }

        Assert.Equal(read.Findings, rules.SkillFindings);
        Assert.Equal(read.Findings, ContentLoader.ReadSkills(content).Findings);
        var log = new FakeLogger();
        ServerBootstrap.ReportSkills(rules, log);
        var logged = log.Collector.GetSnapshot();
        Assert.Equal(rules.SkillFindings.Count + 1, logged.Count);
        Assert.Equal(rules.SkillFindings.Select(finding => (
                finding.Severity == ContentSeverity.Error ? LogLevel.Error : LogLevel.Warning,
                $"Skill content: {finding.Detail}")),
            logged.Take(rules.SkillFindings.Count).Select(record => (record.Level, record.Message)));

        var output = new StringWriter();
        var verified = ServerBootstrap.ValidateContent(content, output);
        Assert.Equal(world + clashes + rules.SkillFindings.Count(finding => finding.Severity == ContentSeverity.Error), verified);
        var printed = output.ToString().Split(Environment.NewLine);
        Assert.All(rules.SkillFindings, finding => Assert.Equal(1, printed.Count(line =>
            line == $"{finding.Severity}\t{finding.Category}\t{finding.Location}\t{finding.Message}")));

        var errors = rules.SkillFindings.Count(finding => finding.Severity == ContentSeverity.Error);
        var warnings = rules.SkillFindings.Count(finding => finding.Severity == ContentSeverity.Warning);
        var summary = logged[^1];
        if (errors + warnings == 0)
        {
            Assert.Equal(LogLevel.Information, summary.Level);
            Assert.Contains($"Skill content: {rules.Skills.Count} skills, no problems found.", summary.Message);
        }
        else
        {
            Assert.Equal(errors > 0 ? LogLevel.Error : LogLevel.Warning, summary.Level);
            Assert.Contains($"*** Skill content: {errors} error(s), {warnings} warning(s),", summary.Message);
            Assert.Contains("dotnet run --project src/EliteMud.Server -- --validate", summary.Message);
        }

        return rules;
    }
}
