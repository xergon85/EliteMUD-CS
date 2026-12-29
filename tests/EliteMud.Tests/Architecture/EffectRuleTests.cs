using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Commands;
using EliteMud.Application.Effects;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Application.World.Validation;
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
/// fields and the catalog know no kind and no field, so a new kind is its declaration, its handler and one line. So
/// does what checks and reports the spell content (docs/intents/26-spell-content-validation.md): a new field is its
/// declaration, and the reader, the findings and their report, and the spell commands stay as they are. A skill made by
/// its file is held to the same: its runner, its command and its reader know no kind of effect.
/// </summary>
public sealed class EffectRuleTests
{
    private static readonly Type[] Machinery =
    [
        typeof(SpellCasting), typeof(ISpellHandler), typeof(EffectSpell), typeof(CastCommand),
        typeof(ContentSkill), typeof(ContentSkillAttack), typeof(AttackSkillCommand)
    ];

    /// <summary>What reads an effect from the content and binds its fields, whatever its kind.</summary>
    private static readonly Type[] Fields =
    [
        typeof(SpellEffect), typeof(ContentLoader), typeof(EffectCatalog), typeof(EffectKind<,,>), typeof(EffectField),
        typeof(EffectField<>), typeof(NumberField<>), typeof(BoundNumber<>), typeof(TextField), typeof(StatField), typeof(SavingThrowField),
        typeof(ObjectField<>), typeof(ListField<>), typeof(BoundFields), typeof(SpellRegistry), typeof(SpellFinding),
        typeof(ContentValidationReport), typeof(SpellsCommand), typeof(SkillsetCommand)
    ];

    private const string FieldReader = "EliteMud.Application.Effects.FieldReader";

    private static readonly string[] MachinerySources =
        new[]
            {
                "Effects/Effect.cs", "Effects/EffectCatalog.cs", "Effects/EffectFields.cs", "Effects/EffectKind.cs",
                "Spells/EffectSpell.cs", "Spells/ISpellHandler.cs", "Spells/SpellCasting.cs", "Commands/CastCommand.cs",
                "Spells/SpellRegistry.cs", "Spells/SpellFinding.cs", "World/Validation/ContentValidationReport.cs",
                "Commands/SpellsCommand.cs", "Commands/SkillsetCommand.cs",
                "Skills/ContentSkill.cs", "Skills/ContentSkillAttack.cs", "Commands/AttackSkillCommand.cs"
            }
            .Select(file => Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Application", file))
            .Append(Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Game", "SpellMetadata.cs"))
            .Append(Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Server", "ServerBootstrap.cs"))
            .ToArray();

    private static readonly System.Reflection.Assembly[] Assemblies =
        [typeof(EffectKind<,,>).Assembly, typeof(MarkEffect).Assembly];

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
        Assert.Contains(typeof(DamageHandler), ConcreteEffects);
        Assert.Contains(typeof(CurseHandler), ConcreteEffects);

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
    /// comments don't count. That includes startup's and --validate's report and the spell commands, and in the spell
    /// file's reader where it reads effects and its generic object reader; the spell's own fields may share a name with
    /// some kind's (a test kind has a note, as mechanics has), and the adapters of version 1 heals and buffs, at the
    /// content's edge, do name what they adapt to. The skill file's reader counts too, but for where it reads the skill's
    /// own texts: they are "messages", with one for the "room", as apply_affect's are.
    /// </summary>
    [Fact]
    public void TheMachinery_NamesNoKindOrField()
    {
        var kinds = Assemblies.SelectMany(assembly => assembly.GetTypes())
            .Where(type => !type.IsAbstract && Closings(type).Any() && !type.GetInterfaces().Any(contract =>
                contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEffectHandler<,,>)))
            .Select(type => (Type: type, Kind: type == typeof(ApplyAffectEffect)
                ? new ApplyAffectEffect(GameEffects.Renewals())
                : type == typeof(WeaponDamageEffect)
                    ? new WeaponDamageEffect(() => throw new InvalidOperationException("Nothing is rolled here."))
                    : type == typeof(UseSkillEffect)
                        ? new UseSkillEffect(() => throw new InvalidOperationException("Nothing is used here."))
                        : type == typeof(AfflictEffect)
                            ? new AfflictEffect(AffectCatalog.Empty)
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
        Assert.Contains("damage", names);
        Assert.Contains("weapon_damage", names);
        Assert.Contains("use_skill", names);
        Assert.Contains("disarm", names);
        Assert.Contains("afflict", names);
        Assert.Contains("test-curse", names);

        var readerFiles = new[] { "ContentLoader.Spells.cs", "ContentLoader.JsonFields.cs", "ContentLoader.SkillUse.cs" };
        var reader = readerFiles.SelectMany(file => CSharpSyntaxTree.ParseText(File.ReadAllText(
                Path.Combine(RealWorld.RepositoryRoot, "src", "EliteMud.Server", file)))
            .GetRoot().DescendantNodes())
            .Where(node => node is MethodDeclarationSyntax method
                           && method.Identifier.ValueText is "ReadEffects" or "ReadEffect" or "KindsWrittenTwice"
                               or "ReadSkillUse" or "ReadCommand" or "ReadChecks" or "ReadCheck"
                               or "ReadRequires" or "ReadRequirement" or "ReadSkillEffects"
                               or "ReadTrigger" or "Needed"
                           || node is ClassDeclarationSyntax { Identifier.ValueText: "JsonFields" })
            .ToList();
        Assert.Equal(13, reader.Count);
        var machinery = MachinerySources
            .Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot())
            .Concat(reader);

        foreach (var node in machinery)
        {
            // What a skill requires has a field "victim" of its own, as the lines of afflict have
            var ofItsOwn = node is MethodDeclarationSyntax { Identifier.ValueText: "ReadRequires" or "ReadRequirement" }
                ? "victim"
                : null;
            Assert.DoesNotContain(node.DescendantNodes().OfType<LiteralExpressionSyntax>(), literal =>
                literal.IsKind(SyntaxKind.StringLiteralExpression) && literal.Token.ValueText != ofItsOwn
                                                                  && names.Contains(literal.Token.ValueText));
        }
    }

    private static object Read((Type Type, object? Kind) kind, string property) =>
        kind.Type.GetProperty(property)!.GetValue(kind.Kind)!;

    private static IEnumerable<string> FieldNames(IEnumerable<EffectField> fields) =>
        fields.SelectMany(field => FieldNames(field.Parts).Prepend(field.Name));

    /// <summary>The concrete effect and result of each EffectKind&lt;,,&gt; the type derives from or IEffectHandler&lt;,,&gt; it has.</summary>
    private static IEnumerable<Type[]> Closings(Type type)
    {
        for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
        {
            if (parent.IsGenericType && parent.GetGenericTypeDefinition() == typeof(EffectKind<,,>))
            {
                yield return parent.GetGenericArguments()[1..];
            }
        }

        foreach (var contract in type.GetInterfaces()
                     .Where(contract => contract.IsGenericType
                                        && contract.GetGenericTypeDefinition() == typeof(IEffectHandler<,,>)))
        {
            yield return contract.GetGenericArguments()[1..];
        }
    }
}
