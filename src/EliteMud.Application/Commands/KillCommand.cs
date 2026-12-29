using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Start a fight with someone (legacy do_hit, act.offensive.c:125) with an attack like any other of the fight
/// (<see cref="TriggerOrBlow"/>), and then wait a round.
/// </summary>
[Command("kill", Aliases = new[] { "k", "hit" })]
public sealed class KillCommand(TargetFinder targets, AttackStarter attackStarter, TriggerOrBlow triggerOrBlow)
    : ICommand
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
            context.Act.RoomIsTold(actor, "$n hits $mself, and says OUCH!");
            return;
        }

        attackStarter.Start(context, victim, Strike);
    }

    private SkillResult Strike(Attack attack)
    {
        var attacker = attack.Attacker;
        if (attacker.Position < Position.Fighting)
        {
            return SkillResult.Failed("You can't attack while sitting down!");
        }

        // In a fight the combat rounds do the hitting
        if (attacker.Fighting != null)
        {
            return SkillResult.Failed("You do the best you can!");
        }

        try
        {
            return triggerOrBlow.Take(attack);
        }
        finally
        {
            // After the attack, so that it doesn't stop a trigger in it, and whatever came of it
            attacker.Wait(CombatConstants.WaitStates.Kill);
        }
    }
}
