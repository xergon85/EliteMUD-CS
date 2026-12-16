using System.Collections.Immutable;
using System.Reflection;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EliteMud.Tests.Stats;

/// <summary>
/// Builds test-only C# with the stat generator, the way the game is built, but as an assembly of its own: nothing
/// in it reaches the game's catalog.
/// </summary>
internal sealed record StatCompilation(Compilation Output, ImmutableArray<Diagnostic> GeneratorDiagnostics)
{
    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Append(typeof(PlayerState).Assembly.Location)
        .Append(typeof(EffectiveStats).Assembly.Location)
        .DistinctBy(Path.GetFileName)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    /// <summary>Compiles the files, named by their keys, into an assembly called Fixture.</summary>
    public static StatCompilation Of(params (string File, string Source)[] files)
    {
        var options = new CSharpParseOptions(LanguageVersion.Preview);
        var compilation = CSharpCompilation.Create(
            "Fixture",
            files.Select(file => CSharpSyntaxTree.ParseText(
                file.Source, options, path: file.File)),
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        CSharpGeneratorDriver.Create([new StatGenerator().AsSourceGenerator()], parseOptions: options)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        return new StatCompilation(output, diagnostics);
    }

    /// <summary>The build's errors: the generator's and the compiler's.</summary>
    public IReadOnlyList<Diagnostic> Errors => GeneratorDiagnostics
        .Concat(Output.GetDiagnostics())
        .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
        .ToList();

    public Assembly Load()
    {
        using var image = new MemoryStream();
        var result = Output.Emit(image);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return Assembly.Load(image.ToArray());
    }

    /// <summary>The source of a file the generator wrote.</summary>
    public string Generated(string fileName) =>
        Output.SyntaxTrees.Single(tree => Path.GetFileName(tree.FilePath) == fileName).ToString();
}
