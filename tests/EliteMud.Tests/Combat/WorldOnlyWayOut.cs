using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Tests.Combat;

/// <summary>For a fight without a server: the dead leave the world, and there is nothing to save or to close.</summary>
internal sealed class WorldOnlyWayOut(IWorldState world) : IWayOut
{
    public void LeaveDead(PlayerState player) => world.Population.Leave(player);
}
