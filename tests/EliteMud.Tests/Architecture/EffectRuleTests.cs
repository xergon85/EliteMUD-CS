using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Commands;
using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Tests.Effects;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Type = System.Type;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// Casting understands casting; each kind of effect understands its own mechanics (docs/intents/20-meadow-mend.md). So
/// casting, spells and the cast command know effects only through the generic contracts, and a new kind of effect
/// changes none of them.
/// </summary>
public sealed class EffectRuleTests
{
    private static readonly Type[] Machinery =
        [typeof(SpellCasting), typeof(ISpellHandler), typeof(EffectSpell), typeof(CastCommand)];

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
