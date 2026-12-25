using System.Collections.Concurrent;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>
/// The players who are online, by <see cref="PlayerState.Id"/>, and the Telnet connection of each who has one. A player
/// is online from entering the game until their leaving is saved, so for a moment also when they are in no room, and also
/// without a connection, when they have lost their link. Only the server uses it: to send output
/// (<see cref="SessionCharacterOutput"/>), to show a player a room down their connection, and to know who is online when
/// someone enters or is deleted. Game code finds players through the population (#79), and so do the saves. Changed only
/// under the <see cref="GameStateGate"/>.
/// </summary>
internal sealed class ConnectionRegistry
{
    private readonly ConcurrentDictionary<PlayerState, ConnectionContext> _connections =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<int, PlayerState> _online = new();

    public IEnumerable<ConnectionContext> GetConnections() => _connections.Values;

    public int Count => _connections.Count;

    /// <summary>Gives the connection's player that connection, instead of the one they may have had.</summary>
    public void Add(ConnectionContext connection)
    {
        _connections[connection.Player] = connection;
        _online[connection.Player.Id] = connection.Player;
    }

    /// <summary>The connection's player goes offline, unless another connection has taken them over since.</summary>
    public void Remove(ConnectionContext connection)
    {
        if (_connections.TryRemove(KeyValuePair.Create(connection.Player, connection)))
        {
            _online.TryRemove(KeyValuePair.Create(connection.Player.Id, connection.Player));
        }
    }

    /// <summary>
    /// The connection's player has no connection any more but stays online, unless another connection has taken them over.
    /// </summary>
    public void LoseLink(ConnectionContext connection) =>
        _connections.TryRemove(KeyValuePair.Create(connection.Player, connection));

    /// <summary>The live character with that id, linkless or not, or null if they aren't online.</summary>
    public PlayerState? FindOnline(int characterId) => _online.GetValueOrDefault(characterId);

    /// <summary>The character's connection, or null for a mob or a player without one.</summary>
    public ConnectionContext? Find(ICombatant character) =>
        character is PlayerState player && _connections.TryGetValue(player, out var connection) ? connection : null;
}
