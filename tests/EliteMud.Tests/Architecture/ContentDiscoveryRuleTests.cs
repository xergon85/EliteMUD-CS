using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Spells;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Type = System.Type;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// Discovery finds a content type's files and nothing more (docs/intents/27-individual-spell-files.md): it knows no
/// spell, no game or application type, and no JSON, so the next content type brings its folder and its reader and
/// discovery stays as it is.
/// </summary>
public sealed class ContentDiscoveryRuleTests
{
    private static readonly Type[] Discovery =
        [typeof(ContentDiscovery), typeof(ContentFile), typeof(DiscoveryFailure), typeof(DiscoveredFiles)];

    private static readonly ArchUnitNET.Domain.Architecture Loaded = new ArchLoader().LoadAssemblies(
        typeof(ContentDiscovery).Assembly, typeof(SpellMetadata).Assembly, typeof(SpellRegistry).Assembly,
        typeof(System.Text.Json.JsonDocument).Assembly).Build();

    [Fact]
    public void Discovery_KnowsNoSpell_NoGame_AndNoJson()
    {
        var parsingOrGame = Types().That()
            .ResideInNamespaceMatching(@"^(System\.Text\.Json|EliteMud\.Game|EliteMud\.Application)(\.|$)")
            .Or().HaveNameContaining("Spell")
            .Or().Are(typeof(ContentLoader));

        IArchRule rule = Types().That().Are(Discovery).Should().NotDependOnAny(parsingOrGame)
            .Because("which files there are is the same for every content type; what they say is their reader's");
        IArchRule reader = Types().That().Are(typeof(ContentLoader)).Should().NotDependOnAny(parsingOrGame);

        Assert.False(reader.HasNoViolations(Loaded)); // the rule can see a reader's dependencies
        rule.Check(Loaded);
    }

    /// <summary>Nor does it name one: no text in it says spell, as a folder, a field or a message.</summary>
    [Fact]
    public void Discovery_NamesNoSpell()
    {
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(
            Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Server", "ContentDiscovery.cs"))).GetRoot();

        Assert.DoesNotContain(root.DescendantNodes().OfType<LiteralExpressionSyntax>(), literal =>
            literal.IsKind(SyntaxKind.StringLiteralExpression)
            && literal.Token.ValueText.Contains("spell", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(root.DescendantNodes().OfType<InterpolatedStringTextSyntax>(), text =>
            text.TextToken.ValueText.Contains("spell", StringComparison.OrdinalIgnoreCase));
    }
}
