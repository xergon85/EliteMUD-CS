using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Estimates how hard a mob in the room would be to kill: its armor, its health and its level against the actor's.
/// Legacy: do_consider() in act.informative.c:2320-2411
/// </summary>
[Command("consider", Aliases = ["con"], DuringWait = true)]
public sealed class ConsiderCommand(Visible visible) : ICommand
{
    public void Run(CommandContext context)
    {
        var actor = context.Actor;
        var target = string.IsNullOrWhiteSpace(context.Argument)
            ? null
            : visible.InRoom(actor).Mobs.FirstOrDefault(mob =>
                mob.Definition.Name.Contains(context.Argument, StringComparison.OrdinalIgnoreCase));
        if (target == null)
        {
            context.Reply("Consider killing who?");
            return;
        }

        if (target.HitPoints <= 0)
        {
            context.Reply("I think it's dead already.");
            return;
        }

        // Lower AC is better, so this is victim - actor
        // Legacy: diff = GET_AC(victim) - GET_AC(ch)
        var acDiff = target.Definition.ArmorClass - actor.ArmorClass;
        context.Reply(GetArmorMessage(acDiff));

        // Legacy: diff = (int) (100 - GET_HIT(victim)*100/GET_HIT(ch))
        var hpDiff = 100 - (target.HitPoints * 100 / Math.Max(1, (int)actor.HitPoints));
        context.Reply(GetHealthMessage(hpDiff));

        // Legacy: diff = (combat_rating(victim) - combat_rating(ch))
        var ratingDiff = CalculateCombatRating(target) - CalculateCombatRating(actor);
        context.Reply(GetDifficultyMessage(ratingDiff));
    }

    /// <summary>
    /// Calculate combat rating for whoever considers.
    /// Legacy: combat_rating() in act.informative.c:2301-2317
    /// </summary>
    private int CalculateCombatRating(ICombatant actor)
    {
        // Use level (multi-class logic not implemented yet)
        // Legacy: rating = GET_LEVEL(ch)
        int rating = actor.Level;

        // Adjust by current HP percentage
        // Legacy: rating = (int)(rating * (float)GET_HIT(ch)/(float)GET_MAX_HIT(ch))
        rating = (int)(rating * (float)actor.HitPoints / (float)Math.Max(1, (int)actor.MaxHitPoints));

        return rating;
    }

    /// <summary>
    /// Calculate combat rating for the mob considered.
    /// Legacy: combat_rating() in act.informative.c:2301-2317
    /// </summary>
    private int CalculateCombatRating(MobInstance mob)
    {
        // For NPCs, use level
        // Legacy: if (IS_NPC(ch)) rating = GET_LEVEL(ch)
        int rating = mob.Definition.Level;

        // Adjust by current HP percentage
        rating = (int)(rating * (float)mob.HitPoints / (float)Math.Max(1, (int)mob.MaxHitPoints));

        return rating;
    }

    /// <summary>
    /// Get armor comparison message.
    /// Legacy: lines 2347-2361
    /// </summary>
    private string GetArmorMessage(int acDiff)
    {
        return acDiff switch
        {
            <= -140 => "Your victim is massively better protected than you.",
            <= -80 => "Your victim is well better armored than you!",
            <= -20 => "Your victim is better armored than you.",
            <= 30 => "Your victim is about evenly armored with you.",
            <= 90 => "Your victim lacks some of your protection.",
            <= 150 => "Your victim lacks much of your protection.",
            _ => "Your victim is grossly under armored compared to you."
        };
    }

    /// <summary>
    /// Get health comparison message.
    /// Legacy: lines 2364-2378
    /// </summary>
    private string GetHealthMessage(int hpDiff)
    {
        return hpDiff switch
        {
            <= -49 => "Your victim is massively healthier than you!",
            <= -29 => "Your victim is considerably healthier than you.",
            <= -9 => "Your victim is healthier than you.",
            <= 10 => "Your victim is about the same health as you.",
            <= 30 => "Your victim is not as healthy as you.",
            <= 50 => "Your victim lacks your vigor.",
            _ => "Your victim is puny in comparison."
        };
    }

    /// <summary>
    /// Get overall difficulty message based on combat rating difference.
    /// Legacy: lines 2381-2410
    /// </summary>
    private string GetDifficultyMessage(int ratingDiff)
    {
        return ratingDiff switch
        {
            <= -10 => "Now where did that chicken go?",
            <= -5 => "You could do it with a needle!",
            <= -2 => "Easy.",
            <= -1 => "Fairly easy.",
            0 => "The perfect match!",
            <= 1 => "You would need some luck!",
            <= 2 => "You would need a lot of luck!",
            <= 3 => "You would need a lot of luck and great equipment!",
            <= 5 => "Do you feel lucky, punk?",
            <= 10 => "Are you mad!?",
            <= 15 => "You ARE mad!",
            <= 20 => "Why not pretend you are dead instead?",
            <= 30 => "Your brain will be a nice decoration on the walls!",
            _ => "You are a very dumb player for even considering."
        };
    }
}
