using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Spells;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Skills;
using EliteMud.Tests.Server;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Type = System.Type;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// Discovery finds a content type's files and nothing more: it knows no game or application type and no JSON, so a
/// content type brings its folder and reader without adding policy to discovery.
/// </summary>
public sealed class ContentDiscoveryRuleTests
{
    private static readonly Type[] Discovery =
        [typeof(ContentDiscovery), typeof(ContentFile), typeof(DiscoveryFailure), typeof(DiscoveredFiles)];

    private static readonly ArchUnitNET.Domain.Architecture Loaded = new ArchLoader().LoadAssemblies(
        typeof(ContentDiscovery).Assembly, typeof(SpellMetadata).Assembly, typeof(SpellRegistry).Assembly,
        typeof(System.Text.Json.JsonDocument).Assembly).Build();

    [Fact]
    public void Discovery_KnowsNoContentType_NoGame_AndNoJson()
    {
        var parsingOrGame = Types().That()
            .ResideInNamespaceMatching(@"^(System\.Text\.Json|EliteMud\.Game|EliteMud\.Application)(\.|$)")
            .Or().HaveNameContaining("Spell")
            .Or().HaveNameContaining("Skill")
            .Or().HaveNameContaining("ClassFamily")
            .Or().HaveNameContaining("ClassDefinition")
            .Or().Are(typeof(ContentLoader));

        IArchRule rule = Types().That().Are(Discovery).Should().NotDependOnAny(parsingOrGame)
            .Because("which files there are is the same for every content type; what they say is their reader's");
        IArchRule reader = Types().That().Are(typeof(ContentLoader)).Should().NotDependOnAny(parsingOrGame);

        Assert.False(reader.HasNoViolations(Loaded)); // the rule can see a reader's dependencies
        rule.Check(Loaded);
    }

    /// <summary>Nor does it name one: no text in it says spell or skill, as a folder, field or message.</summary>
    [Fact]
    public void Discovery_NamesNoContentType()
    {
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(
            Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Server", "ContentDiscovery.cs"))).GetRoot();

        var strings = root.DescendantNodes().OfType<LiteralExpressionSyntax>().Where(literal =>
            literal.IsKind(SyntaxKind.StringLiteralExpression)
            ).Select(literal => literal.Token.ValueText)
            .Concat(root.DescendantNodes().OfType<InterpolatedStringTextSyntax>().Select(text => text.TextToken.ValueText));
        Assert.DoesNotContain(strings, value => value.Contains("spell", StringComparison.OrdinalIgnoreCase)
                                                || value.Contains("skill", StringComparison.OrdinalIgnoreCase)
                                                || value.Contains("class", StringComparison.OrdinalIgnoreCase)
                                                || value.Contains("famil", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ClassesBindATypedFamilyWithoutAServerDependencyInGameOrLegacy()
    {
        Assert.Equal(typeof(ClassFamilyDefinition), typeof(ClassDefinition).GetProperty(nameof(ClassDefinition.Family))!.PropertyType);
        Assert.DoesNotContain(typeof(ClassDefinition).Assembly.GetReferencedAssemblies(), reference => reference.Name == "EliteMud.Server");
        Assert.DoesNotContain(typeof(EliteMud.Legacy.Import.LegacyRulesImporter).Assembly.GetReferencedAssemblies(),
            reference => reference.Name == "EliteMud.Server");
    }

    [Fact]
    public void TheRealSkillTree_IsTheSecondReaderOfContentDiscovery()
    {
        var root = Path.Combine(RealWorld.RepositoryRoot, "content");
        var skills = SkillTree.Shipped(root);
        var found = ContentDiscovery.Find(root, SkillTree.Root);

        Assert.Equal(88, skills.Skills.Count);
        Assert.Equal(skills.Skills.Keys.Select(path => $"rules/skills/{path}"), found.Files.Select(file => file.Path));
        Assert.Empty(found.Failures);
    }
}
