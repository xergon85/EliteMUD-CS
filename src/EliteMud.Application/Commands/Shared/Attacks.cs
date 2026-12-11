using EliteMud.Application.Combat;
using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>How a typed command attacks someone: the attack rules first, then the strike or the reason why not.</summary>
public sealed class Attacks(AttackRules rules)
{
    /// <param name="strike">The attack itself, e.g. <see cref="KickSkillExecutor.Execute"/></param>
    public void Start(CommandContext context, ICombatant victim, Func<Attack, SkillResult> strike)
    {
        switch (Attack.Start(context.Actor, victim, rules))
        {
            case AttackAttempt.Allowed(var attack):
                context.Show(strike(attack).Messages);
                break;
            case AttackAttempt.Refused(var why):
                context.Reply(why);
                break;
        }
    }
}
