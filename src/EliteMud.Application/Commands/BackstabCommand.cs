using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Open a fight with a stab in someone's back (legacy do_backstab, act.offensive.c:205). Attacking is
/// <see cref="BackstabSkillExecutor"/>.
/// </summary>
[Command("backstab", Aliases = new[] { "bs" })]
public sealed class BackstabCommand(TargetFinder targets, AttackStarter attackStarter, BackstabSkillExecutor backstab)
    : ICommand
{
    public void Run(CommandContext context)
    {
        var actor = context.Actor;

        if (!backstab.IsAvailable)
        {
            context.Reply("The backstab skill isn't available right now.");
            return;
        }

        // Legacy checks the position before it looks for anyone, and the weapon after
        if (PositionCheck.WhyNot(actor, Position.Standing) is { } notStanding)
        {
            context.Reply(notStanding);
            return;
        }

        if (targets.Find(actor, context.Argument, Scope.Characters) is not Target.Character(var victim))
        {
            context.Reply("Backstab who?");
            return;
        }

        if (victim == actor)
        {
            context.Reply("How can you sneak up on yourself?");
            return;
        }

        if (backstab.WhyNot(actor) is { } reason)
        {
            context.Reply(reason);
            return;
        }

        attackStarter.Start(context, victim, backstab.Execute);
    }
}
