using EliteMud.IO;
using EliteMud.Application.Skills;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using Microsoft.Extensions.Logging;
using static EliteMud.IO.AbilityDocumentIdentity;

namespace EliteMud.Server;

/// <summary>Skills read from their individual files, findings, and the number left out.</summary>
internal sealed record SkillFile(
    IReadOnlyDictionary<SkillId, SkillMetadata> Skills, AbilityCatalog<SkillId> Catalog,
    IReadOnlyList<SkillFinding> Findings, int LeftOut);

/// <summary>Discovers skills under rules/skills and reports the shared reader's findings.</summary>
internal static partial class ContentLoader
{
    private const string SkillsTree = "rules/skills";
    private const string OldSkillsFile = "skills/skills.json";

    public static SkillFile ReadSkills(string contentRoot)
    {
        var findings = new List<SkillFinding>();
        var oldFile = File.Exists(Path.Combine(contentRoot, OldSkillsFile));
        if (oldFile)
        {
            findings.Add(new SkillFinding(ContentSeverity.Error, SkillFinding.OldSkillFile, OldSkillsFile, "", null, null,
                "is no longer read: each skill is a file of its own under rules/skills/ now " +
                "(docs/content-schema.md, Skills)"));
        }

        var found = ContentDiscovery.Find(contentRoot, SkillsTree);
        findings.AddRange(found.Failures.Select(failure => new SkillFinding(
            ContentSeverity.Error, SkillFinding.MalformedFile, failure.Path, "", null, null, failure.Reason)));
        if (!oldFile && found.Failures.Count == 0 && found.Files.Count == 0)
        {
            findings.Add(new SkillFinding(ContentSeverity.Warning, SkillFinding.LeftOut, SkillsTree, "", null, null,
                found.Found
                    ? "has no skill file, so the content defines no skill"
                    : "isn't there, so the content defines no skill"));
        }

        var entries = new List<(AbilityFileIdentity Identity, SkillMetadata? Definition)>();
        var claims = new List<AbilityFileIdentity>();
        foreach (var file in found.Files)
        {
            var read = SkillDocumentReader.Read(file.FullPath, file.Path);
            foreach (var problem in read.Problems)
            {
                var category = problem.Kind switch
                {
                    SkillDocumentProblemKind.File => SkillFinding.MalformedFile,
                    SkillDocumentProblemKind.Field => SkillFinding.MalformedSkill,
                    _ => SkillFinding.LeftOut
                };
                findings.Add(new SkillFinding(
                    problem.Kind == SkillDocumentProblemKind.LeftOut ? ContentSeverity.Warning : ContentSeverity.Error,
                    category, file.Path, problem.At, read.Claim?.Id, read.Claim?.Name, problem.Message));
            }
            if (read.Claim is { } claim)
            {
                claims.Add(claim);
                if (read.Kept)
                    entries.Add((claim, read.Definition));
            }
        }

        var conflicts = ConflictingAbilities(claims, "skill", (claim, path, field, message) =>
            findings.Add(new SkillFinding(ContentSeverity.Error,
                field == "id" ? SkillFinding.DuplicateId : SkillFinding.DuplicateSlug,
                claim.File, path, claim.Id, claim.Name, message)));
        entries.RemoveAll(entry => conflicts.Contains(entry.Identity.File));
        var skills = entries.Select(entry => entry.Definition).OfType<SkillMetadata>().ToDictionary(skill => skill.Id);
        var catalog = new AbilityCatalog<SkillId>(
            entries.Select(entry => entry.Identity.ToEntry(new SkillId(entry.Identity.Id!.Value))));
        return new SkillFile(skills, catalog, findings, found.Files.Count - entries.Count);
    }

    /// <summary>Compatibility helper for callers outside startup; startup and --validate consume ReadSkills directly.</summary>
    public static IReadOnlyDictionary<SkillId, SkillMetadata> LoadSkills(string contentRoot)
    {
        var file = ReadSkills(contentRoot);
        foreach (var finding in file.Findings)
        {
            Log.Log(finding.Severity == ContentSeverity.Error ? LogLevel.Error : LogLevel.Warning,
                "{Finding}", finding.Detail);
        }

        Log.LogInformation("Loaded {Count} skill definitions from {Path}", file.Skills.Count, SkillsTree);
        return file.Skills;
    }
}
