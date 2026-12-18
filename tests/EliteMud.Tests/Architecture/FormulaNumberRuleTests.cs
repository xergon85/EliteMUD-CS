using EliteMud.Scripting;
using EliteMud.Tests.Server;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// docs/intents/30-numeric-range-validation.md: the evaluator owns whether a formula's number is a whole number the game
/// can count. Outside Scripting the game takes a formula's number only through <see cref="FormulaEvaluator.EvaluateInt(string, object, string?, Randomness)"/>
/// or <see cref="FormulaEvaluator.EvaluateInt(FormulaSlot, object)"/>, which check it, never the raw number to make whole
/// itself; so the next formula that comes to a whole number needs no check of its own.
/// </summary>
public sealed class FormulaNumberRuleTests
{
    private static readonly string Source = Path.Combine(RealWorld.RepositoryRoot, "src");

    /// <summary>The game's assemblies and what they use, as built beside the tests, for the compiler to read the source with.</summary>
    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Concat(Directory.GetFiles(AppContext.BaseDirectory, "*.dll"))
        .DistinctBy(Path.GetFileName)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    [Fact]
    public void OutsideScripting_NothingTakesAFormulasRawNumber()
    {
        var projects = Directory.GetDirectories(Source).Select(Path.GetFileName).ToList();
        Assert.Contains("EliteMud.Application", projects);

        var calls = projects.Where(project => project != "EliteMud.Scripting")
            .SelectMany(project => RawNumberCalls(project!, Files(project!)));

        Assert.Empty(calls);
    }

    /// <summary>The rule finds a call however it is written, and Scripting's own, which make the number whole.</summary>
    [Fact]
    public void TheRule_FindsTheCalls()
    {
        Assert.NotEmpty(RawNumberCalls("EliteMud.Scripting", Files("EliteMud.Scripting")));
        Assert.Equal(2, RawNumberCalls("Fixture", [CSharpSyntaxTree.ParseText("""
            using EliteMud.Scripting;
            public static class Fixture
            {
                public static int Whole(FormulaEvaluator formulas) =>
                    (int)formulas.EvaluateNumber("return 1", new { });

                public static int Later(FormulaEvaluator formulas)
                {
                    System.Func<string, object, string?, Randomness, double> evaluate = formulas.EvaluateNumber;
                    return formulas.EvaluateInt("return 1", new { });
                }
            }
            """)]).Count);
    }

    /// <summary>Where the project's code names <see cref="FormulaEvaluator.EvaluateNumber"/>, called or not.</summary>
    private static List<string> RawNumberCalls(string project, IEnumerable<SyntaxTree> files)
    {
        var compilation = CSharpCompilation.Create(project + ".Rule", files, References.Where(reference =>
                Path.GetFileNameWithoutExtension(reference.Display) != project),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var raw = typeof(FormulaEvaluator).GetMethod(nameof(FormulaEvaluator.EvaluateNumber))!.Name;
        return compilation.SyntaxTrees.SelectMany(tree =>
        {
            var model = compilation.GetSemanticModel(tree);
            return tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>()
                .Where(name => name.Identifier.ValueText == raw)
                .Where(name => model.GetSymbolInfo(name) is var info
                               && (info.Symbol is { } symbol ? [symbol] : info.CandidateSymbols)
                               .Any(symbol => symbol.ContainingType?.Name == nameof(FormulaEvaluator)))
                .Select(name => $"{tree.FilePath}:{name.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
        }).ToList();
    }

    private static IEnumerable<SyntaxTree> Files(string project)
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory.GetFiles(Path.Combine(Source, project), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{separator}obj{separator}") && !file.Contains($"{separator}bin{separator}"))
            .Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file),
                new CSharpParseOptions(LanguageVersion.Preview), file));
    }
}
