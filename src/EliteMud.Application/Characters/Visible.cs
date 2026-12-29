using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Characters;

/// <summary>
/// Who is there for one who looks, a player or a mob: only those they can see. Whoever looks for someone asks here, and
/// chooses among them by their own rules: how a name is matched, in which order and who is preferred.
/// </summary>
public sealed class Visible(IWorldState world, Sight sight)
{
    /// <summary>In the room they are in.</summary>
    public VisibleCharacters InRoom(ICombatant looker) => InRoom(looker, looker.RoomId);

    /// <summary>In that room, whether or not they are in it themselves.</summary>
    public VisibleCharacters InRoom(ICombatant looker, int roomId) => new(
        sight.Of(looker), world.Population.PlayersIn(roomId), world.Population.MobsIn(roomId));

    /// <summary>In the whole game: the players in the order they entered, and the mobs room by room, in the world's order.</summary>
    public VisibleCharacters InGame(ICombatant looker) => new(
        sight.Of(looker), world.Population.Players,
        world.World.Rooms.Keys.SelectMany(roomId => world.Population.MobsIn(roomId)));
}

/// <summary>
/// The characters somewhere whom one who looks can see, themselves included. They are looked at as they are gone through, so
/// go through them at once and never keep them.
/// </summary>
public sealed class VisibleCharacters
{
    internal VisibleCharacters(Eyes eyes, IEnumerable<PlayerState> players, IEnumerable<MobInstance> mobs)
    {
        Players = players.Where(player => eyes.See(player));
        Mobs = mobs.Where(mob => eyes.See(mob));
    }

    public IEnumerable<PlayerState> Players { get; }

    public IEnumerable<MobInstance> Mobs { get; }

    /// <summary>All of them: the mobs, then the players.</summary>
    public IEnumerable<ICombatant> All => Mobs.Concat<ICombatant>(Players);
}
