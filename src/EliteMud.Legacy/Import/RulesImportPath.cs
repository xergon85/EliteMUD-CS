namespace EliteMud.Legacy.Import;

internal static class RulesImportPath
{
    public static string Normalize(string path)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (OperatingSystem.IsMacOS())
        {
            // macOS exposes its standard temp directories through these two system links.
            foreach (var alias in new[] { "/tmp", "/var" })
            {
                var target = $"/private{alias}";
                if ((fullPath == alias || fullPath.StartsWith($"{alias}/", StringComparison.Ordinal)) &&
                    new DirectoryInfo(alias).ResolveLinkTarget(returnFinalTarget: false)?.FullName == target)
                    return $"/private{fullPath}";
            }
        }
        return fullPath;
    }

    /// <summary>Inspect all path components in order, rejecting a link before inspecting its descendants.</summary>
    public static bool InspectDirectory(string path)
    {
        var ancestors = new Stack<string>();
        for (string? directory = path; directory is not null; directory = Path.GetDirectoryName(directory))
            ancestors.Push(directory);

        foreach (var directory in ancestors)
        {
            RejectLink(directory);
            try
            {
                if ((File.GetAttributes(directory) & FileAttributes.Directory) == 0)
                    throw new IOException($"'{directory}' is a file, not a folder");
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                return false;
            }
        }
        return true;
    }

    public static void RejectLink(string path)
    {
        if (new DirectoryInfo(path).LinkTarget is not null)
            throw new IOException($"'{path}' is a link");
    }
}
