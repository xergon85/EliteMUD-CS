using System.Runtime.InteropServices;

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
    // Every entry, so that a name starting with a dot is skipped by that rule alone, whatever its attributes say
    private static readonly EnumerationOptions Entries = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>
    /// The JSON files under <paramref name="tree"/>. A link, to a folder or a file, isn't followed, so nothing outside
    /// the tree is read and no folder is searched twice: it is told instead, as is a folder that can't be listed, and
    /// a JSON name that isn't a regular file (a named pipe, a socket, a device), which reading could wait on forever.
    /// A file or folder whose name starts with a dot is skipped without a word: macOS leaves an AppleDouble file such
    /// as ._bless.json beside each file copied to another drive or unpacked, and no content file starts with a dot.
    /// </summary>
    /// <param name="tree">A folder in the content folder, such as "rules/spells"</param>
    /// <exception cref="ArgumentException">If the tree isn't inside the content folder</exception>
    public static DiscoveredFiles Find(string contentRoot, string tree) => Find(contentRoot, tree, WhyNotAFile);

    /// <param name="whyNotAFile">Why an entry isn't a file to read, from its full path, or null if it is</param>
    internal static DiscoveredFiles Find(string contentRoot, string tree, Func<string, string?> whyNotAFile)
    {
        if (Path.IsPathRooted(tree) || tree.Split('/', '\\').Contains(".."))
        {
            throw new ArgumentException($"'{tree}' isn't a folder inside the content folder", nameof(tree));
        }

        if (Top(contentRoot, tree, out var top) is { } refused)
        {
            return new DiscoveredFiles(false, [], refused.Reason is null ? [] : [new DiscoveryFailure(refused.Path, refused.Reason)]);
        }

        var files = new List<ContentFile>();
        var failures = new List<DiscoveryFailure>();
        var folders = new Stack<(DirectoryInfo Folder, string Path)>([(top!, tree)]);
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
                if (entry.Name.StartsWith('.') || (!folder && !IsJson(entry.Name)))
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
                else if (whyNotAFile(entry.FullName) is { } why)
                {
                    failures.Add(new DiscoveryFailure(path, why));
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

    /// <summary>
    /// The tree's folder, found one part of its path at a time from the content folder, so that a link on the way, or a
    /// folder that can't be listed, is told rather than followed or taken for one that isn't there.
    /// </summary>
    /// <returns>Null if found; else where and why not, with no reason if it simply isn't there</returns>
    private static (string Path, string? Reason)? Top(string contentRoot, string tree, out DirectoryInfo? top)
    {
        top = new DirectoryInfo(contentRoot);
        var path = "";
        foreach (var part in tree.Split('/', '\\', StringSplitOptions.RemoveEmptyEntries))
        {
            FileSystemInfo? entry;
            try
            {
                entry = top.EnumerateFileSystemInfos(part, Entries).FirstOrDefault(found => found.Name == part);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return (path.Length == 0 ? tree : path, $"can't be listed: {error.Message}");
            }

            path = path.Length == 0 ? part : $"{path}/{part}";
            switch (entry)
            {
                case null:
                    return (path, null);
                case { LinkTarget: not null }:
                    return (path, "is a link, which isn't followed");
                case DirectoryInfo folder:
                    top = folder;
                    break;
                default:
                    return (path, "is a file, not a folder");
            }
        }

        return null;
    }

    private static bool IsJson(string name) => name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Why the entry isn't a file to read, told from its type without opening it (opening a named pipe waits for a
    /// writer), or null if it is a regular file. .NET doesn't give a file's type, so this calls lstat through the
    /// runtime's own native library, SystemNative_LStat in libSystem.Native, which gives the mode in the same values on
    /// every Unix (docs/architecture.md, Content folders). One whose type can't be looked at isn't taken for a file.
    /// Should a .NET drop or rename that entry point, every file is told as one that can't be looked at, rather than
    /// the game crashing or reading blind. Windows has no such files in a folder.
    /// </summary>
    internal static string? WhyNotAFile(string fullPath)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        int result;
        NativeFile.Status status;
        try
        {
            result = NativeFile.LStat(fullPath, out status);
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException)
        {
            return $"can't be looked at: {missing.Message}";
        }

        return result != 0 ? $"can't be looked at: {Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError())}"
            : (status.Mode & NativeFile.TypeMask) == NativeFile.Regular ? null
            : "isn't a regular file";
    }

    private static class NativeFile
    {
        public const int TypeMask = 0xF000;
        public const int Regular = 0x8000;

        /// <summary>
        /// The start of the runtime's FileStatus: its flags, then the mode, the same since .NET Core 1; the size is
        /// room for the rest, which isn't read.
        /// </summary>
        [StructLayout(LayoutKind.Explicit, Size = 512)]
        public struct Status
        {
            [FieldOffset(4)] public int Mode;
        }

        [DllImport("libSystem.Native", EntryPoint = "SystemNative_LStat", CharSet = CharSet.Ansi, BestFitMapping = false,
            SetLastError = true)]
        public static extern int LStat(string path, out Status status);
    }
}
