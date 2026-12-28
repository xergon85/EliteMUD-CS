using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// A crown, a sack and a halfling whose files write "The" and "A" with a capital: small inside a sentence and in a list,
/// and a capital where the line begins with them (docs/intents/63-deaths-and-misses-read-as-legacy.md).
/// </summary>
public sealed class ShortDescriptionTests : IDisposable
{
    private const int Room = 1;

    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _thor;
    private readonly ObjectInstance _crown = new(1, new ObjectDefinition(
        1, "crown", "The crown", "A crown lies here.", "Desc", "Other", ["Take"], [], null, [], 1, 10, []));
    private readonly ObjectInstance _sack = new(2, new ObjectDefinition(
        2, "sack", "A sack", "A sack lies here.", "Desc", "container", ["Take"], [],
        new ObjectDetails { Container = new ObjectContainer(100, new List<string>(), 0, 0, 0, 0) }, [], 1, 10, []));

    public ShortDescriptionTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Room] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Room] = new() },
            new List<ZoneDefinition>());
        _game = new TestGame(_world);
        _thor = _game.Connect(new PlayerState(1, "Thor", Room, level: 10, "warrior", "human", sex: Sex.Male));
        _thor.Context.Player.AddToInventory(_sack);
        _thor.Context.Player.AddToInventory(_crown);
    }

    public void Dispose()
    {
        _thor.Dispose();
        _game.Dispose();
    }

    [Fact]
    public async Task InsideASentence_TheArticleIsSmall()
    {
        using var runa = _game.Connect(new PlayerState(2, "Runa", Room, level: 10, "warrior", "human", sex: Sex.Female));

        await _game.Type(_thor, "drop crown");

        Assert.Equal(["You drop the crown."], _thor.Lines());
        Assert.Equal(["Thor drops the crown."], runa.Lines());
    }

    [Fact]
    public async Task InAList_TheArticleIsSmall()
    {
        await _game.Type(_thor, "inventory");

        Assert.Equal(["You are carrying:", "     the crown", "     a sack"], _thor.Lines());
    }

    [Theory]
    [InlineData("wear crown", "The crown cannot be worn.")]
    [InlineData("hold crown", "The crown cannot be held.")]
    [InlineData("wield crown", "The crown cannot be wielded.")]
    public async Task ALineThatBeginsWithAnObject_HasACapital(string typed, string read)
    {
        await _game.Type(_thor, typed);

        Assert.Equal([read], _thor.Lines());
    }

    [Fact]
    public async Task WhatIsInASack_HasACapitalForTheSack_AndNoneForItsContents()
    {
        await _game.Type(_thor, "put crown sack");
        await _game.Type(_thor, "look in sack");

        Assert.Equal(["You put the crown in a sack.", "A sack (carried):", "  the crown"], _thor.Lines());
    }

    [Fact]
    public async Task WhatAMobIsUsing_HasACapitalForTheMob_AndNoneForItsThings()
    {
        var halfling = Halfling();
        halfling.Equip(_crown, EquipmentSlot.Head);
        _world.Population.Enter(halfling, Room);

        await _game.Type(_thor, "look halfling");

        Assert.Equal(["Desc", "", "The halfling is using:", "  <worn on head> the crown"], _thor.Lines());
    }

    [Fact]
    public void AMobsCorpse_IsNamedWithASmallArticle()
    {
        var corpse = _world.CreateMobCorpse(Halfling(), Room);

        Assert.Equal("the corpse of the halfling", corpse.Definition.ShortDescription);
        Assert.Equal("The corpse of the halfling is lying here.", corpse.Definition.LongDescription);
    }

    private static MobInstance Halfling() => new(1, new MobDefinition(
        100, "halfling", "The halfling", "A halfling is here.", "Desc", 1, "Human", "None",
        new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
        new List<string>(), 10, 10, 0, new List<MobAttack>(), null));
}
