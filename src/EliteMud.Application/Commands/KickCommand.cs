using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;

namespace EliteMud.Application.Commands;

/// <summary>
/// Kick someone (legacy do_kick, act.offensive.c:648): the character by that name, or else whoever you're fighting.
/// Attacking is <see cref="KickSkillExecutor"/>.
/// </summary>
[Command("kick")]
public sealed class KickCommand(TargetFinder targets, AttackStarter attackStarter, KickSkillExecutor kick) : ICommand
{
    public void Run(CommandContext context)
    {
        var actor = context.Actor;
        if (!kick.IsAvailable)
        {
            context.Reply("The kick skill isn't available right now.");
            return;
        }

        var victim = targets.Find(actor, context.Argument, Scope.Characters) is Target.Character(var named)
            ? named
            : actor.Fighting;
        if (victim == null)
        {
            context.Reply("Kick who?");
            return;
        }

        attackStarter.Start(context, victim, kick.Use);
    }
}
