using System.Text.RegularExpressions;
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
/// where they are and <see cref="ThingName"/> which are meant, so no command looks for a name by itself. And one place puts
/// a thing's name into a sentence (docs/intents/73-things-keep-their-own-article.md).
/// </summary>
public sealed class ThingRuleTests
{
    /// <summary>A thing's keywords: to find it, and for $o and $a in a text.</summary>
    private static readonly System.Type[] MayReadKeywords = [typeof(ThingName), typeof(ActMessageService)];

    private static readonly System.Type[] MayReadTheFloor = [typeof(ThingsAround)];

    /// <summary>To find things, and to count them all.</summary>
    private static readonly System.Type[] MayReadWhatIsCarried =
        [typeof(ThingsAround), typeof(ScoreCommand)];

    /// <summary>To find things, to list or count them all, and to ask what is in a slot or which slot something is in.</summary>
    private static readonly System.Type[] MayReadWhatIsWorn =
    [
        typeof(ThingsAround), typeof(Things), typeof(EquipmentCommand), typeof(ScoreCommand),
        typeof(WearHandler), typeof(WieldHandler), typeof(HoldHandler), typeof(RemoveHandler)
    ];

    /// <summary>What players see of a thing. A sentence takes it as $p or $P instead (<see cref="Answer"/>).</summary>
    private static readonly string[] MayReadShortDescriptions =
    [
        // Names it for one reader, for $p and $P, and in a row of what someone wears
        "Eyes.Name",

        // Lists of things
        "ObjectFormatter.FormatObjectList", "LookHandler.Handle",

        // Staff commands
        "LoadHandler.Handle", "SearchHandler.Handle", "WorldState.SearchObjects",

        // The log
        "GetHandler.LogLooting"
    ];

    /// <summary>
    /// Who looks through all there is (<see cref="Things.Around"/>), and why. Everyone else asks <see cref="Things.SeenBy"/>,
    /// or a blind character finds what they can't see.
    /// </summary>
    private static readonly Dictionary<string, string> MayLookThroughAllThereIs = new()
    {
        ["Things.Meant"] = "drop all, give all, wear all and remove all take what isn't seen too",
        ["WieldHandler.Handle"] = "do_wield asks nothing about sight",
        ["HoldHandler.Handle"] = "do_grab asks nothing about sight",
        ["LockCommandHandler.HasKey"] = "a key in their hands is enough",
        ["UnlockCommandHandler.HasKey"] = "a key in their hands is enough",
        ["ActivateCommandHandler.CanActivate"] = "a key in their hands is enough",
        ["ActivateCommandHandler.HandleAsync"] = "the refusal tells a name that is there from one that isn't"
    };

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

    /// <summary>In the whole of the two assemblies, method by method, since a class that lists things also has sentences.</summary>
    [Fact]
    public void NoCommand_PutsAThingsNameIntoASentenceByItself()
    {
        AssertCalledBy(MayReadShortDescriptions, "get_ShortDescription", typeof(ObjectDefinition));
        AssertCalledBy(["EquipmentCommand.Run", "LookHandler.WornRows"], nameof(Things.NameFor), typeof(Things));
    }

    /// <summary>docs/intents/75-something-in-your-hands.md. A new command that takes a name and isn't here can't forget it.</summary>
    [Fact]
    public void OnlyThese_LookThroughWhatIsntSeen()
    {
        AssertCalledBy(MayLookThroughAllThereIs.Keys, nameof(Things.Around), typeof(Things));
        AssertCalledBy(
            ["DropHandler.Handle", "GiveCommand.GiveThings", "WearHandler.Handle", "RemoveHandler.Handle"],
            nameof(Things.Meant), typeof(Things));
    }

    /// <summary>docs/intents/78-give-things-and-curses.md. A room's flag of that name is no text in the code.</summary>
    [Fact]
    public void OnlyIsCursed_ReadsNoDrop()
    {
        var readers = new[] { typeof(ObjectDefinition).Assembly, typeof(ThingName).Assembly, typeof(CommandRouter).Assembly }
            .SelectMany(ReadersOfNoDrop);

        Assert.Equal([(typeof(ObjectDefinition).FullName!, $"get_{nameof(ObjectDefinition.IsCursed)}")], readers);
    }

