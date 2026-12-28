using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>
/// Who fights whom is a reference to the opponent (legacy ch->specials.fighting), for players and mobs alike (#62).
/// </summary>
public class FightingTests
{
    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");

    private readonly CombatCalculator _calculator;
    private readonly PlayerState _player = new(1, "Tester", 3001, level: 10, "warrior", "human", sex: Sex.Male);
    private readonly MobInstance _mob;

    public FightingTests()
    {
        var formulas = new FormulaEvaluator();
        var metadata = new SkillMetadataRegistry(ContentLoader.LoadSkills(Content));
        _calculator = new CombatCalculator(new DodgeSkill(metadata, formulas), new ParrySkill(metadata, formulas));
        _mob = new MobInstance(1, new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 10, 0, new List<MobAttack>(), null));
    }

    [Fact]
    public void APlayer_StartsFighting_InTheFightingPosition()
    {
        _player.Position = Position.Resting;

        _calculator.SetFighting(_player, _mob);

        Assert.Same(_mob, _player.Fighting);
        Assert.Equal(Position.Fighting, _player.Position);
    }

    [Theory]
    [InlineData(Position.Stunned)]
    [InlineData(Position.Incapacitated)]
    [InlineData(Position.MortallyWounded)]
    public void APlayerWhoIsStunnedOrWorse_StaysDown_WhenAFightStarts(Position position)
    {
        _player.Position = position;

        _calculator.SetFighting(_player, _mob);

        Assert.Same(_mob, _player.Fighting);
        Assert.Equal(position, _player.Position);
    }

    [Fact]
    public void AMob_StartsFighting_InItsOwnPosition()
    {
        _calculator.SetFighting(_mob, _player);

        Assert.Same(_player, _mob.Fighting);
        Assert.Equal(Position.Standing, _mob.Position); // legacy set_fighting only moves players
    }

    [Fact]
    public void StartingASecondFight_IsAMistake()
    {
        _calculator.SetFighting(_player, _mob);

        Assert.Throws<InvalidOperationException>(() => _calculator.SetFighting(_player, _mob));
    }

    /// <summary>Going from nobody to someone is joining. Another opponent keeps the place, and a new fight is a new one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhoeverJoinsLater_HasAHigherNumber_AndKeepsItWithAnotherOpponent(bool isMob)
    {
        ICombatant body = isMob ? _mob : _player;
        ICombatant other = isMob ? _player : _mob;
        body.Fighting = other;
        other.Fighting = body;
        var joined = body.JoinedFight;
        Assert.True(other.JoinedFight > joined);

        body.Fighting = new MobInstance(2, _mob.Definition);
        Assert.Equal(joined, body.JoinedFight);

        body.Fighting = null;
        body.Fighting = other;
        Assert.True(body.JoinedFight > other.JoinedFight);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PassesToLose_AddUp_AndAreGoneWhenTheFightEnds(bool isMob)
    {
        ICombatant body = isMob ? _mob : _player;
        ICombatant other = isMob ? _player : _mob;
        body.LosePasses(1);
        Assert.False(body.TakeLostPass()); // in no fight, so there was nothing to lose

        body.Fighting = other;
        body.LosePasses(1);
        body.LosePasses(1);
        Assert.True(body.TakeLostPass());
        Assert.True(body.TakeLostPass());
        Assert.False(body.TakeLostPass());

        body.LosePasses(1);
        CombatCalculator.StopFighting(body);
        body.Fighting = other;
        Assert.False(body.TakeLostPass());
    }

    [Fact]
    public void StoppingAFight_StandsUp()
    {
        _calculator.SetFighting(_player, _mob);

        CombatCalculator.StopFighting(_player);

        Assert.Null(_player.Fighting);
        Assert.Equal(Position.Standing, _player.Position);
    }

    /// <summary>Legacy stop_fighting stands everyone up: someone bashed down gets up when the fight ends.</summary>
    [Fact]
    public void StoppingAFight_StandsUpAMobThatWasKnockedDown()
    {
        _calculator.SetFighting(_mob, _player);
        _mob.Position = Position.Sitting;

        CombatCalculator.StopFighting(_mob);

        Assert.Equal(Position.Standing, _mob.Position);
    }

    [Theory]
    [InlineData(Position.Stunned)]
    [InlineData(Position.Incapacitated)]
    [InlineData(Position.MortallyWounded)]
    public void StoppingAFight_LeavesTheDyingDown(Position position)
    {
        _calculator.SetFighting(_player, _mob);
        _player.Position = position;
        _player.HitPoints = 0;

        CombatCalculator.StopFighting(_player);

        Assert.Equal(position, _player.Position);
    }

    /// <summary>Someone knocked down to stunned, and not by their hit points, stands up with the fight.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StoppingAFight_StandsUpTheStunnedWithHitPointsLeft(bool isMob)
    {
        ICombatant body = isMob ? _mob : _player;
        _player.HitPoints = 1;
        body.Fighting = isMob ? _player : _mob;
        body.Position = Position.Stunned;

        CombatCalculator.StopFighting(body);

        Assert.Equal(Position.Standing, body.Position);
    }

    /// <summary>
    /// When someone leaves (flees, quits), everyone fighting them stops, players and mobs alike; other fights go on
    /// (legacy extract_char).
    /// </summary>
    [Fact]
    public void WhenSomeoneLeaves_EveryoneFightingThemStops_AndNoOtherFights()
    {
        var other = new PlayerState(2, "Other", 3001, level: 10, "warrior", "human", sex: Sex.Male);
        var bystander = new PlayerState(3, "Bystander", 3001, level: 10, "warrior", "human", sex: Sex.Male);
        var otherMob = new MobInstance(2, _mob.Definition);
        _calculator.SetFighting(other, _player);
        _calculator.SetFighting(_mob, _player);
        _calculator.SetFighting(bystander, otherMob);

        CombatCalculator.StopEveryoneFighting(_player, new ICombatant[] { other, bystander, _mob, otherMob });

        Assert.Null(other.Fighting);
        Assert.Equal(Position.Standing, other.Position);
        Assert.Null(_mob.Fighting);
        Assert.Same(otherMob, bystander.Fighting);
    }
}
