using EliteMud.Application.Commands;
using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Combat.DamageSteps;

/// <summary>
/// A player hurt below their wimpy level flees right away, inside the hit (legacy damage() calls do_flee,
/// fight.c:995), so the attacker's next attack finds them gone. The flee's lines join the hit's messages, then the
/// victim sees the room they fled to. Someone on the ground is told that they can't, and stays. Not for hurting
/// yourself (legacy victim != ch).
/// </summary>
public sealed class Wimpy : IDamageStep
{
    private readonly FleeCommand _flee;

    public Wimpy(FleeCommand flee)
    {
        _flee = flee;
    }

    public void Apply(DamageContext context)
    {
        if (context.SelfInflicted
            || context.Victim is not PlayerState victim
            || victim.Position <= Position.Stunned
            || victim.HitPoints >= victim.WimpyLevel)
        {
            return;
        }

        var messages = context.Messages;
        messages.Add(new SkillMessage(SkillMessageTarget.Victim, "You wimp out, and attempt to flee!", victim));

        if (FleeCommand.WhyNot(victim) is { } reason)
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Victim, reason, victim));
            return;
        }

        var roomId = victim.RoomId;
        var result = _flee.AttemptFlee(victim, roomId);
        if (!result.Success)
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Victim, "PANIC!  You couldn't escape!", victim));
            return;
        }

        // Legacy do_flee tells the room only once it has found a way out
        const string panics = "$N panics, and attempts to flee.";
        messages.Add(new SkillMessage(SkillMessageTarget.Actor, panics, victim, OnlySeen: true));
        messages.Add(new SkillMessage(SkillMessageTarget.Others, panics, victim, OnlySeen: true));

        foreach (var line in _flee.ApplyFleeResult(victim, result))
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Victim, line, victim));
        }

        messages.Add(new SkillMessage(SkillMessageTarget.Victim, "You flee head over heels.", victim));
        messages.Add(new SkillMessage(SkillMessageTarget.VictimLooks, string.Empty, victim));
    }
}
