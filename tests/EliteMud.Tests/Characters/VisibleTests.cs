using EliteMud.Application.Characters;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Combat;

namespace EliteMud.Tests.Characters;

/// <summary>
/// Who is there for one who looks (docs/intents/71-who-a-blind-character-can-see.md). Runa, Thor, an orc and a wolf are in the
/// yard, and Freya and a bat in the alley.
/// </summary>
public sealed class VisibleTests : MobFight
{
    private readonly PlayerState _runa = new(501, "Runa", Yard);
    private readonly PlayerState _thor = new(502, "Thor", Yard);
    private readonly PlayerState _freya = new(503, "Freya", Alley);
    private readonly MobInstance _orc;
    private readonly MobInstance _wolf;
    private readonly MobInstance _bat;
    private readonly Visible _visible;

    public VisibleTests()
    {
        World.Population.Enter(_runa, Yard);
        World.Population.Enter(_freya, Alley);
        World.Population.Enter(_thor, Yard);

        // Into the alley first, but the yard is the world's first room
        _bat = Enter(Definition("bat", "a bat", Bite));
        World.Population.Move(_bat, Alley);
        _wolf = Enter(Definition("wolf", "a wolf", Bite));
        _orc = Enter(Definition("orc", "an orc", Bite));
        _visible = new Visible(World, Sight.Standard);
    }

    [Fact]
    public void InTheRoom_APlayerAndAMobSeeEveryoneThere_ThemselvesToo()
    {
        foreach (var looker in new ICombatant[] { _runa, _orc })
        {
            var here = _visible.InRoom(looker);

            Assert.Equal(World.Population.PlayersIn(Yard), here.Players);
            Assert.Equal([_thor, _runa], here.Players);
            Assert.Equal(World.Population.MobsIn(Yard), here.Mobs);
            Assert.Equal(World.Population.CharactersIn(Yard), here.All);
        }
    }

    [Fact]
    public void InTheGame_APlayerAndAMobSeeEveryone_ThePlayersAsTheyEntered_AndTheMobsRoomByRoom()
    {
        foreach (var looker in new ICombatant[] { _runa, _orc })
        {
            var game = _visible.InGame(looker);

            Assert.Equal([_runa, _freya, _thor], game.Players);
            Assert.Equal([.. World.Population.MobsIn(Yard), _bat], game.Mobs);
            Assert.Equal([.. game.Mobs, .. game.Players], game.All);
        }
    }

    [Fact]
    public void ABlindPlayer_SeesOnlyThemselves()
    {
        Blind(_runa);

        foreach (var seen in new[] { _visible.InRoom(_runa), _visible.InGame(_runa) })
        {
            Assert.Equal([_runa], seen.Players);
            Assert.Empty(seen.Mobs);
            Assert.Equal([_runa], seen.All);
        }
    }

    [Fact]
    public void ABlindMob_SeesOnlyItself()
    {
        Blind(_orc);

        foreach (var seen in new[] { _visible.InRoom(_orc), _visible.InGame(_orc) })
        {
            Assert.Empty(seen.Players);
            Assert.Equal([_orc], seen.Mobs);
            Assert.Equal([_orc], seen.All);
        }
    }

    [Fact]
    public void AnotherRoom_CanBeLookedAt()
    {
        var there = _visible.InRoom(_orc, Alley);
        Assert.Equal([_freya], there.Players);
        Assert.Equal([_bat], there.Mobs);

        Blind(_orc);

        Assert.Empty(_visible.InRoom(_orc, Alley).All);
    }

    [Fact]
    public void AnotherReason_HidesOnlyWhomItIsAbout()
    {
        var visible = new Visible(World, new Sight([.. Sight.Standard.InOrder, new NobodySees(_wolf)]));

        Assert.Equal([_orc], visible.InRoom(_runa).Mobs);
        Assert.Equal([_orc, _bat], visible.InGame(_runa).Mobs);
        Assert.Contains(_wolf, visible.InRoom(_wolf).Mobs);
    }

    private static void Blind(ICombatant who) => who.AddAffect(new Affect
    {
        Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

    private sealed class NobodySees(ICombatant hidden) : ISightRule
    {
        public bool CanSee(ICombatant viewer, ICombatant other) => other != hidden;

        public bool CanSee(ICombatant viewer, ObjectDefinition thing) => true;
    }
}
