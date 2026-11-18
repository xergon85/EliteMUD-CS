using EliteMud.Data;

namespace EliteMud.Tests.Api;

/// <summary>
/// The game server and the API find the same <c>elitemud.db</c>: the one next to the nearest <c>content/</c> folder.
/// </summary>
public sealed class GameFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("elitemud-gamefolder-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Find_FromASubfolder_ReturnsTheFolderWithContent()
    {
        Directory.CreateDirectory(Path.Combine(_root, "content"));
        var start = Directory.CreateDirectory(Path.Combine(_root, "src", "EliteMud.Api")).FullName;

        Assert.Equal(_root, GameFolder.Find(start));
        Assert.Equal(Path.Combine(_root, "elitemud.db"), GameFolder.DatabasePath(start));
    }

    [Fact]
    public void Find_WithNoContentAbove_ReturnsTheStartFolder()
    {
        var start = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;

        Assert.Equal(start, GameFolder.Find(start));
    }
}
