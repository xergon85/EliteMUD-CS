using EliteMud.IO;

namespace EliteMud.Legacy.Import;

public sealed partial class LegacyRulesImporter
{
    internal static string CheckStaging(string contentPath)
    {
        var requested = Path.TrimEndingDirectorySeparator(Path.GetFullPath(contentPath));
        var stage = RulesImportPath.Normalize(requested);
        try
        {
            if (!RulesImportPath.InspectDirectory(stage))
                return stage;
            foreach (var entry in new DirectoryInfo(stage).EnumerateFileSystemInfos())
            {
                if (entry is not DirectoryInfo || entry.Name != "meta" || entry.LinkTarget is not null)
                    throw new IOException($"contains '{entry.Name}'");

                foreach (var metadata in ((DirectoryInfo)entry).EnumerateFileSystemInfos())
                {
                    if (metadata is not FileInfo || metadata.Name != "legacy-import.json" || metadata.LinkTarget is not null)
                        throw new IOException($"contains 'meta/{metadata.Name}'");
                    if (RegularFile.Problem(metadata.FullName) is { } problem)
                        throw new IOException($"'meta/{metadata.Name}' {problem}");
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Cannot stage rules in '{requested}': {error.Message}. Use a fresh folder outside game content.", error);
        }

        return stage;
    }

    internal static FileStream CreateStageOutput(string stage, string folder, string filename)
    {
        CreateStageFolder(stage, folder);
        var path = Path.Combine(stage, folder, filename);
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write);
    }

    private static void CreateStageFolder(string stage, string folder)
    {
        RulesImportPath.InspectDirectory(stage);
        Directory.CreateDirectory(stage);
        var current = stage;
        foreach (var part in folder.Split('/'))
        {
            current = Path.Combine(current, part);
            RulesImportPath.RejectLink(current);
            Directory.CreateDirectory(current);
        }
    }
}
