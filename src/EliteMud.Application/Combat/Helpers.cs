using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Combat;

/// <summary>
/// Who helps whom in a fight, and how they join: with an attack on their friend's opponent. A mob is helped by the mobs in
/// its room with <see cref="MobFlags.Helper"/> and an alignment near its own, and a player by nobody yet. Legacy:
/// autoassist(), fight.c:1566
/// </summary>
public sealed class Helpers(
    IWorldState world, AttackStarter attackStarter, TriggerOrBlow triggerOrBlow, ILogger<Helpers> log)
{
    /// <summary>The furthest a helper's alignment can be from its friend's.</summary>
    private const int NearInAlignment = 750;

    /// <summary>
    /// Those who help the fighter join one at a time. Each is asked anew, so nobody attacks an opponent the one before has
    /// killed or made flee. One that fails is logged, and the next has its turn.
    /// </summary>
    public async Task JoinAsync(ICombatant fighter, ShowMessages show)
    {
        if (fighter.Fighting is null)
        {
            return;
        }

        foreach (var helper in FriendsOf(fighter))
        {
            if (fighter.Fighting is not { } opponent)
            {
                return;
            }

            if (!CanJoin(helper))
            {
                continue;
            }

            try
            {
                await attackStarter.StartAsync(helper, opponent, attack => triggerOrBlow.Take(attack), show);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "[Combat] Error when {Helper} was joining a fight", helper.Name);
            }
        }
    }

    /// <summary>A list of its own, since an attack can take someone out of the room.</summary>
    private List<MobInstance> FriendsOf(ICombatant fighter) =>
        fighter is MobInstance
            ? world.Population.MobsIn(fighter.RoomId)
                .Where(mob => mob != fighter
                    && mob.Definition.ParsedFlags.HasFlag(MobFlags.Helper)
                    && Math.Abs(mob.Alignment - fighter.Alignment) <= NearInAlignment)
                .ToList()
            : [];

    /// <summary>Someone asleep joins too, as in legacy, but nobody who is stunned or worse.</summary>
    private static bool CanJoin(ICombatant helper) =>
        helper.Fighting is null && helper.CanAct() && helper.Position > Position.Stunned;
}
