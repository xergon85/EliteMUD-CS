using System.Reflection;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Application.World.Validation;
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
/// IModifiableStat, so a new stat changes none of them. Location codes are gone from the game: only the reader of old
/// saved affects knows them (docs/intents/23-active-affects.md). The stats are found through the generated catalog,
/// not by name.
/// </summary>
public sealed class StatRuleTests
{
    private static readonly Type[] Stats = StatCatalog.All.Select(stat => stat.Stat).ToArray();

    private static readonly ArchUnitNET.Domain.Architecture Application =
        new ArchLoader().LoadAssemblies(typeof(IStat).Assembly, typeof(IStatModifier).Assembly).Build();

    /// <summary>What reads stats for everyone, and what a stat is made of: no stat, formula or location code.</summary>
    private static readonly Type[] Machinery =
    [
        typeof(StatReader), typeof(Effective<>), typeof(StatModifier<>), typeof(StatInfo), typeof(ModifiableStatInfo<>),
        typeof(SavingThrowInfo<>), typeof(IStat),
        typeof(IModifiableStat), typeof(ISavingThrow), typeof(IAdaptedStat), typeof(IStatContributions), typeof(StatBreakdown),
        typeof(ModifierSource), typeof(WornItem), typeof(ActiveAffect)
    ];

    /// <summary>
    /// What brings an item's bonuses to the stats: binding them when items load, checking them, and counting worn
    /// items (WornItems, internal). The game's own item, too, holds a stat and an amount, and no location code.
    /// </summary>
    private static readonly Type[] Equipment =
        [
            typeof(ItemModifierBinder), typeof(ContentValidator), typeof(IStatModifier), typeof(ObjectDefinition),
            typeof(Affect)
        ];

    private const string WornItems = "EliteMud.Application.Stats.WornItems";

    private const string ActiveAffects = "EliteMud.Application.Stats.ActiveAffects";

    private static readonly string[] MachinerySources =
    [
        .. Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Generators"), "*.cs"),
        .. new[]
            {
                "Stats/StatReader.cs", "Stats/Effective.cs", "Stats/IStat.cs", "Stats/WornItems.cs",
                "Stats/ActiveAffects.cs", "Affects/IAffectDefinition.cs", "Affects/AffectDefinitions.cs",
                "Session/SavedAffects.cs", "World/Validation/ItemModifierBinder.cs",
                "World/Validation/ContentValidator.cs"
            }
            .Select(file => Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Application", file))
    ];

    /// <summary>
    /// The only places that name a stat by its key: the stat itself, and the places that translate an older
    /// vocabulary into keys: the content adapter's old item spellings, its armor and bless as written before effects,
    /// and the legacy importer's C apply numbers.
    /// </summary>
    private static readonly string[] KeyTranslations =
    [
        Path.Combine("EliteMud.Server", "ContentLoader.ItemModifiers.cs"),
        Path.Combine("EliteMud.Server", "ContentLoader.OldBuffs.cs"),
        Path.Combine("EliteMud.Legacy", "Import", "LegacyImportLookup.cs")
    ];

    [Fact]
    public void TheReaderAndTheContracts_KnowNoStatAndNoLocationCode()
    {
        Assert.Contains(typeof(Strength), Stats);
        Assert.Contains(typeof(ToHit), Stats);

        IArchRule rule = Types().That().Are(Machinery)
            .Should().NotDependOnAny([.. Stats, typeof(StrengthApply)])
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
    /// A builder gives an item a bonus by the stat's key, and a developer adds a stat in one file
    /// (docs/intents/22-equipment-modifiers.md): binding, checking and counting worn items know stats only through
    /// the catalog's metadata (key, type, modifiable), not by name, not by their interfaces, not by location code and
    /// not by scanning assemblies. The stats themselves know no location code either.
    /// </summary>
    /// <summary>
    /// Game holds modifiers as <see cref="IStatModifier"/> without knowing a stat; the only implementation is
    /// Application's <see cref="StatModifier{T}"/>, whose type argument must be a modifiable stat, so no game code makes a
    /// modifier of anything else. Game doesn't depend on Application to hold them.
    /// </summary>
    [Fact]
    public void AModifier_IsAlwaysAModifiableStats_AndGameKnowsNoStat()
    {
        var implementations = new[]
            {
                typeof(IStatModifier).Assembly, typeof(IStat).Assembly, typeof(ServerBootstrap).Assembly,
                typeof(EliteMud.Legacy.Import.LegacyContentImporter).Assembly
            }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type != typeof(IStatModifier) && typeof(IStatModifier).IsAssignableFrom(type)
                || type.IsGenericTypeDefinition && type.GetInterfaces().Contains(typeof(IStatModifier)))
            .Distinct()
            .ToList();

        Assert.Equal([typeof(StatModifier<>)], implementations);
        Assert.DoesNotContain(typeof(IStatModifier).Assembly.GetReferencedAssemblies(),
            reference => reference.Name == typeof(IStat).Assembly.GetName().Name);
    }

    [Fact]
    public void ItemBonuses_AreBoundAndCounted_ByTheCatalogAlone()
    {
        IArchRule equipment = Types().That().Are(Equipment).Or().HaveFullName(WornItems).Or().HaveFullName(ActiveAffects)
            .Should().NotDependOnAny([.. Stats, typeof(StrengthApply), typeof(Assembly)])
            .Because("a new stat is given by items and affects through the catalog, with no edit here");
        IArchRule eligibility = Types().That().Are(typeof(ItemModifierBinder), typeof(ContentValidator))
            .Should().NotDependOnAny(typeof(IStat), typeof(IModifiableStat))
            .Because("whether an item can change a stat is the catalog's Modifiable, which the build worked out");
        equipment.Check(Application);
        eligibility.Check(Application);
    }

    /// <summary>
    /// No key switch outside the translations of old vocabularies: read as syntax, a stat's key is a string only in
    /// the stat's own file (once, as its Key) and in <see cref="KeyTranslations"/>.
    /// </summary>
    [Fact]
    public void OnlyAStatAndTheOldVocabularies_NameAStatByItsKey()
    {
        var keys = StatCatalog.All.Select(stat => stat.Key).ToHashSet();
        var source = Path.Combine(RealWorld.RepositoryRoot, "src");
        var naming = new Dictionary<string, int>();
        foreach (var file in Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories)
                     .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            var count = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot().DescendantNodes()
                .OfType<LiteralExpressionSyntax>()
                .Count(literal => literal.IsKind(SyntaxKind.StringLiteralExpression) && keys.Contains(literal.Token.ValueText));
            if (count > 0)
            {
                naming[Path.GetRelativePath(source, file)] = count;
            }
        }

        var statFiles = StatCatalog.All.Select(stat =>
            Path.Combine("EliteMud.Application", "Stats", $"{stat.Stat.Name}.cs")).ToList();
        Assert.All(statFiles, file => Assert.Equal(1, naming.GetValueOrDefault(file)));
        Assert.Equal(statFiles.Concat(KeyTranslations).Order(StringComparer.Ordinal), naming.Keys.Order(StringComparer.Ordinal));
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
