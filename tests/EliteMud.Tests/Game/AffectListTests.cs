using EliteMud.Game;
using EliteMud.Tests.Spells;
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
        var armor = TestAffects.Armor(hours: 2);
        _affects.Add(armor);

        Assert.Empty(_affects.Tick());
        Assert.Equal(1, armor.DurationHours);
        Assert.Empty(_affects.Tick());
        Assert.Equal(0, armor.DurationHours);
        Assert.Same(armor, Assert.Single(_affects.All));

        Assert.Same(armor, Assert.Single(_affects.Tick()));
        Assert.Empty(_affects.All);
    }

    [Fact]
    public void Tick_ASpellsBonuses_ExpireTogether()
    {
        var bless = TestAffects.Bless(hours: 0);
        _affects.Add(bless);
        var armor = TestAffects.Armor(hours: 5);
        _affects.Add(armor);

        var expired = _affects.Tick();

        Assert.Same(bless, Assert.Single(expired));
        Assert.Same(armor, Assert.Single(_affects.All));
    }

    [Fact]
    public void Add_ReplacesTheEarlierAffectOfTheSameSource_AndKeepsTheRest()
    {
        var armor = TestAffects.Armor(hours: 5);
        _affects.Add(armor);
        _affects.Add(TestAffects.Bless(hours: 3));

        var again = TestAffects.Bless(hours: 6);
        _affects.Add(again);

        Assert.Equal([armor, again], _affects.All);
    }

    [Fact]
    public void Remove_TakesTheAffectOfThatSource()
    {
        var armor = TestAffects.Armor(hours: 5);
        _affects.Add(armor);
        _affects.Add(TestAffects.Bless(hours: 3));

        Assert.True(_affects.Remove(TestAffects.BlessSource));
        Assert.False(_affects.Remove(TestAffects.BlessSource));

        Assert.Same(armor, Assert.Single(_affects.All));
    }

    [Fact]
    public void RemoveAll_LeavesNone_AndNoneOfThemWearsOffLater()
    {
        _affects.Add(TestAffects.Armor(hours: 5));
        _affects.Add(TestAffects.Bless(hours: 0));

        _affects.RemoveAll();

        Assert.Empty(_affects.All);
        Assert.Empty(_affects.Tick());
    }
}
