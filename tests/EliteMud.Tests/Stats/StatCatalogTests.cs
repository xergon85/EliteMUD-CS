using EliteMud.Application;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Stats;

/// <summary>
/// Only a modifiable stat takes a modifier, which the compiler checks; the catalog says the same by key, for content
/// checks to come, and tells an unknown key apart from a read-only stat.
/// </summary>
public sealed class StatCatalogTests
{
    [Fact]
    public void AModifier_CompilesForHitroll_AndNotForToHit()
    {
        const string hitroll = "class Use { object M() => new EliteMud.Application.Stats.StatModifier<EliteMud.Application.Stats.Hitroll>(3); }";
        const string toHit = "class Use { object M() => new EliteMud.Application.Stats.StatModifier<EliteMud.Application.Stats.ToHit>(3); }";

        Assert.Empty(StatCompilation.Of(("Modifier.cs", hitroll)).Errors);

        var error = Assert.Single(StatCompilation.Of(("Modifier.cs", toHit)).Errors);
        Assert.Equal("CS0311", error.Id); // ToHit isn't an IModifiableStat
        Assert.Contains("ToHit", error.GetMessage());
    }

    [Fact]
    public void TheCatalog_TellsModifiableFromReadOnly_AndKnownFromUnknown()
    {
        Assert.True(StatCatalog.Find("hitroll")!.Modifiable);
        Assert.True(StatCatalog.Find("strength")!.Modifiable);
        Assert.False(StatCatalog.Find("to_hit")!.Modifiable);
        Assert.Null(StatCatalog.Find("hitrol"));
    }

    [Fact]
    public void ALookup_AndATypedRead_AreTheSameStat()
    {
        var stats = new EffectiveStats(RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules);
        var player = new PlayerState(1, "Tester", 3001, level: 1, "warrior", "human", sex: 1) { Hitroll = 4 };

        Assert.Equal(new StatInfo(Hitroll.Key, typeof(Hitroll), Modifiable: true), StatCatalog.Find("hitroll"));
        Assert.Equal(new StatInfo(ToHit.Key, typeof(ToHit), Modifiable: false), StatCatalog.Find("to_hit"));
        Assert.Equal(new Effective<Hitroll>(4), stats.Read<Hitroll>(player));
        Assert.Equal(StatCatalog.All.Count, StatCatalog.All.Select(stat => stat.Key).Distinct().Count());
    }
}
