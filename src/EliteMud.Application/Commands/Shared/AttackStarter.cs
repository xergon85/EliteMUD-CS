using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>
/// Starts an attack on someone if the rules allow it, and shows what came of it. What the attack is, such as a kick, a
/// spell or a <see cref="TriggerOrBlow"/>, is up to the caller.
/// </summary>
public sealed class AttackStarter(AttackRules rules, Sight sight)
{
    /// <summary>A typed command's attack. When the rules are against it, the one who typed is told why.</summary>
    /// <param name="strike">The attack itself, e.g. <see cref="IAttackSkill.Use"/></param>
    public void Start(CommandContext context, ICombatant victim, Func<Attack, SkillResult> strike)
    {
        switch (Attack.Start(context.Actor, victim, rules, sight))
        {
            case AttackAttempt.Allowed(var attack):
                context.Show(strike(attack).Messages);
                break;
            case AttackAttempt.Refused(var why):
                context.Reply(why);
                break;
        }
    }

    /// <summary>An attack nobody typed. When the rules are against it, nothing happens and nobody is told.</summary>
    /// <param name="strike">The attack itself, e.g. <see cref="TriggerOrBlow.Take"/></param>
    /// <returns>Whether the rules let it through</returns>
    public async Task<bool> StartAsync(
        ICombatant attacker, ICombatant victim, Func<Attack, SkillResult> strike, ShowMessages show)
    {
        if (Attack.Start(attacker, victim, rules, sight) is not AttackAttempt.Allowed(var attack))
        {
            return false;
        }

        await show(strike(attack).Messages, attacker);
        return true;
    }
}
