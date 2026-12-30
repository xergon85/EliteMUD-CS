using EliteMud.Application.Commands.Shared;
using EliteMud.Game;

namespace EliteMud.Server.Adapters.Commands.Portal;

/// <summary>
/// Finds portal objects in the player's room by keyword.
/// </summary>
internal static class PortalFinder
{
    // Legacy: LEVEL_DEITY and LEVEL_IMMORT in structs.h
    public const int DeityLevel = 110;
    public const int ImmortalLevel = 112;

    /// <summary>Only portals are counted, so "2.circus" is the second portal called that.</summary>
    public static ObjectInstance? FindPortal(ThingsAround around, string argument) =>
        ThingName.Parse(argument)?.OneIn(around.OnTheFloor.Where(obj => obj.Portal is not null).ToList());

    public static bool AnyObjectNamed(ThingsAround around, string argument) =>
        ThingName.Parse(argument)?.OneIn(around.OnTheFloor) is not null;
}
