using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Characters;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Commands;

/// <summary>
/// Legacy do_quit (act.other.c): you can't quit in the middle of a fight. Quitting while dying is in
/// <see cref="DyingTests"/>.
/// </summary>
public sealed class QuitCommandTests : IDisposable
{
    private readonly BuffFixture _fixture = new();
    private readonly TestGame _game;
    private readonly TestConnection _connection;

    public QuitCommandTests()
    {
        _game = new TestGame(_fixture.World);
        _connection = _game.Connect(new PlayerState(1, "Tester", BuffFixture.Yard));
    }

    public void Dispose()
    {
        _connection.Dispose();
        _game.Dispose();
        _fixture.Dispose();
    }

    /// <summary>
    /// Any fight counts, also one where the player was knocked down (legacy only checks the position) or stunned.
    /// </summary>
    [Theory]
    [InlineData(Position.Fighting)]
    [InlineData(Position.Sitting)]
    [InlineData(Position.Stunned)]
    public async Task QuittingWhileFighting_IsRefused(Position position)
    {
        var player = _connection.Context.Player;
        player.Position = position;
        player.Fighting = new PlayerState(2, "Opponent", BuffFixture.Yard);

        var outcome = await _game.Type(_connection, "quit");

        Assert.Equal(CommandOutcome.Continue, outcome);
        Assert.Equal(new[] { "No way!  You're fighting for your life!" }, _connection.Lines());
    }

    [Theory]
    [InlineData(Position.Standing)]
    [InlineData(Position.Stunned)]
    public async Task QuittingOutsideAFight_SaysGoodbye(Position position)
    {
        _connection.Context.Player.Position = position;

        var outcome = await _game.Type(_connection, "quit");

        Assert.Equal(CommandOutcome.Disconnect, outcome);
        Assert.Equal(new[] { "Goodbye!" }, _connection.Lines());
    }
}
