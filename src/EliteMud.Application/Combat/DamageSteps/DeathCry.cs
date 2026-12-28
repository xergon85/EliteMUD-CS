using EliteMud.Application.Skills;

namespace EliteMud.Application.Combat.DamageSteps;

/// <summary>
/// Whoever dies cries out (legacy death_cry(), fight.c:464): everyone else in the room hears who it was, and those next
/// door hear that it was someone. It is the same for players and mobs, however they died.
/// </summary>
public sealed class DeathCry : IDamageStep
{
    private const string InTheRoom = "Your blood freezes as you hear $N's death cry.";
    private const string FromNextDoor = "Your bones shiver as you hear someone's death cry.";

    public void Apply(DamageContext context)
    {
        if (!context.VictimDied)
        {
            return;
        }

        var victim = context.Victim;
        if (!context.SelfInflicted) // then the attacker is the one who died
        {
            context.Messages.Add(new SkillMessage(SkillMessageTarget.Actor, InTheRoom, victim));
        }

        context.Messages.Add(new SkillMessage(SkillMessageTarget.Others, InTheRoom, victim));
        context.Messages.Add(new SkillMessage(SkillMessageTarget.NextDoor, FromNextDoor, victim));
    }
}