    /// <summary>All of them, so the rule is known to see each place it allows.</summary>
    private static void AssertCalledBy(IEnumerable<string> allowed, string member, System.Type of)
    {
        var callers = new[] { typeof(ThingName).Assembly, typeof(CommandRouter).Assembly }
            .SelectMany(assembly => CallersOf(assembly, member, [of]))
            .Select(caller => $"{caller.Type.Split('.')[^1]}.{caller.Method}")
            .Distinct();

        Assert.Equal(allowed.Order(StringComparer.Ordinal), callers.Order(StringComparer.Ordinal));
    }

    /// <summary>Everyone else asks <see cref="Coins.In"/>. The record's own generated members read it too.</summary>
    [Fact]
    public void OnlyCoins_ReadsHowManyThereAreInAThing()
    {
        var readers = new[] { typeof(Coins).Assembly, typeof(ThingName).Assembly, typeof(CommandRouter).Assembly }
            .SelectMany(assembly => CallersOf(assembly, $"get_{nameof(ObjectMoney.Amount)}", [typeof(ObjectMoney)]))
            .Select(caller => caller.Type)
            .Where(type => type != typeof(ObjectMoney).FullName)
            .Distinct();

        Assert.Equal([typeof(Coins).FullName!], readers);
    }

    [Fact]
    public void TheRule_FindsACommandThatDoes()
    {
        var tests = typeof(ThingRuleTests).Assembly;

        Assert.Contains(nameof(LooksByItself.ForAKeyword), Callers(tests, "get_Name", typeof(ObjectDefinition)));
        Assert.Contains(nameof(LooksByItself.OnTheFloor), Callers(tests, nameof(IWorldState.GetObjectsInRoom), Worlds));
        Assert.Contains(nameof(LooksByItself.InABag), Callers(tests, "get_Inventory", Characters));
        Assert.Contains(nameof(LooksByItself.OnABody), Callers(tests, "get_Equipment", Characters));

        var namers = Callers(tests, "get_ShortDescription", typeof(ObjectDefinition)).ToList();
        Assert.Contains(nameof(LooksByItself.InASentence), namers);
        Assert.Contains(nameof(LooksByItself.InALambda), namers);
        Assert.Contains(nameof(LooksByItself.InAnAsyncMethod), namers);

        Assert.Contains((typeof(ThingRuleTests).FullName!, nameof(LooksByItself.ForACurse)), ReadersOfNoDrop(tests));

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
        return MethodsWith(assembly, operand =>
            operand is MethodReference called && called.Name == member && declaring.Contains(called.DeclaringType.FullName));
    }

    /// <summary>The methods that have the flag's name in a text of its own, in any case.</summary>
    private static List<(string Type, string Method)> ReadersOfNoDrop(System.Reflection.Assembly assembly) =>
        MethodsWith(assembly, operand => operand is string text && text.Equals("NoDrop", StringComparison.OrdinalIgnoreCase));

    private static List<(string Type, string Method)> MethodsWith(
        System.Reflection.Assembly assembly, Func<object?, bool> operand)
    {
        using var module = ModuleDefinition.ReadModule(assembly.Location);
        return module.GetTypes()
            .SelectMany(type => type.Methods)
            .Where(method => method.HasBody && method.Body.Instructions.Any(instruction => operand(instruction.Operand)))
            .Select(method => (Outermost(method.DeclaringType).FullName, WrittenIn(method)))
            .ToList();
    }

    /// <summary>
    /// The method as it is in the code. The compiler puts a lambda, an async body and an iterator somewhere else, under a
    /// name that begins with the method's between angle brackets.
    /// </summary>
    private static string WrittenIn(MethodDefinition method)
    {
        var names = new List<string> { method.Name };
        for (var type = method.DeclaringType; type is not null; type = type.DeclaringType)
        {
            names.Add(type.Name);
        }

        return names.Select(name => Regex.Match(name, @"^<(\w+)>")).FirstOrDefault(match => match.Success)?.Groups[1].Value
            ?? method.Name;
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

        public static bool ForACurse(ObjectInstance thing) => thing.Definition.Flags.Contains("NODROP");

        public static string InASentence(ObjectInstance bag) => $"The {bag.Definition.ShortDescription} is closed.";

        public static IEnumerable<string> InALambda(IEnumerable<ObjectInstance> bags) =>
            bags.Select(bag => $"The {bag.Definition.ShortDescription} is closed.");

        public static async Task<string> InAnAsyncMethod(ObjectInstance bag)
        {
            await Task.Yield();
            return $"The {bag.Definition.ShortDescription} is closed.";
        }
    }
}
