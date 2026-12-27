using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Tests.Game;

/// <summary>Waiting is the same for a player and a mob (docs/intents/55-triggers.md).</summary>
public class WaitTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWait_AddsUp_AndIsOverAfterThatManyRounds(bool mob)
    {
        var body = mob ? Mob() : (ICombatant)new PlayerState(1, "Thor", 1);
        Assert.True(body.CanAct());

        body.Wait(2);
        body.Wait(1);
        Assert.Equal(3, body.WaitState);

        for (var left = 2; left >= 0; left--)
        {
            Assert.False(body.CanAct());
            body.DecrementWaitState();
            Assert.Equal(left, body.WaitState);
        }

        Assert.True(body.CanAct());
        body.DecrementWaitState();
        Assert.Equal(0, body.WaitState);
    }

    private static MobInstance Mob() => new(1, new MobDefinition(
        100, "guard", "an elite guard", "A guard is here.", "Desc", 10, "Human", "None",
        new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
        new List<string>(), 10, 100, 0, [], null));
}
