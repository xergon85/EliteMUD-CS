namespace EliteMud.Server;

/// <summary>A file found under a content type's folder.</summary>
/// <param name="Path">From the content folder, with forward slashes: "rules/spells/wards/bless.json"</param>
/// <param name="FullPath">Where it is on disk, to read it</param>
internal sealed record ContentFile(string Path, string FullPath);

/// <summary>A place under a content type's folder that wasn't looked into, and why.</summary>
/// <param name="Path">From the content folder, with forward slashes</param>
internal sealed record DiscoveryFailure(string Path, string Reason);

/// <param name="Found">Whether the folder asked for is there</param>
/// <param name="Files">Every JSON file in it and in the folders under it, in ordinal order of <see cref="ContentFile.Path"/></param>
/// <param name="Failures">Every place in it that couldn't be looked into, in ordinal order of path</param>
internal sealed record DiscoveredFiles(bool Found, IReadOnlyList<ContentFile> Files, IReadOnlyList<DiscoveryFailure> Failures);

/// <summary>
/// Finds the JSON files of one content type: in the folder its reader names, such as rules/spells, and every folder
/// under it. Which files there are, in what order, and which places couldn't be looked into: what the files say is
/// their reader's to tell.
/// </summary>
internal static class ContentDiscovery
{
    // Hidden files and folders too: one a builder can't see in a listing is still content
    private static readonly EnumerationOptions Entries = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>
    /// The JSON files under <paramref name="tree"/>. A link, to a folder or a file, isn't followed, so nothing outside
    /// the tree is read and no folder is searched twice: it is told instead, as is a folder that can't be listed.
    /// </summary>
    /// <param name="tree">A folder in the content folder, such as "rules/spells"</param>
    /// <exception cref="ArgumentException">If the tree isn't inside the content folder</exception>
    public static DiscoveredFiles Find(string contentRoot, string tree)
    {
        if (Path.IsPathRooted(tree) || tree.Split('/', '\\').Contains(".."))
        {
            throw new ArgumentException($"'{tree}' isn't a folder inside the content folder", nameof(tree));
        }

        var top = Path.Combine(contentRoot, tree);
        if (!Directory.Exists(top))
        {
            return new DiscoveredFiles(false, [],
                File.Exists(top) ? [new DiscoveryFailure(tree, "is a file, not a folder")] : []);
        }

        var files = new List<ContentFile>();
        var failures = new List<DiscoveryFailure>();
        var folders = new Stack<(DirectoryInfo Folder, string Path)>([(new DirectoryInfo(top), tree)]);
        while (folders.TryPop(out var next))
        {
            List<FileSystemInfo> entries;
            try
            {
                entries = next.Folder.EnumerateFileSystemInfos("*", Entries).ToList();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                failures.Add(new DiscoveryFailure(next.Path, $"can't be listed: {error.Message}"));
                continue;
            }

            foreach (var entry in entries)
            {
                var path = $"{next.Path}/{entry.Name}";
                var folder = entry is DirectoryInfo;
                if (!folder && !IsJson(entry.Name))
                {
                    continue;
                }

                if (entry.LinkTarget is not null)
                {
                    failures.Add(new DiscoveryFailure(path, "is a link, which isn't followed"));
                }
                else if (entry is DirectoryInfo inside)
                {
                    folders.Push((inside, path));
                }
                else
                {
                    files.Add(new ContentFile(path, entry.FullName));
                }
            }
        }

        return new DiscoveredFiles(true,
            files.OrderBy(file => file.Path, StringComparer.Ordinal).ToList(),
            failures.OrderBy(failure => failure.Path, StringComparer.Ordinal).ToList());
    }

    private static bool IsJson(string name) => name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
}
