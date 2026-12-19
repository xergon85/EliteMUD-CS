using EliteMud.Application.Spells;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// A spell is its file (docs/intents/28-content-driven-damage.md): no class is written for one, and what reads, binds
/// and casts them names none, so the next one needs no change to them.
/// </summary>
public sealed class SpellRuleTests
{
    private static readonly string Source = Path.Combine(RealWorld.RepositoryRoot, "src");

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
            .SelectMany(file => Root(file).DescendantTokens());

        Assert.DoesNotContain(tokens, token =>
            token.ValueText.Contains(name, StringComparison.OrdinalIgnoreCase)
            || token.ValueText.Contains(identifier, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Shared spell code names no catalog entry and contains no playable spell numbers as literals.</summary>
    [Theory]
    [InlineData("EliteMud.Server", "ContentLoader.Spells.cs")]
    [InlineData("EliteMud.Application", "Spells/SpellRegistry.cs")]
    [InlineData("EliteMud.Application", "Spells/SpellCasting.cs")]
    [InlineData("EliteMud.Application", "Spells/EffectSpell.cs")]
    [InlineData("EliteMud.Application", "Commands/CastCommand.cs")]
    [InlineData("EliteMud.Application", "Effects/Damage.cs")]
    public void TheSharedCode_NamesNoSpell(string project, string file)
    {
        var spells = SpellTree.Shipped().Spells;
        var names = spells.Values.Select(spell => spell["name"]!.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Planned IDs span 1–111 and overlap ordinary values such as the upper bound of a die roll.
        var numbers = spells.Values.Where(spell => spell["status"]!.GetValue<string>() == "active")
            .Select(spell => spell["id"]!.GetValue<int>()).Where(id => id > 3).ToHashSet();

        Assert.DoesNotContain(Root(Path.Combine(Source, project, file)).DescendantNodes().OfType<LiteralExpressionSyntax>(),
            literal => literal.Token.Value switch
            {
                int number => numbers.Contains(number),
                string text => names.Contains(text),
                _ => false
            });
    }

    private static SyntaxNode Root(string file) => CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
}
