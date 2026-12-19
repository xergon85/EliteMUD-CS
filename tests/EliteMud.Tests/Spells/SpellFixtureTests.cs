using EliteMud.Tests.Scripting;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Spells;

/// <summary>
/// The helpers spell tests build their content with: they never write into the content they copy, and they choose the
/// spell files as the game does. Each test works on a throwaway copy of the repository, never the repository itself.
/// </summary>
public sealed class SpellFixtureTests : IDisposable
{
    private readonly string _repository = Directory.CreateTempSubdirectory("elitemud-fixture-").FullName;

    public void Dispose() => Directory.Delete(_repository, recursive: true);

    /// <summary>
    /// A copy given the old file of every spell writes it in the copy: a spells folder in the content copied from, as
    /// in a checkout from before the split, keeps its own file.
    /// </summary>
    [Fact]
    public void AnOldFileInTheCopy_LeavesTheRealOneAlone()
    {
        var real = Path.Combine(Directory.CreateDirectory(Path.Combine(_repository, "content", "spells")).FullName,
            "spells.json");
        File.WriteAllText(real, "the real bundle");
        Directory.CreateDirectory(Path.Combine(_repository, "content", "classes"));
        using var content = new SpellContent(_repository);

        var copy = content.Folder(new SpellTree(), zones: false, bundle: "the test's bundle");

        Assert.Equal("the real bundle", File.ReadAllText(real));
        Assert.Equal("the test's bundle", File.ReadAllText(Path.Combine(copy, "spells", "spells.json")));
        Assert.False(Directory.Exists(Path.Combine(copy, "classes")));
    }

    /// <summary>
    /// The same with the content's folders named Spells and Rules: on a file system that doesn't tell case apart they
    /// are spells and rules, so neither is linked, and the real files keep what they say; where case counts, they
    /// aren't linked either.
    /// </summary>
    [Fact]
    public void FoldersNamedInAnotherCase_AreNotLinkedEither()
    {
        var real = Path.Combine(_repository, "content");
        var bundle = Path.Combine(Directory.CreateDirectory(Path.Combine(real, "Spells")).FullName, "spells.json");
        File.WriteAllText(bundle, "the real bundle");
        var armor = Path.Combine(Directory.CreateDirectory(Path.Combine(real, "Rules", "spells")).FullName, "armor.json");
        File.WriteAllText(armor, "the real armor");
        using var content = new SpellContent(_repository);
        var spells = new SpellTree();
        spells.Text("armor.json", "the test's armor");

        var copy = content.Folder(spells, zones: false, bundle: "the test's bundle");

        Assert.Equal("the real bundle", File.ReadAllText(bundle));
        Assert.Equal("the real armor", File.ReadAllText(armor));
        Assert.All(new[] { "Spells", "Rules" }, folder => Assert.Null(new DirectoryInfo(Path.Combine(copy, folder)).LinkTarget));
    }

    /// <summary>
    /// A hidden file and folder beside the spells, as macOS leaves them (._bless.json): the tests' own readers of the
    /// content skip them as the game does, so they see the shipped spells.
    /// </summary>
    [Fact]
    public void HiddenFilesBesideTheSpells_AreSkippedByTheTestReaders()
    {
        var content = Path.Combine(_repository, "content");
        var shipped = SpellTree.Shipped();
        shipped.WriteTo(content);
        var spells = Path.Combine(content, "rules", "spells");
        File.WriteAllBytes(Path.Combine(spells, "._bless.json"), "\u0000\u0005\u0016\u0007Mac OS X"u8.ToArray());
        Directory.CreateDirectory(Path.Combine(spells, ".hidden"));
        File.WriteAllText(Path.Combine(spells, ".hidden", "x.json"), "not json");

        Assert.Equal(shipped.Spells.Keys, SpellTree.Shipped(content).Spells.Keys);
        Assert.Equal(Enumerable.Range(1, 111),
            FormulaCheckerTests.ContentSpells(content).Select(spell => spell.GetProperty("id").GetInt32()).Order());
    }
}
