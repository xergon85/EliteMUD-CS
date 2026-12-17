using System.Reflection;
using System.Runtime.CompilerServices;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Combat;
using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Effects;
using EliteMud.Tests.Stats;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Type = System.Type;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// What an effect is used with (docs/intents/28-content-driven-damage.md): a hostile one takes an attack the rules let
/// through, which the compiler asks for, and no effect knows it is a spell that uses it.
/// </summary>
public sealed class EffectAuthorizationTests
{
    private static readonly Assembly[] Assemblies = [typeof(IBoundEffect).Assembly, typeof(CurseEffect).Assembly];

    /// <summary>Every assembly of the game, as built beside the tests.</summary>
    private static readonly Assembly[] Game = Directory.GetFiles(AppContext.BaseDirectory, "EliteMud.*.dll")
        .Select(file => Path.GetFileNameWithoutExtension(file))
        .Where(name => name != typeof(CurseEffect).Assembly.GetName().Name)
        .Select(Assembly.Load)
        .ToArray();

    /// <summary>The effects' own types, and the kinds and handlers the tests add, which are made as the game's are.</summary>
    private static readonly Type[] Effects = Assemblies.SelectMany(assembly => assembly.GetTypes())
        .Where(type => !type.IsDefined(typeof(CompilerGeneratedAttribute)))
        .Where(type => type.Namespace == typeof(IBoundEffect).Namespace || IsKindOrHandler(type))
        .ToArray();

    [Fact]
    public void Effects_DontDependOnSpells()
    {
        Assert.Contains(typeof(DamageHandler), Effects);
        Assert.Contains(typeof(HostileUse), Effects);
        Assert.Contains(typeof(CurseHandler), Effects);

        IArchRule rule = Types().That().Are(Effects)
            .Should().NotDependOnAny(Types().That().ResideInNamespace(typeof(ISpellHandler).Namespace))
            .Because("what an effect is told by and comes from is given to it, so an item can use one as a spell does");

        rule.Check(new ArchLoader().LoadAssemblies(Assemblies).Build());
    }

    /// <summary>
    /// Nor through what their members take and give, however many types away: a use that gave a cast, which gave its
    /// spell, would be as bad.
    /// </summary>
    [Fact]
    public void Effects_ReachNoSpell_ThroughTheirSignatures()
    {
        Assert.Null(WayToASpell(Effects));
        Assert.Equal("UseOfACast > ACast > ISpellHandler", WayToASpell([typeof(UseOfACast)]));
    }

    /// <summary>
    /// There are the two uses casting knows how to make, in all of the game: another would bind content that nothing can
    /// use. Whatever kind of type it is, it is found.
    /// </summary>
    [Fact]
    public void ThereAreTwoUses()
    {
        Assert.Contains(typeof(IBoundEffect).Assembly, Game);
        Assert.Contains(typeof(ServerBootstrap).Assembly, Game);
        Assert.Equal([typeof(FriendlyUse), typeof(HostileUse)],
            Uses(Game.SelectMany(assembly => assembly.GetTypes())).OrderBy(type => type.Name));

        Type[] strays = [typeof(UseOfACast), typeof(AStruct), typeof(ARecordStruct), typeof(ARecord), typeof(AGeneric<>)];
        Assert.Equal(strays, Uses([.. strays, typeof(IEffectUse), typeof(ACast)]));
    }

    /// <summary>The hostile use is made of an attack and nobody else.</summary>
    [Fact]
    public void AHostileUse_IsMadeOfAnAttack_AndNamesNobodyElse()
    {
        var constructor = Assert.Single(typeof(HostileUse).GetConstructors(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance));
        Assert.Equal([typeof(Attack), typeof(int), typeof(AffectOrigin)],
            constructor.GetParameters().Select(parameter => parameter.ParameterType));
        Assert.DoesNotContain(typeof(HostileUse).GetProperties(),
            property => property.CanWrite || typeof(ICombatant).IsAssignableFrom(property.PropertyType));
        Assert.Empty(typeof(Attack).GetConstructors());
        Assert.Throws<ArgumentNullException>(() => new HostileUse(null!, 1, AffectOrigin.Cast(new SpellId(1))));
    }

