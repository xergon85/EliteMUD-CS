using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Affects;
using EliteMud.Application.Commands;
using EliteMud.Application.Effects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Type = System.Type;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// An affect goes the same way whatever its source (docs/intents/23-active-affects.md): giving it, reading its
/// bonuses, showing it, ticking it and saving it know no spell. What armor and bless are is in their definitions, and
/// what their old saved rows were only in the reader of old saves, so an affect of a new source changes none of this.
/// </summary>
public sealed class AffectRuleTests
{
    private static readonly ArchUnitNET.Domain.Architecture Game = new ArchLoader()
        .LoadAssemblies(typeof(Affect).Assembly, typeof(IAffectDefinition).Assembly, typeof(GameTickService).Assembly)
        .Build();

    /// <summary>The way every affect goes: given, read, shown, ticked, saved and restored.</summary>
    private static readonly Type[] ThePath =
    [
        typeof(Affect), typeof(AffectList), typeof(IAffectDefinition), typeof(AffectBonus), typeof(AffectDefinitions),
        typeof(SpellCasting), typeof(StatReader), typeof(EffectiveStats), typeof(AffectsCommand), typeof(StatCommand),
        typeof(GameTickService), typeof(CharacterMapper), typeof(WorldPopulation)
    ];

    private const string SavedAffects = "EliteMud.Application.Session.SavedAffects";

    private static readonly string[] Sources =
    [
        .. new[]
            {
                "EliteMud.Game/AffectList.cs", "EliteMud.Application/Affects/IAffectDefinition.cs",
                "EliteMud.Application/Affects/AffectDefinitions.cs", "EliteMud.Application/Spells/SpellCasting.cs",
                "EliteMud.Application/Stats/StatReader.cs", "EliteMud.Application/Stats/WornItems.cs",
                "EliteMud.Application/Stats/ActiveAffects.cs", "EliteMud.Application/World/EffectiveStats.cs",
                "EliteMud.Application/Commands/AffectsCommand.cs", "EliteMud.Application/Commands/StatCommand.cs",
                "EliteMud.Server/GameTickService.cs", "EliteMud.Application/Session/SavedAffects.cs",
                "EliteMud.Application/World/WorldPopulation.cs", "EliteMud.Application/Affects/AffectMessages.cs"
            }
            .Select(file => Path.Combine(RealWorld.RepositoryRoot, "src", file))
    ];

    /// <summary>The path's types and the types the compiler makes inside them (an iterator's, a lambda's).</summary>
    private static readonly string PathTypes =
        $"^(?:{string.Join("|", ThePath.Select(type => type.FullName!).Append(SavedAffects)
            .Append("EliteMud.Application.Stats.WornItems").Append("EliteMud.Application.Stats.ActiveAffects")
            .Select(System.Text.RegularExpressions.Regex.Escape))})(?:[+`].*)?$";

    [Fact]
    public void ThePath_DependsOnNoSpell_AndNotOnTheOldRows()
    {
        IArchRule rule = Types().That().HaveFullNameMatching(PathTypes)
            .Should().NotDependOnAny(typeof(ApplyAffectEffect), typeof(ApplyAffectHandler), typeof(ContentAffect),
                typeof(IRenewalPolicy), typeof(AverageRenewal), typeof(RenewalPolicies))
            .Because("what an affect gives, and how a recast renews it, is its definition's");
        IArchRule oldRows = Types().That().HaveFullNameMatching(PathTypes)
            .And().DoNotHaveFullNameMatching($"^{System.Text.RegularExpressions.Regex.Escape(SavedAffects)}")
            .Should().NotDependOnAny(Types().That().HaveFullName("EliteMud.Application.Session.OldAffectRows"))
            .Because("old saved types and location codes are only for reading old saves");

        rule.Check(Game);
        oldRows.Check(Game);
    }

    /// <summary>What every spell is cast through, which takes a spell's number as its identity, and names no other.</summary>
    private static readonly string[] Casting =
    [
        .. new[] { "EliteMud.Application/Spells/EffectSpell.cs", "EliteMud.Application/Commands/CastCommand.cs" }
            .Select(file => Path.Combine(RealWorld.RepositoryRoot, "src", file))
    ];

    /// <summary>
    /// Read as syntax, the path names no spell, no spell number, no spell's content name and no renewal policy: no
    /// branch on armor or bless, whether by class, by number or by name, and none on how a recast renews. What casts
    /// every spell names none either, though it has a spell's number.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePath_NamesNoSpell(bool path)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ArmorSpell", "BlessSpell", "Armor", "Bless", nameof(AverageRenewal)
        };
        if (path)
        {
            names.Add(nameof(SpellId));
        }

        var spellNames = ContentLoader.LoadSpells(Path.Combine(RealWorld.RepositoryRoot, "content")).Values
            .Select(spell => spell.Name)
            .Concat(GameEffects.Renewals().Select(policy => policy.Key))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("average", spellNames);

        foreach (var file in path ? Sources : Casting)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
            Assert.DoesNotContain(root.DescendantTokens(), token =>
                token.IsKind(SyntaxKind.IdentifierToken) && names.Contains(token.ValueText));
            Assert.DoesNotContain(root.DescendantTokens(), token =>
                token.IsKind(SyntaxKind.StringLiteralToken) && spellNames.Contains(token.ValueText));
        }
    }

    /// <summary>Location codes and affect types are gone; a stat is a type, an affect a source.</summary>
    [Fact]
    public void NoLocationCodeOrAffectTypeIsLeft()
    {
        var types = new[] { typeof(Affect).Assembly, typeof(IAffectDefinition).Assembly, typeof(GameTickService).Assembly }
            .SelectMany(assembly => assembly.GetTypes()).Select(type => type.Name);

        Assert.DoesNotContain("AffectLocation", types);
        Assert.DoesNotContain("AffectType", types);
    }
}
