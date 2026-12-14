using System.Text.RegularExpressions;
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
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Type = System.Type;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// A stat describes itself; nothing shared knows one (docs/intents/21-stat-foundation.md). The generator, the reader
/// that resolves every stat and the sum of what gear and affects add know stats only through IStat and
/// IModifiableStat, so a new stat changes none of them. The stats are found through the generated catalog, not by name.
/// </summary>
public sealed class StatRuleTests
{
    private static readonly Type[] Stats = StatCatalog.All.Select(stat => stat.Stat).ToArray();

    /// <summary>What reads stats for everyone: no stat, formula or location code of its own.</summary>
    private static readonly Type[] Machinery =
        [typeof(StatReader), typeof(Effective<>), typeof(StatModifier<>), typeof(StatInfo), typeof(IStat)];

    private static readonly string[] MachinerySources =
    [
        .. Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Generators"), "*.cs"),
        .. new[] { "StatReader.cs", "LocationContributions.cs", "Effective.cs", "IStat.cs" }
            .Select(file => Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Application", "Stats", file))
    ];

    [Fact]
    public void TheReader_KnowsNoStat()
    {
        Assert.Contains(typeof(Strength), Stats);
        Assert.Contains(typeof(ToHit), Stats);

        IArchRule rule = Types().That().Are(Machinery)
            .Should().NotDependOnAny([.. Stats, typeof(StrengthApply), typeof(AffectLocation)])
            .Because("a stat declares its own base, limits and inputs; adding one changes nothing shared");

        rule.Check(new ArchLoader().LoadAssemblies(typeof(IStat).Assembly).Build());
    }

    /// <summary>
    /// Nothing in the generator or the shared code names a stat or its key, and no stat's formula or location code
    /// appears there: only IModifiableStat names AffectLocation, and only LocationContributions reads it.
    /// </summary>
    [Fact]
    public void TheGeneratorAndSharedCode_NameNoStat()
    {
        var names = StatCatalog.All.SelectMany(stat => new[] { stat.Key, stat.Stat.Name })
            .Append(nameof(StrengthApply));

        foreach (var file in MachinerySources)
        {
            var code = File.ReadAllText(file);
            foreach (var name in names)
            {
                Assert.False(Regex.IsMatch(code, $@"\b{Regex.Escape(name)}\b", RegexOptions.IgnoreCase),
                    $"{Path.GetFileName(file)} names the stat '{name}'");
            }
        }

        Assert.DoesNotContain(typeof(StatGenerator).Assembly.GetReferencedAssemblies(),
            reference => reference.Name!.StartsWith("EliteMud"));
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
