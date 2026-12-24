using System.Reflection;
using System.Runtime.CompilerServices;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// What a character knows is one store for skills and spells alike (docs/intents/39-one-ability-store.md): neither
/// kind gets methods of its own again, and only what really differs asks which kind an ability is.
/// </summary>
public sealed class AbilityStoreRuleTests
{
    /// <summary>
    /// Who may ask which kind an ability is: the save has a field for each, and a mob knows every spell and no skill.
    /// Casting, using a skill and the two lists differ as well, but start from a typed ID and have no need to ask.
    /// </summary>
    private static readonly string[] MayAsk =
        [typeof(AbilityId).FullName!, typeof(CharacterMapper).FullName!, typeof(MobInstance).FullName!];

    private static readonly System.Type[] Characters =
        [typeof(ICombatant), typeof(PlayerState), typeof(MobInstance), typeof(AbilityStore)];

    /// <summary>Every assembly of the game, as built beside the tests.</summary>
    private static readonly string[] Game = Directory.GetFiles(AppContext.BaseDirectory, "EliteMud.*.dll")
        .Where(file => Path.GetFileName(file) != Path.GetFileName(typeof(AbilityStoreRuleTests).Assembly.Location))
        .ToArray();

    [Fact]
    public void OnlyWhatDiffers_AsksWhichKindAnAbilityIs()
    {
        Assert.Contains(Game, file => Path.GetFileName(file) == Path.GetFileName(typeof(AbilityStore).Assembly.Location));
        Assert.Contains(Game, file => Path.GetFileName(file) == Path.GetFileName(typeof(ServerBootstrap).Assembly.Location));

        // All of them, so the rule is known to see each place it allows
        Assert.Equal(MayAsk.Order(StringComparer.Ordinal),
            Game.SelectMany(AskingMethods).Select(method => method.Type).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheRule_FindsEveryWayToAsk()
    {
        var found = AskingMethods(typeof(AbilityStoreRuleTests).Assembly.Location)
            .Where(method => method.Type == typeof(AbilityStoreRuleTests).FullName)
            .Select(method => method.Name)
            .ToHashSet();

        Assert.Contains(nameof(Asks.ByPattern), found);
        Assert.Contains(nameof(Asks.BySwitch), found);
        Assert.Contains(nameof(Asks.ByValue), found);
        Assert.Contains(nameof(Asks.AsAnObject), found);
        Assert.DoesNotContain(nameof(Asks.Not), found);
    }

    [Fact]
    public void ACharacter_HasNoMethodsOfASkillOrASpellAlone()
    {
        Assert.Empty(Characters.SelectMany(OfOneKind));
        Assert.Empty(Game.Select(file => Assembly.Load(Path.GetFileNameWithoutExtension(file)))
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(ExtensionsOfOneKind));

        Assert.Equal(["GetSkill", "Learned", "_known"], OfOneKind(typeof(TwoStores)).Order(StringComparer.Ordinal));
        Assert.Contains(nameof(OldAbilityNames.GetSkill), ExtensionsOfOneKind(typeof(OldAbilityNames)));
        Assert.Equal([nameof(GenericReceivers.SkillOfAny), nameof(GenericReceivers.SpellOfAnyLike)],
            ExtensionsOfOneKind(typeof(GenericReceivers)).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The methods that look inside an <see cref="AbilityId"/>, by the outermost type they are written in. A pattern and
    /// a switch read its value too, and boxing it lets a caller look later.
    /// </summary>
    private static List<(string Type, string Name)> AskingMethods(string file)
    {
        using var module = ModuleDefinition.ReadModule(file);
        return module.GetTypes()
            .SelectMany(type => type.Methods)
            .Where(method => method.HasBody && method.Body.Instructions.Any(LooksInside))
            .Select(method => (Outermost(method.DeclaringType).FullName, method.Name))
            .ToList();
    }

    private static bool LooksInside(Instruction instruction) => instruction.Operand switch
    {
        MethodReference { Name: "get_Value" or "get_HasValue" or "TryGetValue" } method =>
            method.DeclaringType.FullName == typeof(AbilityId).FullName || method.DeclaringType.Name == "IUnion",
        TypeReference type => instruction.OpCode == OpCodes.Box && type.FullName == typeof(AbilityId).FullName,
        _ => false
    };

    private static TypeDefinition Outermost(TypeDefinition type) =>
        type.DeclaringType is { } outer ? Outermost(outer) : type;

    private static IEnumerable<string> OfOneKind(System.Type type) =>
        type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static
                        | BindingFlags.DeclaredOnly)
            .Where(member => member switch
            {
                MethodInfo method => NamesOneKind(method),
                PropertyInfo property => NamesOneKind(property.Name) || IsOfOneKind(property.PropertyType),
                FieldInfo field => NamesOneKind(field.Name) || IsOfOneKind(field.FieldType),
                _ => false
            })
            .Select(member => member.Name);

    private static IEnumerable<string> ExtensionsOfOneKind(System.Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => method.IsDefined(typeof(ExtensionAttribute), false)
                             && IsCharacter(method.GetParameters()[0].ParameterType)
                             && NamesOneKind(method))
            .Select(method => method.Name);

    /// <summary>A character's type, or a type parameter that has to be one, also by way of another parameter.</summary>
    private static bool IsCharacter(System.Type type) =>
        Characters.Contains(type)
        || type.IsGenericParameter && type.GetGenericParameterConstraints().Any(IsCharacter);

    private static bool NamesOneKind(MethodInfo method) =>
        NamesOneKind(method.Name) || IsOfOneKind(method.ReturnType)
        || method.GetParameters().Any(parameter => IsOfOneKind(parameter.ParameterType));

    private static bool NamesOneKind(string name) =>
        name.Contains("Skill", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Spell", StringComparison.OrdinalIgnoreCase);

    /// <summary>A skill's or a spell's ID, or something made of one, such as a dictionary by it.</summary>
    private static bool IsOfOneKind(System.Type type) =>
        type == typeof(SkillId) || type == typeof(SpellId)
        || type.HasElementType && IsOfOneKind(type.GetElementType()!)
        || type.IsGenericType && type.GetGenericArguments().Any(IsOfOneKind);

    /// <summary>What the first rule is there to find, and one that only passes an ability on.</summary>
    private static class Asks
    {
        public static bool ByPattern(AbilityId ability) => ability is SkillId { Value: > 0 };

        public static int BySwitch(AbilityId ability) => ability switch
        {
            SpellId spell => spell.Value,
            _ => 0
        };

        public static bool ByValue(AbilityId ability) => ability.Value is SkillId;

        public static object AsAnObject(AbilityId ability) => ability;

        public static byte Not(ICombatant who, AbilityId ability) => who.GetProficiency(ability);
    }

    /// <summary>What the second rule is there to find.</summary>
    private sealed class TwoStores
    {
        private readonly Dictionary<SpellId, byte> _known = new();

        public byte GetSkill(int number) => (byte)(number + _known.Count);

        public void Learned(SpellId spell) => _known[spell] = 1;
    }
}

/// <summary>
/// Extensions of any character, for <see cref="AbilityStoreRuleTests"/> to find: the first two are of one kind, the
/// others of both kinds and of something that is no character. Extensions can't be in a nested class.
/// </summary>
internal static class GenericReceivers
{
    public static byte SkillOfAny<T>(this T who, SkillId id) where T : ICombatant => who.GetProficiency(id);

    public static byte SpellOfAnyLike<T, TBase>(this T who, TBase like, SpellId id)
        where T : TBase where TBase : ICombatant =>
        Math.Max(who.GetProficiency(id), like.GetProficiency(id));

    public static byte AbilityOfAny<T>(this T who, AbilityId id) where T : ICombatant => who.GetProficiency(id);

    public static bool IsSkillIn<T>(this T ids, SkillId id) where T : IEnumerable<SkillId> => ids.Contains(id);
}
