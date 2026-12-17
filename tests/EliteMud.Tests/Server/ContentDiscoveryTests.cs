using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;
using EliteMud.Server;

namespace EliteMud.Tests.Server;

/// <summary>
/// docs/intents/27-individual-spell-files.md, scenario 3: discovery finds the JSON files of the folder asked for, and
/// of the folders under it, in one order whatever order they were made in, and tells each place it couldn't look into.
/// It reads no file: two content types each bring their folder and their own reader.
/// </summary>
public sealed class ContentDiscoveryTests : IDisposable
{
    private readonly string _content = Directory.CreateTempSubdirectory("elitemud-discovery-").FullName;
    private string? _locked;

    public void Dispose()
    {
        if (_locked is not null && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Directory.Delete(_content, recursive: true);
    }

    /// <summary>
    /// Two content types with files of the same names, nested folders and files that aren't JSON beside them: each
    /// finds its own JSON files, by their paths from the content folder, in ordinal order, made in either order.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachTree_FindsItsOwnJsonFiles_InOneOrder(bool reversed)
    {
        string[] files =
        [
            "rules/spells/bless.json", "rules/spells/wards/bless.json", "rules/spells/wards/divine/favor.json",
            "rules/spells/wards-old/armor.json", "rules/spells/README.md", "rules/spells/bless.json.bak",
            "world/notes/bless.json", "world/notes/wards/bless.json", "world/notes/notes.txt", "rules/spellsextra/x.json"
        ];
        foreach (var file in reversed ? files.Reverse() : files)
        {
            Write(file, "{}");
        }

        var spells = ContentDiscovery.Find(_content, "rules/spells");
        var notes = ContentDiscovery.Find(_content, "world/notes");

        Assert.Equal(
            [
                "rules/spells/bless.json", "rules/spells/wards-old/armor.json", "rules/spells/wards/bless.json",
                "rules/spells/wards/divine/favor.json"
            ],
            spells.Files.Select(file => file.Path));
        Assert.Equal(["world/notes/bless.json", "world/notes/wards/bless.json"], notes.Files.Select(file => file.Path));
        Assert.All(spells.Files.Concat(notes.Files), file => Assert.Equal(
            Path.GetFullPath(Path.Combine(_content, file.Path)), Path.GetFullPath(file.FullPath)));
        Assert.True(spells.Found && notes.Found);
        Assert.Empty(spells.Failures.Concat(notes.Failures));
    }

    /// <summary>
    /// A name starting with a dot is skipped, file or folder, at every level and without a failure: copying content to
    /// another drive on macOS leaves an AppleDouble file such as ._bless.json beside each file, and no spell starts
    /// with a dot (the owner's decision).
    /// </summary>
    [Fact]
    public void HiddenFilesAndFolders_AreSkipped()
    {
        Write("rules/spells/bless.json", "{}");
        File.WriteAllBytes(Path.Combine(_content, "rules/spells/._bless.json"), "\u0000\u0005\u0016\u0007Mac OS X"u8.ToArray());
        Write("rules/spells/.hidden/x.json", "{}");
        Write("rules/spells/wards/.armor.json", "{}");

        var found = ContentDiscovery.Find(_content, "rules/spells");

        Assert.Equal(["rules/spells/bless.json"], found.Files.Select(file => file.Path));
        Assert.Empty(found.Failures);
    }

    /// <summary>
    /// What a file says is its reader's: one that isn't JSON, or can't be opened at all, is found like any other, and
    /// discovery tells nothing about it.
    /// </summary>
    [Fact]
    public void AFile_IsFound_WhateverItSays()
    {
        Write("rules/spells/broken.json", "{ \"id\": 3, ");
        File.WriteAllBytes(Path.Combine(_content, "rules/spells/binary.json"), [0xC3, 0x28, 0x00]);
        Write("rules/spells/locked.json", "{}");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Combine(_content, "rules/spells/locked.json"), UnixFileMode.None);
        }

        var found = ContentDiscovery.Find(_content, "rules/spells");

