using EliteMud.Game;
using EliteMud.IO;
using EliteMud.Legacy.Import;
using static EliteMud.IO.AbilityDocumentIdentity;

namespace EliteMud.Cli;

/// <summary>Reads the canonical skill identities needed by rules export, independently of server mechanics.</summary>
internal static class RulesImportSkillCatalog
{
    public static AbilityCatalog<SkillId> Read(string contentRoot)
    {
        var skills = new DirectoryInfo(Path.Combine(RulesImportPath.Normalize(contentRoot), "rules", "skills"));
        if (!RulesImportPath.InspectDirectory(skills.FullName))
            throw new DirectoryNotFoundException($"Skill catalog '{skills.FullName}' does not exist");

        var entries = new List<AbilityIdentity<SkillId>>();
        var claims = new List<AbilityFileIdentity>();
        var errors = new List<string>();
        var pending = new Stack<DirectoryInfo>();
        pending.Push(skills);
        while (pending.TryPop(out var folder))
        {
            foreach (var item in folder.EnumerateFileSystemInfos().OrderBy(item => item.Name, StringComparer.Ordinal))
            {
                if (item.Name.StartsWith('.') || item is not DirectoryInfo && !item.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (item.LinkTarget is not null)
                    throw new InvalidDataException($"Skill catalog entry '{item.FullName}' is a link");
                if (item is DirectoryInfo subdirectory)
                {
                    pending.Push(subdirectory);
                    continue;
                }

                if (RegularFile.Problem(item.FullName) is { } fileProblem)
                {
                    errors.Add($"Skill catalog entry '{item.FullName}' {fileProblem}");
                    continue;
                }

                var read = SkillDocumentReader.Read(item.FullName, item.FullName);
                foreach (var problem in read.Problems.Where(problem => problem.Kind != SkillDocumentProblemKind.LeftOut))
                    errors.Add($"{item.FullName}: {problem.At} {problem.Message}");
                if (read.Claim is { } claim)
                {
                    claims.Add(claim);
                    if (read.Kept)
                        entries.Add(claim.ToEntry(new SkillId(claim.Id!.Value)));
                }
            }
        }
        ConflictingAbilities(claims, "skill", (claim, path, field, message) =>
        {
            var identity = field == "id" ? $"ID {claim.Id}" : $"slug '{claim.Slug}'";
            errors.Add($"Ambiguous skill {identity} at {claim.File}: {path} {message}");
        });
        if (errors.Count != 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));
        if (entries.Count == 0)
            throw new InvalidDataException($"Skill catalog '{skills.FullName}' has no skill definitions");
        return new AbilityCatalog<SkillId>(entries);
    }
}
