using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;

namespace EliteMud.Application.Commands;

/// <summary>
/// Start a fight with someone (legacy do_hit, act.offensive.c:125). Attacking is <see cref="MeleeAttackExecutor"/>.
/// </summary>
[Command("kill", Aliases = new[] { "k", "hit" })]
public sealed class KillCommand(TargetFinder targets, Attacks attacks, MeleeAttackExecutor melee) : ICommand
{
    public void Run(CommandContext context)
    {
        var actor = context.Actor;
        if (context.Argument.Length == 0)
        {
            context.Reply("Who do you want to target?");
            return;
        }

        if (targets.Find(actor, context.Argument, Scope.Characters) is not Target.Character(var victim))
        {
            context.Reply($"You don't see '{context.Argument}' here.");
            return;
        }

        if (victim == actor)
        {
            context.Reply("You hit yourself...OUCH!");
            context.Act.ToNotChar(actor, "$n hits $mself, and says OUCH!");
            return;
        }

        attacks.Start(context, victim, melee.Execute);
    }
}