    /// <summary>
    /// The ways around the attack rules a caller might try, each refused by the compiler. The first is the right way,
    /// which compiles, so the others fail for what they say and not for how the file is written.
    /// </summary>
    [Theory]
    [InlineData("damage.Prepare(new HostileUse(attack, 1, origin));", null)]
    [InlineData("damage.Prepare(new FriendlyUse(me, you, 1, origin));", "CS1503")] // only a character
    [InlineData("new HostileUse(you, 1, origin);", "CS1503")]
    [InlineData("new HostileUse(new Attack(me, you), 1, origin);", "CS1729")] // an attack of one's own
    [InlineData("new HostileUse(attack, 1, origin) { Victim = you };", "CS0117")] // another victim
    [InlineData("new HostileUse(attack with { Victim = you }, 1, origin);", "*")]
    [InlineData("new HostileUse(attack, 1, origin).Attack = attack;", "CS0200")]
    [InlineData("effect.Prepare(new HostileUse(attack, 1, origin));", "CS1061")] // an effect not known to be hostile
    [InlineData("catalog.Add(new HealEffect(), hurts);", "CS0411")] // a helpful kind with a hurtful handler
    [InlineData("catalog.Add(new DamageEffect(), heals);", "CS0411")]
    public void TheWaysAroundAnAttack_DontCompile(string statement, string? error)
    {
        var errors = StatCompilation.Of(("Around.cs", $$"""
            using EliteMud.Application.Combat;
            using EliteMud.Application.Effects;
            using EliteMud.Game;

            public static class Around
            {
                public static void Try(
                    ICombatant me, ICombatant you, Attack attack, AffectOrigin origin, EffectCatalog catalog,
                    IBoundEffect effect, IBoundEffect<HostileUse> damage, HealHandler heals, DamageHandler hurts)
                {
                    {{statement}}
                }
            }
            """)).Errors;

        if (error == null)
        {
            Assert.Empty(errors);
            return;
        }

        Assert.NotEmpty(errors);
        Assert.All(errors, found => Assert.Equal("Around.cs", found.Location.SourceTree?.FilePath));
        if (error != "*")
        {
            Assert.Equal([error], errors.Select(found => found.Id));
        }
    }

    private static IEnumerable<Type> Uses(IEnumerable<Type> types) =>
        types.Where(type => !type.IsInterface && typeof(IEffectUse).IsAssignableFrom(type));

    /// <summary>The types on the way from one of these to a spell handler, through base types and members; null if none.</summary>
    private static string? WayToASpell(IEnumerable<Type> from)
    {
        var ways = new Queue<(Type Type, string Way)>(from.Select(type => (type, type.Name)));
        var seen = new HashSet<Type>();
        while (ways.TryDequeue(out var next))
        {
            foreach (var type in Named(next.Type).SelectMany(Plain))
            {
                var way = $"{next.Way} > {type.Name}";
                if (type == typeof(ISpellHandler))
                {
                    return way;
                }

                if (Assemblies.Contains(type.Assembly) && seen.Add(type))
                {
                    ways.Enqueue((type, way));
                }
            }
        }

        return null;
    }

    private static IEnumerable<Type> Named(Type type)
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                                      | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var methods = type.GetMethods(Declared).Where(method => !method.IsPrivate).ToList();
        return type.GetInterfaces()
            .Concat(type.BaseType is { } parent ? [parent] : [])
            .Concat(methods.Select(method => method.ReturnType))
            .Concat(methods.Cast<MethodBase>().Concat(type.GetConstructors(Declared))
                .SelectMany(method => method.GetParameters()).Select(parameter => parameter.ParameterType))
            .Concat(type.GetFields(Declared).Where(field => !field.IsPrivate).Select(field => field.FieldType));
    }

    /// <summary>A type as it was written, and what it is made of: List&lt;X[]&gt; is List and X.</summary>
    private static IEnumerable<Type> Plain(Type type)
    {
        if (type.HasElementType)
        {
            return Plain(type.GetElementType()!);
        }

        return type.IsGenericParameter ? type.GetGenericParameterConstraints().SelectMany(Plain)
            : type.IsGenericType ? type.GetGenericArguments().Where(argument => !argument.IsGenericParameter)
                .SelectMany(Plain).Append(type.GetGenericTypeDefinition())
            : [type];
    }

    private static bool IsKindOrHandler(Type type)
    {
        for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
        {
            if (parent.IsGenericType && parent.GetGenericTypeDefinition() == typeof(EffectKind<,,>))
            {
                return true;
            }
        }

        return type.GetInterfaces().Any(contract =>
            contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEffectHandler<,,>));
    }

    /// <summary>What the rule is there to find: a use that gives away its spell, one type further on.</summary>
    private sealed class UseOfACast(ACast cast) : IEffectUse
    {
        public static bool Hostile => false;
        public ACast Cast => cast;
        public int Level => 1;
        public AffectOrigin Origin => AffectOrigin.Cast(cast.Spell.Id);
    }

    private struct AStruct : IEffectUse
    {
        public static bool Hostile => true;
        public int Level => 1;
        public AffectOrigin Origin => AffectOrigin.Cast(new SpellId(1));
    }

    private readonly record struct ARecordStruct(int Level, AffectOrigin Origin) : IEffectUse
    {
        public static bool Hostile => true;
    }

    private sealed record ARecord(int Level, AffectOrigin Origin) : IEffectUse
    {
        public static bool Hostile => true;
    }

    private sealed class AGeneric<T> : IEffectUse
    {
        public static bool Hostile => true;
        public int Level => 1;
        public AffectOrigin Origin => AffectOrigin.Cast(new SpellId(1));
    }

    private sealed record ACast(ISpellHandler Spell);
}
