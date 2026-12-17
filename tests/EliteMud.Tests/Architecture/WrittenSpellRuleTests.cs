using System.Reflection;
using EliteMud.Application.Spells;
using EliteMud.Game;
using EliteMud.Tests.Server;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// A spell written in code owns what it needs of its definition, such as its target (docs/intents/26-spell-content-validation.md):
/// it declares it, and the registry checks it before the spell is made. The reader, casting and the cast command name
/// no such spell, by class or by number, so the next one written needs no change to them.
/// </summary>
public sealed class WrittenSpellRuleTests
{
    private static readonly Type[] Written = typeof(IWrittenSpell).Assembly.GetTypes()
        .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IWrittenSpell).IsAssignableFrom(type))
        .ToArray();

    /// <summary>The damage spells written in code each declare that they are cast at an enemy, as legacy's were.</summary>
    [Fact]
    public void EachWrittenSpell_DeclaresItsTarget()
    {
        Assert.Equal(["BurningHandsSpell", "LightningBoltSpell", "MagicMissileSpell"],
            Written.Select(type => type.Name).Order());
        Assert.All(Written, type => Assert.Equal(SpellTargetType.SingleEnemy,
            type.GetProperty("Target", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)));
    }

    /// <summary>The reader, casting and the cast command name no spell written in code, by class or number.</summary>
    [Theory]
    [InlineData("EliteMud.Server", "ContentLoader.Spells.cs")]
    [InlineData("EliteMud.Application", "Spells/SpellCasting.cs")]
    [InlineData("EliteMud.Application", "Commands/CastCommand.cs")]
    public void TheSharedCode_NamesNoWrittenSpell(string project, string file)
    {
        var names = Written.Select(type => type.Name).ToHashSet();
        var numbers = Written
            .Select(type => ((SpellId)type.GetProperty(nameof(IWrittenSpell.Number))!.GetValue(null)!).Value)
            .ToHashSet();
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(
            Path.Combine(RealWorld.RepositoryRoot, "src", project, file))).GetRoot();

        Assert.DoesNotContain(root.DescendantNodes().OfType<IdentifierNameSyntax>(),
            identifier => names.Contains(identifier.Identifier.ValueText));
        Assert.DoesNotContain(root.DescendantNodes().OfType<LiteralExpressionSyntax>(), literal =>
            literal.IsKind(SyntaxKind.NumericLiteralExpression) && literal.Token.Value is int number
                                                                 && numbers.Contains(number));
    }
}
