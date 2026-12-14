using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Generators;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Type = System.Type;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// A stat describes itself; nothing shared knows one (docs/intents/21-stat-foundation.md). The generator, the reader
/// that resolves every stat and the sum of the modifiers gear and affects bring know stats only through IStat and
/// IModifiableStat, so a new stat changes none of them, and no stat contract knows location codes: only the
/// LegacyLocations adapter does. The stats are found through the generated catalog, not by name.
/// </summary>
public sealed class StatRuleTests
{
    private static readonly Type[] Stats = StatCatalog.All.Select(stat => stat.Stat).ToArray();

    private static readonly ArchUnitNET.Domain.Architecture Application =
        new ArchLoader().LoadAssemblies(typeof(IStat).Assembly).Build();

    /// <summary>What reads stats for everyone, and what a stat is made of: no stat, formula or location code.</summary>
    private static readonly Type[] Machinery =
    [
        typeof(StatReader), typeof(Effective<>), typeof(StatModifier<>), typeof(StatInfo), typeof(IStat),
        typeof(IModifiableStat), typeof(IAdaptedStat), typeof(IStatContributions)
    ];

    private static readonly string[] MachinerySources =
    [
        .. Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Generators"), "*.cs"),
        .. new[] { "StatReader.cs", "Effective.cs", "IStat.cs" }
            .Select(file => Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Application", "Stats", file))
    ];

    [Fact]
    public void TheReaderAndTheContracts_KnowNoStatAndNoLocationCode()
    {
        Assert.Contains(typeof(Strength), Stats);
        Assert.Contains(typeof(ToHit), Stats);

        IArchRule rule = Types().That().Are(Machinery)
            .Should().NotDependOnAny([.. Stats, typeof(StrengthApply), typeof(AffectLocation)])
            .Because("a stat declares its own base, limits and inputs; adding one changes nothing shared");

        rule.Check(Application);
    }

    /// <summary>
    /// The generator and the shared code use no stat's name as an identifier and no stat's key as a string: read from
    /// their syntax, so comments and messages that happen to hold such a word ("top-level") don't count. Level stands
    /// for a stat that may come.
    /// </summary>
    [Fact]
    public void TheGeneratorAndSharedCode_NameNoStat()
    {
        var names = Stats.Select(stat => stat.Name).Append(nameof(StrengthApply)).Append("Level").ToHashSet();
        var keys = StatCatalog.All.Select(stat => stat.Key).Append("level").ToHashSet();

        foreach (var file in MachinerySources)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
            Assert.DoesNotContain(root.DescendantTokens(), token =>
                token.IsKind(SyntaxKind.IdentifierToken) && names.Contains(token.ValueText));
            Assert.DoesNotContain(root.DescendantNodes().OfType<LiteralExpressionSyntax>(), literal =>
                literal.IsKind(SyntaxKind.StringLiteralExpression) && keys.Contains(literal.Token.ValueText));
        }

        Assert.DoesNotContain(typeof(StatGenerator).Assembly.GetReferencedAssemblies(),
            reference => reference.Name!.StartsWith("EliteMud"));
    }

    /// <summary>
    /// An adapted stat gets only the legacy reads, which read no stat by its type, so it can't bring in a dependency the
    /// generator doesn't see.
    /// </summary>
    [Fact]
    public void TheLegacyReads_ReadNoStatByItsType()
    {
        IArchRule rule = Types().That().Are(typeof(LegacyReads))
            .Should().NotDependOnAny([.. Stats, typeof(StatReader), typeof(Effective<>), typeof(IStat)])
            .AndShould().NotCallAny(MethodMembers().That().AreDeclaredIn(typeof(EffectiveStats))
                .And().HaveNameStartingWith("Get(").Or().HaveNameStartingWith("Read"))
            .Because("an adapted stat's dependencies would be hidden from the generator");

        rule.Check(Application);
    }

    /// <summary>The generator runs while the game builds; the game itself doesn't use it or the compiler.</summary>
    [Fact]
    public void TheGame_DoesntDependOnTheGeneratorOrTheCompiler()
    {
        foreach (var assembly in new[] { typeof(IStat).Assembly, typeof(PlayerState).Assembly, typeof(ServerBootstrap).Assembly })
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference =>
                reference.Name == typeof(StatGenerator).Assembly.GetName().Name
                || reference.Name!.StartsWith("Microsoft.CodeAnalysis"));
        }
    }
}
