namespace EliteMud.Legacy.Import;

public sealed partial class LegacyRulesImporter
{
    internal static string CheckStaging(string contentPath)
    {
        var stage = Path.TrimEndingDirectorySeparator(Path.GetFullPath(contentPath));
        try
        {
            RejectLinkedDirectory(stage);
            if (!CanInspectStage(stage))
                return stage;
            foreach (var entry in new DirectoryInfo(stage).EnumerateFileSystemInfos())
            {
                if (entry is not DirectoryInfo || entry.Name != "meta" || entry.LinkTarget is not null)
                    throw new IOException($"contains '{entry.Name}'");

                foreach (var metadata in ((DirectoryInfo)entry).EnumerateFileSystemInfos())
                {
                    if (metadata is not FileInfo || metadata.Name != "legacy-import.json" || metadata.LinkTarget is not null)
                        throw new IOException($"contains 'meta/{metadata.Name}'");
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Cannot stage rules in '{stage}': {error.Message}. Use a fresh folder outside game content.", error);
        }

        return stage;
    }

    private static bool CanInspectStage(string stage)
    {
        var present = true;
        for (var directory = stage; directory is not null; directory = Path.GetDirectoryName(directory))
        {
            try
            {
                if ((File.GetAttributes(directory) & FileAttributes.Directory) == 0)
                    throw new IOException($"'{directory}' is a file, not a folder");
                return present;
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                present = false;
                RejectLinkedDirectory(directory);
            }
        }
        throw new IOException("no enclosing directory could be inspected");
    }

    private static void RejectLinkedDirectory(string path)
    {
        if (new DirectoryInfo(path).LinkTarget is not null)
            throw new IOException($"'{path}' is a link");
    }

    internal static FileStream CreateStageOutput(string stage, string folder, string filename)
    {
        CreateStageFolder(stage, folder);
        var path = Path.Combine(stage, folder, filename);
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write);
    }

    private static void CreateStageFolder(string stage, string folder)
    {
        RejectLinkedDirectory(stage);
        Directory.CreateDirectory(stage);
        var current = stage;
        foreach (var part in folder.Split('/'))
        {
            current = Path.Combine(current, part);
            RejectLinkedDirectory(current);
            Directory.CreateDirectory(current);
        }
    }
}
