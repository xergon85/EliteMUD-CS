using EliteMud.Application.Commands;
using EliteMud.Application.Commands.Hold;
using EliteMud.Application.Commands.Look;
using EliteMud.Application.Commands.Remove;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Commands.Wear;
using EliteMud.Application.Commands.Wield;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;
using Mono.Cecil;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// One place finds the things a player names (docs/intents/72-one-place-finds-things.md): <see cref="ThingsAround"/> says
/// where they are and <see cref="ThingName"/> which are meant, so no command looks for a name by itself.
/// </summary>
public sealed class ThingRuleTests
{
    /// <summary>A thing's keywords: to find it, and for $o and $a in a text.</summary>
    private static readonly System.Type[] MayReadKeywords = [typeof(ThingName), typeof(ActMessageService)];

    private static readonly System.Type[] MayReadTheFloor = [typeof(ThingsAround)];

    /// <summary>To find things, and to list or count them all.</summary>
    private static readonly System.Type[] MayReadWhatIsCarried =
        [typeof(ThingsAround), typeof(InventoryCommand), typeof(ScoreCommand)];

    /// <summary>To find things, to list or count them all, and to ask what is in a slot or which slot something is in.</summary>
    private static readonly System.Type[] MayReadWhatIsWorn =
    [
        typeof(ThingsAround), typeof(EquipmentCommand), typeof(ScoreCommand), typeof(LookHandler),
        typeof(WearHandler), typeof(WieldHandler), typeof(HoldHandler), typeof(RemoveHandler)
    ];

    private static readonly System.Type[] Characters = [typeof(ICombatant), typeof(PlayerState), typeof(MobInstance)];

    private static readonly System.Type[] Worlds = [typeof(IWorldState), typeof(WorldState)];

    [Fact]
    public void NoCommand_LooksForANameByItself()
    {
        // All of them, so the rule is known to see each place it allows
        AssertReadBy(MayReadKeywords, "get_Name", typeof(ObjectDefinition));
        AssertReadBy(MayReadTheFloor, nameof(IWorldState.GetObjectsInRoom), Worlds);
        AssertReadBy(MayReadWhatIsCarried, "get_Inventory", Characters);
        AssertReadBy(MayReadWhatIsWorn, "get_Equipment", Characters);
    }

    [Fact]
    public void TheRule_FindsACommandThatDoes()
    {
        var tests = typeof(ThingRuleTests).Assembly;

        Assert.Contains(nameof(LooksByItself.ForAKeyword), Callers(tests, "get_Name", typeof(ObjectDefinition)));
        Assert.Contains(nameof(LooksByItself.OnTheFloor), Callers(tests, nameof(IWorldState.GetObjectsInRoom), Worlds));
        Assert.Contains(nameof(LooksByItself.InABag), Callers(tests, "get_Inventory", Characters));
        Assert.Contains(nameof(LooksByItself.OnABody), Callers(tests, "get_Equipment", Characters));

        static IEnumerable<string> Callers(System.Reflection.Assembly assembly, string member, params System.Type[] of) =>
            CallersOf(assembly, member, of)
                .Where(caller => caller.Type == typeof(ThingRuleTests).FullName)
                .Select(caller => caller.Method);
    }

    private static void AssertReadBy(System.Type[] allowed, string member, params System.Type[] of)
    {
        var readers = new[] { typeof(ThingName).Assembly, typeof(CommandRouter).Assembly }
            .SelectMany(assembly => CallersOf(assembly, member, of))
            .Select(caller => caller.Type)
            .Where(type => type.StartsWith("EliteMud.Application.Commands.", StringComparison.Ordinal)
                           || type.StartsWith("EliteMud.Server.Adapters.Commands.", StringComparison.Ordinal))
            .Distinct();

        Assert.Equal(
            allowed.Select(type => type.FullName!).Order(StringComparer.Ordinal), readers.Order(StringComparer.Ordinal));
    }

    /// <summary>The methods that call it, lambdas included, by the outermost type they are written in.</summary>
    private static List<(string Type, string Method)> CallersOf(
        System.Reflection.Assembly assembly, string member, System.Type[] of)
    {
        var declaring = of.Select(type => type.FullName).ToHashSet();
        using var module = ModuleDefinition.ReadModule(assembly.Location);
        return module.GetTypes()
            .SelectMany(type => type.Methods)
            .Where(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                instruction.Operand is MethodReference called
                && called.Name == member && declaring.Contains(called.DeclaringType.FullName)))
            .Select(method => (Outermost(method.DeclaringType).FullName, method.Name))
            .ToList();
    }

    private static TypeDefinition Outermost(TypeDefinition type) =>
        type.DeclaringType is { } outer ? Outermost(outer) : type;

    /// <summary>What the rule is there to find.</summary>
    private static class LooksByItself
    {
        public static bool ForAKeyword(ObjectInstance thing, string name) => thing.Definition.Name.Contains(name);

        public static int OnTheFloor(IWorldState world, PlayerState player) => world.GetObjectsInRoom(player.RoomId).Count;

        public static int InABag(PlayerState player) => player.Inventory.Count;

        public static int OnABody(ICombatant who) => who.Equipment.Count;
    }
}