        Assert.Equal(
            ["rules/spells/binary.json", "rules/spells/broken.json", "rules/spells/locked.json"],
            found.Files.Select(file => file.Path));
        Assert.Empty(found.Failures);
    }

    /// <summary>
    /// A named pipe and a socket named .json beside a spell: neither is a file to read (reading a pipe waits for a
    /// writer), so each is told at its path without being opened, and the spell is found.
    /// </summary>
    [Fact]
    public void WhatIsntARegularFile_IsTold_WithoutBeingOpened()
    {
        Write("s/bless.json", "{}");
        if (!TryMakePipe(Path.Combine(_content, "s/pipe.json")))
        {
            return; // no named pipes here
        }

        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(Path.Combine(_content, "s/so.json")));

        var finding = Task.Run(() => ContentDiscovery.Find(_content, "s"));
        Assert.True(finding.Wait(TimeSpan.FromSeconds(30)), "discovery is still waiting on the pipe");

        Assert.Equal(["s/bless.json"], finding.Result.Files.Select(file => file.Path));
        Assert.Equal(
            [("s/pipe.json", "isn't a regular file"), ("s/so.json", "isn't a regular file")],
            finding.Result.Failures.Select(failure => (failure.Path, failure.Reason)));
    }

    /// <summary>
    /// An entry whose type can't be looked at (gone, or kept out, after its folder was listed) is told at its path and
    /// isn't taken for a file to read. The look is replaced here: such a moment can't be timed.
    /// </summary>
    [Fact]
    public void AFileThatCantBeLookedAt_IsTold_AndNotFound()
    {
        Write("rules/spells/bless.json", "{}");
        Write("rules/spells/armor.json", "{}");

        var found = ContentDiscovery.Find(_content, "rules/spells",
            fullPath => fullPath.EndsWith("bless.json", StringComparison.Ordinal) ? "can't be looked at: gone" : null);

        Assert.Equal(["rules/spells/armor.json"], found.Files.Select(file => file.Path));
        Assert.Equal([("rules/spells/bless.json", "can't be looked at: gone")],
            found.Failures.Select(failure => (failure.Path, failure.Reason)));
    }

    /// <summary>The real look, at a file that isn't there: it can't be looked at, with the system's reason.</summary>
    [Fact]
    public void TheLook_AtAFileThatIsntThere_SaysWhy()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Windows looks at no file's type
        }

        Assert.Equal("can't be looked at: No such file or directory",
            ContentDiscovery.WhyNotAFile(Path.Combine(_content, "gone.json")));
        Write("here.json", "{}");
        Assert.Null(ContentDiscovery.WhyNotAFile(Path.Combine(_content, "here.json")));
    }

    /// <summary>Makes a named pipe at <paramref name="path"/>; false where there is no mkfifo.</summary>
    internal static bool TryMakePipe(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            using var mkfifo = Process.Start(new ProcessStartInfo("mkfifo") { ArgumentList = { path } })!;
            mkfifo.WaitForExit();
            return mkfifo.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Opens the pipe for writing and closes it, so whatever waits to read it ends.</summary>
    internal static void ReleasePipe(string path)
    {
        using var writer = new FileStream(path, FileMode.Open, FileAccess.Write);
    }

    /// <summary>
    /// A second content type, with a reader of its own, through the same discovery: its folder, its files, and none of
    /// the spells' files of the same names.
    /// </summary>
    [Fact]
    public void ASecondContentType_BringsItsFolderAndReader()
    {
        Write("rules/spells/bless.json", """{"version": 1, "id": 3, "name": "bless"}""");
        Write("world/notes/bless.json", """{"title": "On blessings"}""");
        Write("world/notes/wards/bless.json", """{"title": "On wards"}""");

        Assert.Equal(
            [("world/notes/bless.json", "On blessings"), ("world/notes/wards/bless.json", "On wards")],
            NoteReader.Read(_content));
    }

    /// <summary>
    /// A folder that can't be listed is told at its path, and the folders beside it are still searched.
    /// </summary>
    [Fact]
    public void AFolderThatCantBeListed_IsTold_AndItsNeighboursAreFound()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return; // permissions don't keep root or Windows out
        }

        Write("rules/spells/locked/bless.json", "{}");
        Write("rules/spells/open/armor.json", "{}");
        Write("rules/spells/z.json", "{}");
        _locked = Path.Combine(_content, "rules/spells/locked");
        File.SetUnixFileMode(_locked, UnixFileMode.None);

        var found = ContentDiscovery.Find(_content, "rules/spells");

        Assert.Equal(["rules/spells/open/armor.json", "rules/spells/z.json"], found.Files.Select(file => file.Path));
        var failure = Assert.Single(found.Failures);
        Assert.Equal("rules/spells/locked", failure.Path);
        Assert.StartsWith("can't be listed: ", failure.Reason);
    }

    /// <summary>
    /// A link, to a folder above (a cycle), to a folder outside the tree, or to a file: not followed, each told at its
    /// path, and everything else found.
    /// </summary>
    [Fact]
    public void ALink_IsNotFollowed_AndIsTold()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // making links needs rights Windows doesn't give by default
        }

        Write("rules/spells/wards/bless.json", "{}");
        Write("world/notes/armor.json", "{}");
        Directory.CreateSymbolicLink(Path.Combine(_content, "rules/spells/wards/loop"), Path.Combine(_content, "rules/spells"));
        Directory.CreateSymbolicLink(Path.Combine(_content, "rules/spells/notes"), Path.Combine(_content, "world/notes"));
        File.CreateSymbolicLink(Path.Combine(_content, "rules/spells/armor.json"), Path.Combine(_content, "world/notes/armor.json"));
        File.CreateSymbolicLink(Path.Combine(_content, "rules/spells/readme.txt"), Path.Combine(_content, "world/notes/armor.json"));

        var found = ContentDiscovery.Find(_content, "rules/spells");

        Assert.Equal(["rules/spells/wards/bless.json"], found.Files.Select(file => file.Path));
        Assert.Equal(
            [
                ("rules/spells/armor.json", "is a link, which isn't followed"),
                ("rules/spells/notes", "is a link, which isn't followed"),
                ("rules/spells/wards/loop", "is a link, which isn't followed")
            ],
            found.Failures.Select(failure => (failure.Path, failure.Reason)));
    }

    /// <summary>
    /// The tree itself, or a folder on the way to it, as a link to somewhere else: not followed, told at the link, and
    /// nothing found.
    /// </summary>
    [Theory]
    [InlineData("rules")]
    [InlineData("rules/spells")]
    public void ALinkOnTheWayToTheTree_IsNotFollowed(string linked)
    {
        if (OperatingSystem.IsWindows())
        {
            return; // making links needs rights Windows doesn't give by default
        }

        Write("elsewhere/spells/bless.json", "{}");
        if (linked != "rules")
        {
            Directory.CreateDirectory(Path.Combine(_content, "rules"));
        }

        Directory.CreateSymbolicLink(Path.Combine(_content, linked),
            Path.Combine(_content, linked == "rules" ? "elsewhere" : "elsewhere/spells"));

        var found = ContentDiscovery.Find(_content, "rules/spells");

        Assert.Equal((false, 0), (found.Found, found.Files.Count));
        Assert.Equal((linked, "is a link, which isn't followed"), Assert.Single(found.Failures) is var failure
            ? (failure.Path, failure.Reason)
            : default);
    }

    /// <summary>A folder on the way to the tree that can't be listed: told there, not taken for a tree that isn't there.</summary>
    [Fact]
    public void AFolderOnTheWayThatCantBeListed_IsTold()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return; // permissions don't keep root or Windows out
        }

        Write("rules/spells/bless.json", "{}");
        _locked = Path.Combine(_content, "rules");
        File.SetUnixFileMode(_locked, UnixFileMode.None);

        var found = ContentDiscovery.Find(_content, "rules/spells");

        Assert.Equal((false, 0), (found.Found, found.Files.Count));
        var failure = Assert.Single(found.Failures);
        Assert.Equal("rules", failure.Path);
        Assert.StartsWith("can't be listed: ", failure.Reason);
    }

    /// <summary>No folder: not found, nothing in it, and no failure; a file in its place is told.</summary>
    [Fact]
    public void AMissingTree_IsNotFound()
    {
        var missing = ContentDiscovery.Find(_content, "rules/spells");
        Write("rules/spells", "{}");
        var file = ContentDiscovery.Find(_content, "rules/spells");

        Assert.Equal((false, 0, 0), (missing.Found, missing.Files.Count, missing.Failures.Count));
        Assert.Equal((false, 0), (file.Found, file.Files.Count));
        Assert.Equal(("rules/spells", "is a file, not a folder"), Assert.Single(file.Failures) is var failure
            ? (failure.Path, failure.Reason)
            : default);
    }

    /// <summary>Discovery stays inside the content folder: the caller names a folder in it.</summary>
    [Theory]
    [InlineData("../elsewhere")]
    [InlineData("rules/../../elsewhere")]
    [InlineData("/etc")]
    public void ATreeOutsideTheContent_IsRefused(string tree)
    {
        Assert.Throws<ArgumentException>(() => ContentDiscovery.Find(_content, tree));
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(_content, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    /// <summary>A test content type: notes, each a title, under world/notes.</summary>
    private static class NoteReader
    {
        public static IReadOnlyList<(string Path, string Title)> Read(string contentRoot) =>
            ContentDiscovery.Find(contentRoot, "world/notes").Files
                .Select(file => (file.Path, JsonDocument.Parse(File.ReadAllText(file.FullPath))
                    .RootElement.GetProperty("title").GetString()!))
                .ToList();
    }
}
