using EliteMud.Game;

namespace EliteMud.Tests.Game;

/// <summary>
/// One character's affects, the same for players and mobs. A tick counts each down while it is 1 or more, and removes
/// it on the tick after it reached 0, as legacy affect_update (spell_parser.c:43).
/// </summary>
public sealed class AffectListTests
{
    private readonly AffectList _affects = new();

    [Fact]
    public void Tick_CountsDownToZero_AndRemovesTheAffectOnTheTickAfter()
    {
        var armor = Affect(AffectType.Armor, AffectLocation.ArmorClass, hours: 2);
        _affects.Add([armor]);

        Assert.Empty(_affects.Tick());
        Assert.Equal(1, armor.DurationHours);
        Assert.Empty(_affects.Tick());
        Assert.Equal(0, armor.DurationHours);
        Assert.Same(armor, Assert.Single(_affects.All));

        Assert.Same(armor, Assert.Single(_affects.Tick()));
        Assert.Empty(_affects.All);
    }

    [Fact]
    public void Tick_ASpellsAffects_ExpireTogether()
    {
        _affects.Add(Bless(hours: 0));
        var armor = Affect(AffectType.Armor, AffectLocation.ArmorClass, hours: 5);
        _affects.Add([armor]);

        var expired = _affects.Tick();

        Assert.Equal([AffectType.Bless, AffectType.Bless], expired.Select(affect => affect.Type));
        Assert.Same(armor, Assert.Single(_affects.All));
    }

    [Fact]
    public void Add_ReplacesTheEarlierAffectsOfTheSameTypes_AndKeepsTheRest()
    {
        var armor = Affect(AffectType.Armor, AffectLocation.ArmorClass, hours: 5);
        _affects.Add([armor]);
        _affects.Add(Bless(hours: 3));

        var again = Bless(hours: 6);
        _affects.Add(again);

        Assert.Equal([armor, again[0], again[1]], _affects.All);
    }

    [Fact]
    public void Remove_TakesEveryAffectOfThatType()
    {
        var armor = Affect(AffectType.Armor, AffectLocation.ArmorClass, hours: 5);
        _affects.Add([armor]);
        _affects.Add(Bless(hours: 3));

        Assert.True(_affects.Remove(AffectType.Bless));
        Assert.False(_affects.Remove(AffectType.Bless));

        Assert.Same(armor, Assert.Single(_affects.All));
    }

    private static Affect[] Bless(int hours) =>
    [
        Affect(AffectType.Bless, AffectLocation.Hitroll, hours),
        Affect(AffectType.Bless, AffectLocation.SavingMagic, hours)
    ];

    private static Affect Affect(AffectType type, AffectLocation location, int hours) =>
        new() { Type = type, Location = location, Modifier = 1, DurationHours = hours };
}
