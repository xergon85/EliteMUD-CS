using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Commands;
using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Effects;
using EliteMud.Tests.Server;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Type = System.Type;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// Casting understands casting; each kind of effect understands its own mechanics (docs/intents/20-meadow-mend.md). So
/// casting, spells and the cast command know effects only through the generic contracts, and a new kind of effect
/// changes none of them. Reading an effect's fields is generic too (docs/intents/24-effect-fields.md): the loader, the
/// fields and the catalog know no kind and no field, so a new kind is its declaration, its handler and one line.
/// </summary>
public sealed class EffectRuleTests
{
    private static readonly Type[] Machinery =
        [typeof(SpellCasting), typeof(ISpellHandler), typeof(EffectSpell), typeof(CastCommand)];

    /// <summary>What reads an effect from the content and binds its fields, whatever its kind.</summary>
    private static readonly Type[] Fields =
    [
        typeof(SpellEffect), typeof(ContentLoader), typeof(EffectCatalog), typeof(EffectKind<,>), typeof(EffectField),
        typeof(EffectField<>), typeof(NumberField<>), typeof(BoundNumber<>), typeof(TextField), typeof(StatField),
        typeof(ObjectField<>), typeof(ListField<>), typeof(BoundFields)
    ];

    private const string FieldReader = "EliteMud.Application.Effects.FieldReader";

    private static readonly string[] MachinerySources =
        new[]
            {
                "Effects/Effect.cs", "Effects/EffectCatalog.cs", "Effects/EffectFields.cs", "Effects/EffectKind.cs",
                "Spells/EffectSpell.cs", "Spells/ISpellHandler.cs", "Spells/SpellCasting.cs", "Commands/CastCommand.cs"
            }
            .Select(file => Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Application", file))
            .Append(Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Game", "SpellMetadata.cs"))
            .ToArray();

    private static readonly System.Reflection.Assembly[] Assemblies =
        [typeof(EffectKind<,>).Assembly, typeof(MarkEffect).Assembly];

    /// <summary>
    /// Every kind of effect and handler, and the concrete effects and results they close over, wherever they are.
    /// </summary>
    private static readonly Type[] ConcreteEffects = Assemblies
        .SelectMany(assembly => assembly.GetTypes())
        .Where(type => !type.IsAbstract)
        .SelectMany(type => Closings(type).Any() ? Closings(type).SelectMany(args => args).Append(type) : [])
        .Distinct()
        .ToArray();

    [Fact]
    public void Casting_KnowsNoKindOfEffect()
    {
        Assert.Contains(typeof(Healed), ConcreteEffects);
        Assert.Contains(typeof(MarkHandler), ConcreteEffects);

        IArchRule rule = Types().That().Are(Machinery)
            .Should().NotDependOnAny(ConcreteEffects)
            .Because("a new kind of effect needs its definition, handler, registration and tests, and nothing else");

        rule.Check(new ArchLoader().LoadAssemblies(Assemblies).Build());
    }

    [Fact]
    public void TheLoaderAndTheFields_KnowNoKindOfEffect()
    {
        Assert.Contains(typeof(Fielded), ConcreteEffects);

        IArchRule rule = Types().That().Are(Fields).Or().HaveFullName(FieldReader)
            .Should().NotDependOnAny(ConcreteEffects)
            .Because("a kind declares its fields; reading and binding them is the same for every kind");

        rule.Check(new ArchLoader()
            .LoadAssemblies([.. Assemblies, typeof(ContentLoader).Assembly, typeof(SpellEffect).Assembly]).Build());
    }

    /// <summary>
    /// The machinery names no kind and no field of any kind, the game's or the tests', as a string: read as syntax, so
    /// comments don't count. In the loader that is where it reads effects; the adapter of version 1 heals, at the
    /// content's edge, does name the heal.
    /// </summary>
    [Fact]
    public void TheMachinery_NamesNoKindOrField()
    {
        var kinds = Assemblies.SelectMany(assembly => assembly.GetTypes())
            .Where(type => !type.IsAbstract && Closings(type).Any() && !type.GetInterfaces().Any(contract =>
                contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEffectHandler<,>)))
            .Select(type => (Type: type, Kind: type == typeof(ApplyAffectEffect)
                ? new ApplyAffectEffect(GameEffects.Renewals())
                : Activator.CreateInstance(type)))
            .ToList();
        var names = kinds
            .SelectMany(kind => FieldNames((IReadOnlyList<EffectField>)Read(kind, nameof(HealEffect.Fields))))
            .Concat(kinds.Select(kind => (string)Read(kind, nameof(HealEffect.Kind))))
            .Concat(GameEffects.Renewals().Select(policy => policy.Key))
            .ToHashSet();
        Assert.Contains("test-fields", names);
        Assert.Contains("recipient", names);
        Assert.Contains("wearOff", names);
        Assert.Contains("average", names);

        var loader = CSharpSyntaxTree.ParseText(File.ReadAllText(
                Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Server", "ContentLoader.cs")))
            .GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(method => method.Identifier.ValueText.StartsWith("ReadEffect"))
            .ToList();
        Assert.Equal(2, loader.Count);
        var machinery = MachinerySources
            .Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot())
            .Concat(loader);

        foreach (var node in machinery)
        {
            Assert.DoesNotContain(node.DescendantNodes().OfType<LiteralExpressionSyntax>(), literal =>
                literal.IsKind(SyntaxKind.StringLiteralExpression) && names.Contains(literal.Token.ValueText));
        }
    }

    private static object Read((Type Type, object? Kind) kind, string property) =>
        kind.Type.GetProperty(property)!.GetValue(kind.Kind)!;

    private static IEnumerable<string> FieldNames(IEnumerable<EffectField> fields) =>
        fields.SelectMany(field => FieldNames(field.Parts).Prepend(field.Name));

    /// <summary>The type arguments of each EffectKind&lt;,&gt; the type derives from or IEffectHandler&lt;,&gt; it has.</summary>
    private static IEnumerable<Type[]> Closings(Type type)
    {
        for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
        {
            if (parent.IsGenericType && parent.GetGenericTypeDefinition() == typeof(EffectKind<,>))
            {
                yield return parent.GetGenericArguments();
            }
        }

        foreach (var contract in type.GetInterfaces()
                     .Where(contract => contract.IsGenericType
                                        && contract.GetGenericTypeDefinition() == typeof(IEffectHandler<,>)))
        {
            yield return contract.GetGenericArguments();
        }
    }
}
