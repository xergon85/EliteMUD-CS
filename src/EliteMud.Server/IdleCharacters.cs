using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>
/// What happens to a character nobody plays, with or without a connection: first to Limbo, out of any fight, and later
/// out of the game (legacy check_idling, limits.c:538-575). The count itself is <see cref="PlayerState.IdleHours"/>.
/// Under the <see cref="GameStateGate"/>.
/// </summary>
internal sealed class IdleCharacters(
    IWorldState world,
    ActMessenger act,
    ICharacterOutput output,
    Departures departures,
    ILogger<IdleCharacters> log)
{
    /// <summary>Where the idle leave the game from, and log in again.</summary>
    public const int TheVoid = 0;

    /// <summary>Where the idle wait for their player.</summary>
    public const int Limbo = 1;

    private const int HoursBeforeLimbo = 8;
    private const int HoursBeforeLeaving = 24;

    /// <summary>Legacy LEVEL_ADMIN: from here up nobody is moved or removed.</summary>
    private const int ExemptLevel = 115;

    /// <summary>One game hour for everyone in the world.</summary>
    public void PassHour()
    {
        foreach (var player in world.Population.Players.ToList())
        {
            try
            {
                PassHour(player);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "[Idle] Error during the idle hour of {Player}", player.Name);
            }
        }
    }

    /// <summary>A line the player typed is about to run: they aren't idle, and come back from Limbo first.</summary>
    public void Typed(PlayerState player)
    {
        player.StopIdling();
        if (player.RoomBeforeLimbo is not { } room)
        {
            return;
        }

        player.RoomBeforeLimbo = null;

        // Who left Limbo in another way, such as dying, stays where they went
        if (player.RoomId == Limbo)
        {
            world.Population.Move(player, room);
            act.ToNotChar(player, "$n has returned.");
        }
    }

    private void PassHour(PlayerState player)
    {
        player.PassIdleHour();

        // Out of Limbo without typing, and then not idle, such as attacked where they went: they can go there anew
        if (player.IdleHours <= HoursBeforeLimbo && player.RoomId != Limbo)
        {
            player.RoomBeforeLimbo = null;
        }

        if (player.Level >= ExemptLevel)
        {
            return;
        }

        // The dying stay until they are helped or dead: logging in again would have them standing
        if (player.IdleHours > HoursBeforeLeaving && !Dying.Is(player))
        {
            LeaveTheGame(player);
        }
        else if (player.IdleHours > HoursBeforeLimbo && player.RoomBeforeLimbo is null && CanBeMoved(player, Limbo))
        {
            GoToLimbo(player);
        }
    }

    private void GoToLimbo(PlayerState player)
    {
        act.ToNotChar(player, "$n disappears into the void.");
        output.SendLine(player, "You have been idle, and are pulled into a void.");
        world.Population.StopFightsOf(player);

        player.RoomBeforeLimbo = player.RoomId;
        world.Population.Move(player, Limbo);

        // Saved in Limbo, by the same tick: a save always has the room the character is in
        player.SaveRequested = true;
    }

    private void LeaveTheGame(PlayerState player)
    {
        log.LogInformation("[Idle] {Player} leaves the game after {Hours} idle hours", player.Name, player.IdleHours);
        if (CanBeMoved(player, TheVoid))
        {
            world.Population.Move(player, TheVoid);
        }

        player.RoomBeforeLimbo = null; // typing doesn't bring them back from here
        departures.Leave(player);
    }

    /// <summary>Nobody is moved out of a god room, as in legacy, nor to a room this world lacks.</summary>
    private bool CanBeMoved(PlayerState player, int room) =>
        world.World.Rooms.ContainsKey(room)
        && !world.World.GetRoom(player.RoomId).Flags.HasFlag(RoomFlags.GodRoom);
}
