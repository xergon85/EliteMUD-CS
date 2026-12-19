using EliteMud.Application.Spells;
using EliteMud.Game;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// A spell is its file (docs/intents/28-content-driven-damage.md): no class is written for one, and what reads, binds
/// and casts them names none, so the next one needs no change to them.
/// </summary>
public sealed class SpellRuleTests
{
    private static readonly string Source = Path.Combine(RealWorld.RepositoryRoot, "src");
    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Concat(Directory.GetFiles(AppContext.BaseDirectory, "*.dll"))
        .DistinctBy(Path.GetFileName)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    [Fact]
    public void NoSpell_IsWrittenInCode()
    {
        var spells = typeof(ISpellHandler).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(ISpellHandler).IsAssignableFrom(type));

        Assert.Equal([typeof(EffectSpell)], spells);
    }

    /// <summary>The spells made in content alone are named nowhere in the game's code; the importer's table has every legacy spell.</summary>
    [Theory]
    [InlineData("mind jab", "MindJab")]
    [InlineData("gravity focus", "GravityFocus")]
    [InlineData("meadow ward", "MeadowWard")]
    public void ASpellOfContentAlone_IsNamedNowhere(string name, string identifier)
    {
        var separator = Path.DirectorySeparatorChar;
        var tokens = Directory.GetFiles(Source, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{separator}obj{separator}") && !file.Contains($"{separator}bin{separator}")
                           && !file.Contains("EliteMud.Legacy"))
            .SelectMany(file => Root(file).GetRoot().DescendantTokens());

        Assert.DoesNotContain(tokens, token =>
            token.ValueText.Contains(name, StringComparison.OrdinalIgnoreCase)
            || token.ValueText.Contains(identifier, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Shared spell code names no catalog entry by name or by an ID literal in spell context.</summary>
    [Theory]
    [InlineData("EliteMud.Server", "ContentLoader.Spells.cs")]
    [InlineData("EliteMud.Application", "Spells/SpellRegistry.cs")]
    [InlineData("EliteMud.Application", "Spells/SpellCasting.cs")]
    [InlineData("EliteMud.Application", "Spells/EffectSpell.cs")]
    [InlineData("EliteMud.Application", "Commands/CastCommand.cs")]
    [InlineData("EliteMud.Application", "Effects/Damage.cs")]
    public void TheSharedCode_NamesNoSpell(string project, string file)
    {
        Assert.Empty(SpellLiterals(Root(Path.Combine(Source, project, file))));
    }

    [Theory]
    [InlineData("spell.Id.Value == 14 || _random.Next(1, 102) > 0", "14")]
    [InlineData("spell.Id.Value == 15 || _random.Next(1, 102) > 0", "15")]
    [InlineData("spell.Id.Value == 1", "1")]
    [InlineData("spell.Id.Value == 2", "2")]
    [InlineData("spell.Id.Value is 14 or 3", "14,3")]
    [InlineData("spell.Id == new SpellId(14)", "14")]
    [InlineData("spell.Id == Pick(new(14))", "14")]
    [InlineData("spell.Id.Value switch { 14 => true, _ => false }", "14")]
    [InlineData("spell.Id.Value switch { 14 => _random.Next(1, 102) > 0, _ => false }", "14")]
    [InlineData("_random.Next(1, 102) > 0", "")]
    [InlineData("17 > _random.Next(1, 102)", "")]
    [InlineData("spell.Name == \"disintegrate\"", "disintegrate")]
    public void TheGuardFindsSpellLiteralsInContext(string expression, string expected)
    {
        var tree = CSharpSyntaxTree.ParseText($$"""
            using System;
            using EliteMud.Application.Spells;
            using EliteMud.Game;
            class Fixture(Random _random)
            {
                SpellId Pick(SpellId id) => id;
                bool Check(ISpellHandler spell) => {{expression}};
            }
            """);

        Assert.Equal(expected, string.Join(",", SpellLiterals(tree).Select(literal => literal.Token.ValueText)));
    }

    private static IEnumerable<LiteralExpressionSyntax> SpellLiterals(SyntaxTree tree)
    {
        var spells = SpellTree.Shipped().Spells;
        var names = spells.Values.Select(spell => spell["name"]!.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var numbers = spells.Values.Select(spell => spell["id"]!.GetValue<int>()).ToHashSet();
        // Keep the existing guard for untyped literals with playable IDs over 3.
        var playableNumbers = spells.Values.Where(spell => spell["status"]!.GetValue<string>() == "active")
            .Select(spell => spell["id"]!.GetValue<int>()).Where(id => id > 3).ToHashSet();
        var model = CSharpCompilation.Create("SharedSpellRule", [tree], References).GetSemanticModel(tree);

        return tree.GetRoot().DescendantNodes().OfType<LiteralExpressionSyntax>()
            .Where(literal => literal.Token.Value switch
            {
                int number => playableNumbers.Contains(number) ||
                              numbers.Contains(number) && IsUsedAsSpellNumber(model.GetOperation(literal)),
                string text => names.Contains(text),
                _ => false
            });
    }

    private static bool IsUsedAsSpellNumber(IOperation? literal)
    {
        var context = literal?.Parent;
        while (context is IConversionOperation or IPatternOperation)
        {
            context = context.Parent;
        }

        return context switch
        {
            IArgumentOperation { Parent: IObjectCreationOperation creation } =>
                creation.Type?.ToDisplayString() == typeof(SpellId).FullName,
            IBinaryOperation binary =>
                ReadsSpellNumber(binary.LeftOperand) || ReadsSpellNumber(binary.RightOperand),
            IIsPatternOperation pattern => ReadsSpellNumber(pattern.Value),
            ISwitchExpressionArmOperation { Parent: ISwitchExpressionOperation expression } arm
                when arm.Pattern.Syntax.Span.Contains(literal!.Syntax.Span) => ReadsSpellNumber(expression.Value),
            _ => false
        };
    }

    private static bool ReadsSpellNumber(IOperation operand) =>
        operand is IPropertyReferenceOperation property &&
        (property.Property.Name == nameof(SpellId.Value) &&
         property.Property.ContainingType.ToDisplayString() == typeof(SpellId).FullName ||
         property.Property.Name == nameof(SpellMetadata.Id) &&
         property.Property.ContainingType.ToDisplayString() == typeof(SpellMetadata).FullName);

    private static SyntaxTree Root(string file) => CSharpSyntaxTree.ParseText(File.ReadAllText(file));
}
