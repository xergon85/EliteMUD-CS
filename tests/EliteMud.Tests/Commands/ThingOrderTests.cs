using EliteMud.Tests.Spells;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Commands;

/// <summary>
/// "2.sword" is the second sword in the list Thor reads, wherever the swords are. Legacy: bubble_obj_to_list() and
/// obj_to_obj() in handler.c
/// </summary>
public sealed class ThingOrderTests : IDisposable
{
    private const int Room = 1;
    private const int LongSword = 10, ShortSword = 11, Helmet = 12, Sack = 13;

    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _thor;

    public ThingOrderTests()
    {
        ObjectDefinition[] kinds =
        [
            Kind(LongSword, "sword", "a long sword"), Kind(ShortSword, "sword", "a short sword"),
            Kind(Helmet, "helmet", "a helmet"),
            Kind(Sack, "sack", "a sack", "container") with
            {
                Details = new ObjectDetails { Container = new ObjectContainer(100, new List<string>(), 0, 0, 0, 0) }
            }
        ];
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            kinds.ToDictionary(kind => kind.Id),
            new Dictionary<int, List<MobInstance>> { [Room] = new() },
            new Dictionary<int, List<ObjectInstance>>(),
            new List<ZoneDefinition>());
        _game = new TestGame(_world);
        _thor = _game.Connect(new PlayerState(1, "Thor", Room, level: 10, "warrior", "human", sex: Sex.Male));
    }

    private PlayerState Thor => _thor.Context.Player;

    public void Dispose()
    {
        _thor.Dispose();
        _game.Dispose();
    }

    [Fact]
    public async Task InHisHands_ANewKindIsFirst_AndTheSameStayTogetherWhereTheyWere()
    {
        Carry(LongSword, Helmet, ShortSword, LongSword);

        await Type("inventory", "You are carrying:", "     a short sword", "     a helmet", "( 2) a long sword");
        await Type("drop 2.sword", "You drop a long sword.");
        await Type("drop sword", "You drop a short sword.");
        await Type("inventory", "You are carrying:", "     a helmet", "     a long sword");
    }

    [Fact]
    public async Task OnTheFloor_ItIsTheSame()
    {
        Carry(LongSword);
        await Type("drop sword", "You drop a long sword.");
        Carry(Helmet);
        await Type("drop helmet", "You drop a helmet.");
        Carry(ShortSword);
        await Type("drop sword", "You drop a short sword.");
        Carry(LongSword);
        await Type("drop sword", "You drop a long sword.");

        await _game.Type(_thor, "look");
        Assert.Equal(
            ["short sword", "helmet", "long sword", "long sword"],
            _thor.Lines().Where(line => line.Contains(" lies here.")).Select(line => line[(line.IndexOf("A ") + 2)..line.IndexOf(" lies")]));

        await Type("get 2.sword", "You get a long sword.");
        await Type("get sword", "You get a short sword.");
    }

    [Fact]
    public async Task InABag_TheNewestIsFirst_AlsoWhenTheSameIsThere()
    {
        Carry(Sack);
        foreach (var kind in new[] { LongSword, LongSword, ShortSword, LongSword })
        {
            Carry(kind);
            await Type("put sword sack", $"You put {_world.CreateObjectInstance(kind)!.Definition.ShortDescription} in a sack.");
        }

        await Type(
            "look in sack", "sack (carried) :", "     a long sword", "     a short sword", "( 2) a long sword");
        await Type("get 2.sword sack", "You get a short sword from a sack.");
        await Type("look in sack", "sack (carried) :", "( 3) a long sword");
    }

    /// <summary>What he wore, the last slot first, then his gold, and then what he carried. Legacy: fight.c:340-373</summary>
    [Fact]
    public async Task InHisCorpse_WhatHeCarriedKeepsItsOrder()
    {
        Carry(LongSword, Helmet, ShortSword);
        Thor.Equip(_world.CreateObjectInstance(ShortSword)!, EquipmentSlot.Wield);
        Thor.Equip(_world.CreateObjectInstance(Helmet)!, EquipmentSlot.Head);
        Thor.Purse.Hold(55);

        _world.CreatePlayerCorpse(Thor, Room);

        await Type(
            "look in corpse", "corpse (here) :", "     a short sword", "     a helmet", "     a small pile of gold coins",
            "     a short sword", "     a helmet", "     a long sword");
    }

    [Fact]
    public void LoggingOutAndIn_ChangesNothing()
    {
        Carry(LongSword, Helmet, Sack, LongSword, ShortSword);
        var sack = Thor.Inventory.Single(thing => thing.Definition.Id == Sack);
        foreach (var kind in new[] { LongSword, Helmet, LongSword, ShortSword })
        {
            sack.AddItem(_world.CreateObjectInstance(kind)!);
        }

        var saved = new Character { Name = "Thor", CharacterClass = "warrior", Race = "human", Level = 10 };
        CharacterMapper.UpdateCharacterFromPlayerState(saved, Thor);
        var loaded = CharacterMapper.ToPlayerState(saved, _world, TestAffects.Definitions, NullLogger.Instance);

        Assert.Equal([ShortSword, Sack, Helmet, LongSword, LongSword], Kinds(loaded.Inventory));
        Assert.Equal(Kinds(Thor.Inventory), Kinds(loaded.Inventory));
        Assert.Equal(
            [ShortSword, LongSword, Helmet, LongSword],
            Kinds(loaded.Inventory.Single(thing => thing.Definition.Id == Sack).Contents));
    }

    private static IEnumerable<int> Kinds(IEnumerable<ObjectInstance> things) => things.Select(thing => thing.Definition.Id);

    private void Carry(params int[] kinds)
    {
        foreach (var kind in kinds)
        {
            Thor.AddToInventory(_world.CreateObjectInstance(kind)!);
        }
    }

    private async Task Type(string typed, params string[] read)
    {
        await _game.Type(_thor, typed);
        Assert.Equal(read, _thor.Lines());
    }

    private static ObjectDefinition Kind(int id, string keywords, string shortDescription, string type = "Other") => new(
        id, keywords, shortDescription, $"A {shortDescription[2..]} lies here.", "Desc", type, ["Take"], [], null, [], 1, 10, []);
}
