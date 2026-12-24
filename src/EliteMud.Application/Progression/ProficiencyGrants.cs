using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Progression;

/// <summary>What a grant changed: whose proficiency, and from what to what.</summary>
public sealed record ProficiencyGrant(string Player, byte Before, byte After);

/// <summary>
/// Sets how well a player in the game knows an ability, whatever their class, level or usual limit, and whether or not
/// it can be used. Learning and using it keep their own rules. Legacy: do_skillset, modify.c
/// </summary>
public sealed class ProficiencyGrants(IWorldState world, ILogger<ProficiencyGrants> log)
{
    /// <summary>
    /// Sets one proficiency, logs it and asks for a save, which the next tick does (legacy save_char). Null, with
    /// nothing changed, if no player of that name is in the game.
    /// </summary>
    /// <param name="player">The player's full name, whatever its case; they can be anywhere in the world</param>
    /// <param name="proficiency">From 0 to 100</param>
    /// <param name="by">Who does it, for the log</param>
    public ProficiencyGrant? Set(
        string player, AbilityIdentity<AbilityId> ability, byte proficiency, ICombatant by)
    {
        if (world.Population.FindPlayer(player) is not { } target)
        {
            return null;
        }

        var before = target.GetProficiency(ability.Id);
        target.SetProficiency(ability.Id, proficiency);
        target.SaveRequested = true;

        var after = target.GetProficiency(ability.Id);
        log.LogInformation("{Admin} set {Player}'s {Ability} from {Before}% to {After}%",
            by.Name, target.Name, ability.Slug, before, after);
        return new ProficiencyGrant(target.Name, before, after);
    }
}
