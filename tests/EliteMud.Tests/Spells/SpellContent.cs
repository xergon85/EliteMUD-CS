using EliteMud.Application.Spells;
using EliteMud.Application.World.Validation;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Skills;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Spells;

/// <summary>
/// Copies of the content with their spells changed, checked as a builder would see them: through the reader, the rules
/// startup builds (with startup's report) and --validate, which must tell the same errors, by place and reason, and no
/// other (docs/intents/26-spell-content-validation.md, 27-individual-spell-files.md). Deletes its copies.
/// </summary>
/// <param name="repository">Whose content and zones a copy links to: the repository's own if not given</param>
internal sealed class SpellContent(string? repository = null) : IDisposable
{
    private readonly List<string> _roots = [];
    private readonly string _repository = repository ?? RealWorld.RepositoryRoot;

    public void Dispose() => _roots.ForEach(root => Directory.Delete(root, recursive: true));

    /// <summary>
    /// A copy of the content with these spell files, its other folders and the zones beside it linked to the real ones
    /// (no zones if not), and the old file of every spell when given. Rules, skills and spells are not linked, in any
    /// case variants, so nothing written in the copy goes through to the real content.
    /// </summary>
    public string Folder(SpellTree? spells, bool zones = true, string? bundle = null)
    {
        var root = Directory.CreateTempSubdirectory("elitemud-spellcheck-").FullName;
        _roots.Add(root);
        var content = Directory.CreateDirectory(Path.Combine(root, "content")).FullName;
        foreach (var folder in Directory.GetDirectories(Path.Combine(_repository, "content"))
                     .Where(folder => !new[] { "rules", "skills", "spells", "mob-classes" }
                         .Contains(Path.GetFileName(folder), StringComparer.OrdinalIgnoreCase)))
        {
            Directory.CreateSymbolicLink(Path.Combine(content, Path.GetFileName(folder)), folder);
        }

        RealWorld.CopyMobClasses(content);

        spells?.WriteTo(content);
        SkillTree.Shipped(Path.Combine(RealWorld.RepositoryRoot, "content")).WriteTo(content);
        if (bundle is not null)
        {
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(content, "spells")).FullName,
                "spells.json"), bundle);
        }

        if (zones)
        {
            Directory.CreateSymbolicLink(Path.Combine(root, "zones"), Path.Combine(_repository, "zones"));
        }

        return content;
    }

    /// <summary>Where a finding is: its file, and the path in it if any, "rules/spells/bless.json, effects[0]".</summary>
    public static string At(SpellFinding finding) =>
        string.Join(", ", new[] { finding.File, finding.Path }.Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>What is told of a file whose number, name or slug the files at <paramref name="others"/> have too.</summary>
    public static string Shared(object written, string others) =>
        $"is {written}, as at {others}; the server doesn't start while two abilities share a number, name or slug";

    /// <summary>
    /// What the reader, the rules startup builds, startup's report and --validate tell: the same errors, these and no
    /// others, each by <see cref="At"/>; startup doesn't stop over them. <paramref name="world"/> is how many world
    /// errors --validate adds. <paramref name="clashes"/> are the abilities that share a number, name or slug, which
    /// startup does stop over.
    /// </summary>
    public static ServerBootstrap.LoadedRules Check(
        string content, IReadOnlyList<(string At, string Message)> errors, int world = 0,
        IReadOnlyList<(string At, string Message)>? clashes = null)
    {
        clashes ??= [];

        static IEnumerable<(string, string)> Errors(IEnumerable<SpellFinding> findings) => findings
            .Where(finding => finding.Severity == ContentSeverity.Error)
            .Select(finding => (At(finding), finding.Message))
            .Order();

        var read = ContentLoader.ReadSpells(content);
        var rules = ServerBootstrap.BuildRules(content);
        Assert.Equal(clashes.Order(),
            rules.AbilityClashes.Select(clash => (clash.Location.Split(" (")[0], clash.Message)).Order());
        if (clashes.Count == 0)
        {
            ServerBootstrap.StopOnBrokenRules(rules);
        }
        else
        {
            var stopped = Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.StopOnBrokenRules(rules));
            Assert.All(rules.AbilityClashes,
                clash => Assert.Contains($"{clash.Location}: {clash.Message}", stopped.Message));
        }

        var log = new FakeLogger();
        ServerBootstrap.ReportSpells(rules, log);
        Assert.Equal(
            rules.SpellFindings.Select(finding => (finding.Severity == ContentSeverity.Error ? LogLevel.Error : LogLevel.Warning,
                $"Spell content: {finding.Detail}")),
            log.Collector.GetSnapshot().SkipLast(1).Select(record => (record.Level, record.Message)));
        var output = new StringWriter();
        var verified = ServerBootstrap.ValidateContent(content, output);

        Assert.Equal(errors.Order(), Errors(rules.SpellFindings));
        Assert.Equal(read.Findings, rules.SpellFindings.Take(read.Findings.Count));
        Assert.Equal(errors.Count + clashes.Count + world, verified);
        var printed = output.ToString().Split(Environment.NewLine);
        Assert.All(rules.AbilityClashes, clash => Assert.Contains(
            $"Error\tAbilities clash\t{clash.Location}\t{clash.Message}", printed));
        Assert.All(rules.SpellFindings, finding => Assert.Contains(
            $"{finding.Severity}\t{finding.Category}\t{finding.Location}\t{finding.Message}", printed));
        var summary = log.Collector.GetSnapshot()[^1];
        if (rules.SpellFindings.Count == 0)
        {
            Assert.Equal(LogLevel.Information, summary.Level);
        }
        else
        {
            Assert.Equal(errors.Count > 0 ? LogLevel.Error : LogLevel.Warning, summary.Level);
            Assert.Contains($"*** Spell content: {errors.Count} error(s), ", summary.Message);
            Assert.Contains("dotnet run --project src/EliteMud.Server -- --validate", summary.Message);
        }

        return rules;
    }
}
