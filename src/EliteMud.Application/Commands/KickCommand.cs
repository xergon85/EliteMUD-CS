using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;

namespace EliteMud.Application.Commands;

/// <summary>
/// Kick someone (legacy do_kick, act.offensive.c:648): the character by that name, or else whoever you're fighting.
/// Attacking is <see cref="KickSkillExecutor"/>.
/// </summary>
[Command("kick")]
public sealed class KickCommand(TargetFinder targets, AttackRules rules, KickSkillExecutor kick) : ICommand
{
    public void Run(CommandContext context)
    {
        var actor = context.Actor;
        var victim = targets.Find(actor, context.Argument, Scope.Characters) is Target.Character(var named)
            ? named
            : actor.Fighting;
        if (victim == null)
        {
            context.Reply("Kick who?");
            return;
        }

        switch (Attack.Start(actor, victim, rules))
        {
            case AttackAttempt.Allowed(var attack):
                context.Show(kick.Execute(attack).Messages);
                break;
            case AttackAttempt.Refused(var why):
                context.Reply(why);
                break;
        }
    }
}
