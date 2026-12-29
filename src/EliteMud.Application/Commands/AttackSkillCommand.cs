using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Use a skill on someone by the word its file gives it (<see cref="AbilityIdentity{TId}.Command"/>): the character by
/// that name, or else whoever you're fighting (legacy do_kick, act.offensive.c:648). A skill for an opponent only takes no
/// name (do_disarm, act.offensive.c:797). There is one for each such skill, so it has no name of its own. Their position
/// and movement come before the name, as in legacy for every command (interpreter.c:935), and what the skill requires of
/// its user before the attack rules (do_backstab, act.offensive.c:205).
/// </summary>
public sealed class AttackSkillCommand(
    AttackSkills skills, TargetFinder targets, AttackStarter attackStarter, AbilityIdentity<SkillId> identity) : ICommand
{
    public void Run(CommandContext context)
    {
        var actor = context.Actor;
        if (skills.ForAttack(identity.Id) is not { } skill)
        {
            context.Reply($"The {identity.Name} skill isn't available right now.");
            return;
        }

        if (skill.WhyNotReady(actor) is { } notReady)
        {
            context.Reply(notReady);
            return;
        }

        var victim = !skill.OnlyOpponent
                     && targets.Find(actor, context.Argument, Scope.Characters) is Target.Character(var named)
            ? named
            : actor.Fighting;
        if (victim == null)
        {
            var word = identity.Command?.Word ?? identity.Name;
            context.Reply(skill.OnNobody ?? $"{char.ToUpperInvariant(word[0])}{word[1..]} who?");
            return;
        }

        if (victim == actor && skill.OnYourself is { } onYourself)
        {
            context.Reply(onYourself);
            return;
        }

        if (skill.WhyNot(actor) is { } reason)
        {
            context.Reply(reason);
            return;
        }

        attackStarter.Start(context, victim, skill.Use);
    }
}
