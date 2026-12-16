using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Affects;

/// <summary>What casting a spell that gives an affect tells, whoever casts it on whom.</summary>
internal static class AffectMessages
{
    /// <summary>
    /// The one it lands on is told the affect's own line, or else that it was cast; the others in the room see the
    /// affect's own line, or that it was cast when the one it lands on has no line of its own either.
    /// </summary>
    public static IReadOnlyList<SkillMessage> Cast(
        IAffectDefinition? affect, string spell, ICombatant caster, ICombatant target)
    {
        var messages = new List<SkillMessage>();
        var (felt, seen) = (affect?.ToCharMessage, affect?.ToRoomMessage);
        if (target == caster)
        {
            messages.Add(new SkillMessage(
                SkillMessageTarget.Actor, felt ?? "You cast $t on yourself.", target, spell));
            seen ??= felt == null ? "$n casts $t." : null; // $N is the one it lands on in every line
        }
        else
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Actor, "You cast $t on $N.", target, spell));
            messages.Add(new SkillMessage(SkillMessageTarget.Victim, felt ?? "$n casts $t on you.", target, spell));
            seen ??= felt == null ? "$n casts $t on $N." : null;
        }

        if (seen != null)
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Others, seen, target, spell));
        }

        return messages;
    }
}
