using EliteMud.Application.Characters;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;
using Microsoft.Extensions.DependencyInjection;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What Runa finds and reads of things while she is blind (docs/intents/75-something-in-your-hands.md), with Thor beside her,
/// who sees. She carries two swords, a helmet, a torch and a bag, and wears a ring. A sword and an open portal are on the floor.
/// </summary>
public sealed class BlindAndThingsTests : IDisposable
{
    private const int Room = 1;
    private const int Arena = 2;
    private const int KeyId = 500;

    private static readonly AffectSource WhatBlinds = AffectSource.File(1);

    private readonly List<ObjectInstance> _floor = [];
    private readonly WorldState _world;
    private readonly List<IDisposable> _disposables = [];
    private readonly TestConnection _thor;
    private TestGame _game;
    private TestConnection _runa;
    private int _ids;

    public BlindAndThingsTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc",
                    [new ExitDefinition(Direction.North, Arena, null, ["gate"], ["IsDoor", "Closed"], KeyId)]),
                [Arena] = new(Arena, "Arena", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Room] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Room] = _floor },
            new List<ZoneDefinition>());
        _game = Track(new TestGame(_world));
        _runa = Track(_game.Connect(new PlayerState(1, "Runa", Room, level: 10, "warrior", "human", sex: Sex.Female)));
        _thor = Track(_game.Connect(new PlayerState(2, "Thor", Room, level: 10, "warrior", "human", sex: Sex.Male)));

        Carry(Runa, Item("sword", "a short sword", "Wield"));
        Carry(Runa, Item("sword", "a long sword", "Wield"));
        Carry(Runa, Item("helmet", "a helmet", "Head"));
        Carry(Runa, Item("torch", "a torch", "Hold"));
        Carry(Runa, Container("bag", "a bag"));
        Assert.True(Runa.Equip(Item("ring", "a ring", "Finger"), EquipmentSlot.FingerRight));
        _floor.Add(Item("sword", "a broad sword", "Wield"));
        _floor.Add(Portal());
        Blind();
    }

    private PlayerState Runa => _runa.Context.Player;

    private PlayerState Thor => _thor.Context.Player;

    /// <summary>The connections before the game, so the last first.</summary>
    public void Dispose()
    {
        for (var index = _disposables.Count - 1; index >= 0; index--)
        {
            _disposables[index].Dispose();
        }
    }

    // ===== 1 and 2. What she has =====

    [Fact]
    public async Task Inventory_ReadsTheSame_WithAFullBagAndWithNothing()
    {
        await Type("inventory", "You are carrying:", "      Nothing.");

        await _game.Type(_runa, "drop all");
        _runa.Lines();

        await Type("inventory", "You are carrying:", "      Nothing.");
    }

    [Fact]
    public async Task Equipment_HasARowForEachSlotSheUses()
    {
        await Type("equipment", "You are using:", Row("Finger", "Something."));

        await _game.Type(_runa, "wield sword");
        _runa.Lines();
        await Type("equipment", "You are using:", Row("Finger", "Something."), Row("Wielded", "Something."));

        await _game.Type(_runa, "remove all");
        _runa.Lines();
        await Type("equipment", "You are using:", " Nothing.");
    }

    // ===== 3, 6 and 12. A name =====

    /// <summary>
    /// Each command that takes a name has its row. Nothing has moved, and once she sees again the same line finds what she
    /// means.
    /// </summary>
    [Theory]
    [InlineData("get sword", "You don't see a sword here.")]
    [InlineData("get all.sword", "You don't see any swords here.")]
    [InlineData("get all", "There doesn't seem to be anything you can get here.")]
    [InlineData("get sword bag", "You don't have a bag.")]
    [InlineData("get all all.bag", "You can't seem to find any bags here.")]
    [InlineData("put sword bag", "You don't see a bag here.")]
    [InlineData("put all bag", "You don't see a bag here.")]
    [InlineData("drop sword", "You don't seem to have a sword.")]
    [InlineData("drop 2.sword", "You don't seem to have a 2.sword.")]
    [InlineData("drop all.sword", "You don't seem to have any swords.")]
    [InlineData("wear helmet", "You don't have that.")]
    [InlineData("wear all.helmet", "You don't have that.")]
    [InlineData("remove ring", "You're not wearing that.")]
    [InlineData("remove all.ring", "You're not wearing any ring.")]
    [InlineData("open bag", "I see no bag here.")]
    [InlineData("close bag", "I see no bag here.")]
    [InlineData("lock bag", "I see no bag here.")]
    [InlineData("unlock bag", "I see no bag here.")]
    [InlineData("enter circus", "There is no circus here that you can enter.")]
    [InlineData("activate circus", "You can't seem to activate the circus...")]
    public async Task WhatSheCantSee_SheCantFind_UntilSheSees(string typed, string read)
    {
        var (carried, worn, floor) = (Runa.Inventory.ToList(), Runa.Equipment.Values.ToList(), _floor.ToList());

        await Type(typed, read);

        Assert.Equal(carried, Runa.Inventory);
        Assert.Equal(worn, Runa.Equipment.Values);
        Assert.Equal(floor, _floor);
        Assert.Equal(Room, Runa.RoomId);
        Assert.Empty(_thor.Lines());

        Assert.True(Runa.RemoveAffect(WhatBlinds));
        await _game.Type(_runa, typed);

        var found = _runa.Lines();
        Assert.NotEmpty(found);
        Assert.DoesNotContain(read, found);
    }

    // ===== 4 and 11. All =====

    [Fact]
    public async Task DropAll_DropsWhatSheCantSee_AndThorReadsWhatItIs()
    {
        var carried = Runa.Inventory.ToList();

        await Type("drop all", Enumerable.Repeat("You drop something.", carried.Count).ToArray());

        Assert.Empty(Runa.Inventory);
        Assert.All(carried, thing => Assert.Contains(thing, _floor));
        Assert.Equal(carried.Select(thing => $"Runa drops {thing.Definition.ShortDescription}."), _thor.Lines());
    }

    [Fact]
    public async Task WearAll_AndRemoveAll_WorkTheSameWay()
    {
        await Type("wear all", "You wear something.");
        Assert.Equal("a helmet", Runa.Equipment[EquipmentSlot.Head].Definition.ShortDescription);
        Assert.Equal(["Runa wears a helmet."], _thor.Lines());

        await Type("remove all", "You stop using something.", "You stop using something.");
        Assert.Empty(Runa.Equipment);
    }

    // ===== 5. In her hands =====

    [Fact]
    public async Task WieldAndHold_FindWhatSheCantSee()
    {
        await Type("wield sword", "You wield something.");
        Assert.NotNull(Runa.Wielded());
        await Type("wield sword", "You're already wielding something.");

        await Type("hold torch", "You grab something.");
        Assert.True(Runa.Equipment.ContainsKey(EquipmentSlot.Hold));
        Assert.Equal(["Runa wields a long sword.", "Runa grabs a torch."], _thor.Lines());
    }

    // ===== 7. Doors =====

    [Fact]
    public async Task ADoor_AndItsKey_AreFoundAsBefore()
    {
        Carry(Runa, Item("key", "a key", id: KeyId));

        await Type("open north", "Ok.");
        await Type("close gate", "Ok.");
        await Type("lock north", "*Click*");
        await Type("open north", "It seems to be locked.");
        await Type("unlock north", "*Click*");
        await Type("open gate", "Ok.");
    }

    // ===== 8. What others do =====

    [Fact]
    public async Task OfWhatThorDoes_SheReadsSomething_OrNothingWhenItIsOnlySeen()
    {
        var chest = Container("chest", "a chest");
        chest.IsClosed = true;
        _floor.Add(chest);
        Carry(Thor, Item("dagger", "a dagger"));

        await _game.Type(_thor, "open chest");
        Assert.Equal(["Someone opens something."], _runa.Lines());

        await _game.Type(_thor, "drop dagger");
        Assert.Equal(["Ok.", "You drop a dagger."], _thor.Lines());
        Assert.Empty(_runa.Lines());
    }

    [Fact]
    public void APortalThatCloses_IsSomething()
    {
        _floor.Add(Portal(hours: 1));

        _game.PassPortalHour();

        Assert.Equal(["Something closes mysteriously."], _runa.Lines());
        Assert.Equal(["The circus entrance closes mysteriously."], _thor.Lines());
    }

    // ===== 13. Another reason =====

    /// <summary>Freya sees, but nobody sees the cloak.</summary>
    [Fact]
    public async Task AReasonOfTheThingsOwn_HidesOnlyThatThing()
    {
        var world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Room] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Room] = new() },
            new List<ZoneDefinition>());
        _game = Track(new TestGame(world, configure: services =>
            services.AddSingleton(new Sight([.. Sight.Standard.InOrder, new NobodySeesTheCloak()]))));
        _runa = Track(_game.Connect(new PlayerState(3, "Freya", Room, level: 10, "warrior", "human", sex: Sex.Female)));
        Carry(Runa, Item("sword", "a sword", "Wield"));
        Carry(Runa, Item("cloak", "a cloak", "About"));

        await Type("inventory", "You are carrying:", "     a sword");
        await Type("wear cloak", "You don't have that.");
        await Type("wear all", "You wear something.");
        await Type("wield sword", "You wield a sword.");
        await Type("equipment", "You are using:", Row("About Body", "Something."), Row("Wielded", "a sword"));
        await Type("remove cloak", "You're not wearing that.");
        await Type("remove sword", "You stop using a sword.");
        await Type("remove all", "You stop using something.");
        await Type("drop cloak", "You don't seem to have a cloak.");
        await _game.Type(_runa, "drop all");
        Assert.Equal(["You drop a sword.", "You drop something."], _runa.Lines().Order());

        await Type("get cloak", "You don't see a cloak here.");
        await Type("get all", "You get a sword.");
        Assert.Equal("a cloak", Assert.Single(world.GetObjectsInRoom(Room)).Definition.ShortDescription);
        await _game.Type(_runa, "look");
        Assert.DoesNotContain(_runa.Lines(), line => line.Contains("lies here"));
    }

    /// <summary>What one can't see on someone else isn't mentioned, where one's own reads "Something." As in legacy.</summary>
    [Theory]
    [InlineData("look")]
    [InlineData("examine")]
    public async Task LookingAtSomeone_LeavesOutWhatIsntSeen(string command)
    {
        var mob = new MobInstance(++_ids, RealWorld.State.MobDefinitions[544]);
        var world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Room] = [mob] },
            new Dictionary<int, List<ObjectInstance>> { [Room] = new() },
            new List<ZoneDefinition>());
        _game = Track(new TestGame(world, configure: services =>
            services.AddSingleton(new Sight([.. Sight.Standard.InOrder, new NobodySeesTheCloak()]))));
        var freya = Track(_game.Connect(new PlayerState(3, "Freya", Room, level: 10, "warrior", "human", sex: Sex.Female)));
        var odin = Track(_game.Connect(new PlayerState(4, "Odin", Room, level: 10, "warrior", "human", sex: Sex.Male)));
        foreach (var (name, who) in new (string, ICombatant)[] { ("halfling", mob), ("odin", odin.Context.Player) })
        {
            Equip(who, Item("cloak", "a cloak"), EquipmentSlot.About);
            await _game.Type(freya, $"{command} {name}");
            Assert.DoesNotContain(freya.Lines(), line => line.Contains("is using:") || line.Contains("cloak"));

            Equip(who, Item("sword", "a sword"), EquipmentSlot.Wield);
            Equip(who, Item("helmet", "a helmet"), EquipmentSlot.Head);
            await _game.Type(freya, $"{command} {name}");
            Assert.Equal(
                ["a helmet", "a sword"], freya.Lines().Where(line => line.StartsWith("  <")).Select(line => line[(line.IndexOf('>') + 2)..]));
        }
    }

    [Fact]
    public async Task BlindAndAsleep_SheReadsNothingOfWhatThorWears()
    {
        var odin = Track(_game.Connect(new PlayerState(5, "Odin", Room, level: 10, "warrior", "human", sex: Sex.Male)));
        odin.Context.Player.Equip(Item("helmet", "a helmet"), EquipmentSlot.Head);
        Blind();
        Runa.Position = Position.Sleeping;

        await _game.Type(_runa, "examine odin");

        Assert.DoesNotContain(_runa.Lines(), line => line.Contains("helmet") || line.Contains("is using:"));
    }

    private static void Equip(ICombatant who, ObjectInstance thing, EquipmentSlot slot) =>
        Assert.True(who is MobInstance mob ? mob.Equip(thing, slot) : ((PlayerState)who).Equip(thing, slot));

    private sealed class NobodySeesTheCloak : ISightRule
    {
        public bool CanSee(ICombatant viewer, ICombatant other) => true;

        public bool CanSee(ICombatant viewer, ObjectDefinition thing) => thing.Name != "cloak";
    }

    // ===== Helpers =====

    private async Task Type(string typed, params string[] read)
    {
        await _game.Type(_runa, typed);
        Assert.Equal(read, _runa.Lines());
    }

    private static string Row(string slot, string shown) => $"  <{slot.PadRight(15)}> {shown}";

    private void Blind() => Runa.AddAffect(new Affect
    {
        Source = WhatBlinds, Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

    private T Track<T>(T disposable) where T : IDisposable
    {
        _disposables.Add(disposable);
        return disposable;
    }

    private static void Carry(PlayerState who, ObjectInstance thing) => who.AddToInventory(thing);

    private ObjectInstance Item(string keyword, string shortDescription, string wearSlot = "Take", int? id = null) =>
        new(++_ids, new ObjectDefinition(
            id ?? _ids, keyword, shortDescription, "Something lies here.", "Desc", "Other", ["Take", wearSlot], [], null, [], 1,
            10, []));

    /// <summary>Open, with a lid and a keyhole.</summary>
    private ObjectInstance Container(string keyword, string shortDescription) =>
        new(++_ids, new ObjectDefinition(
            _ids, keyword, shortDescription, "A container lies here.", "Desc", "container", ["Take"], [],
            new ObjectDetails { Container = new ObjectContainer(100, new List<string> { "Closeable" }, KeyId, 0, 0, 0) },
            [], 1, 10, []));

    /// <summary>Open, to the arena.</summary>
    private ObjectInstance Portal(int hours = -1) =>
        new(++_ids, new ObjectDefinition(
            _ids, "circus entrance", "the circus entrance", "An entrance is here.", "Desc", "Portal", [], [], null,
            [Arena, 0, KeyId, -1, -1, hours], 0, 0, []));
}
