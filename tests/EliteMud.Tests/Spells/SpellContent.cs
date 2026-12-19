using System.Text.Json.Nodes;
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
    /// (no zones if not), and the old file of every spell when given. Rules, classes, skills and spells are not linked, in any
    /// case variants, so nothing written in the copy goes through to the real content.
    /// </summary>
    public string Folder(SpellTree? spells, bool zones = true, string? bundle = null, bool includeSkills = true)
    {
        var root = Directory.CreateTempSubdirectory("elitemud-spellcheck-").FullName;
        _roots.Add(root);
        var content = Directory.CreateDirectory(Path.Combine(root, "content")).FullName;
        foreach (var folder in Directory.GetDirectories(Path.Combine(_repository, "content"))
                     .Where(folder => !new[] { "rules", "skills", "spells", "classes" }
                         .Contains(Path.GetFileName(folder), StringComparer.OrdinalIgnoreCase)))
        {
            Directory.CreateSymbolicLink(Path.Combine(content, Path.GetFileName(folder)), folder);
        }

        CopyClassRules(Path.Combine(_repository, "content"), content, includeSkills);

        spells?.WriteTo(content);
        if (includeSkills)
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

    internal static void CopyClassRules(string sourceContent, string content, bool useStartingSkills = true)
    {
        foreach (var tree in new[] { "rules/classes", "rules/class-families" })
        {
            var source = Path.Combine(sourceContent, tree);
            foreach (var file in ContentDiscovery.Find(sourceContent, tree).Files)
            {
                var target = Path.Combine(content, tree, Path.GetRelativePath(source, file.FullPath));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (useStartingSkills || tree != "rules/classes")
                {
                    File.Copy(file.FullPath, target);
                }
                else
                {
                    var fixture = JsonNode.Parse(File.ReadAllText(file.FullPath))!.AsObject();
                    fixture["startingSkills"] = new JsonArray();
                    File.WriteAllText(target, fixture.ToJsonString());
                }
            }
        }
    }

    /// <summary>Where a finding is: its file, and the path in it if any, "rules/spells/bless.json, effects[0]".</summary>
    public static string At(SpellFinding finding) =>
        string.Join(", ", new[] { finding.File, finding.Path }.Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>
    /// What the reader, the rules startup builds, startup's report and --validate tell: the same errors, these and no
    /// others, each by <see cref="At"/>; startup doesn't stop over them. <paramref name="world"/> is how many world
    /// errors --validate adds.
    /// </summary>
    public static ServerBootstrap.LoadedRules Check(
        string content, IReadOnlyList<(string At, string Message)> errors, int world = 0)
    {
        static IEnumerable<(string, string)> Errors(IEnumerable<SpellFinding> findings) => findings
            .Where(finding => finding.Severity == ContentSeverity.Error)
            .Select(finding => (At(finding), finding.Message))
            .Order();

        var read = ContentLoader.ReadSpells(content);
        var rules = ServerBootstrap.BuildRules(content);
        ServerBootstrap.StopOnBrokenRules(rules);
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
        Assert.Equal(errors.Count + world, verified);
        var printed = output.ToString().Split(Environment.NewLine);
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
