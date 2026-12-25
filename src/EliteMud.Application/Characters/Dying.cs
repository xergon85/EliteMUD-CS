using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Characters;

/// <summary>
/// Someone below stunned, who only gets out of it with help (docs/intents/47-dying-is-a-countdown.md): who that is, and
/// what they and the room read. What it costs them is the game hour's to say.
/// </summary>
public static class Dying
{
    public static bool Is(ICombatant who) => who.Position < Position.Stunned;

    /// <summary>
    /// The damage that kills them and no more, since a corpse looks worse the further below 0 they were.
    /// </summary>
    public static int DamageToDie(ICombatant who) => who.HitPoints - HitPointRules.DeadAt;

    /// <summary>
    /// The first lines of an hour of bleeding, before those of any damage. They hurt themselves, so they are the actor.
    /// Legacy: message 499 (TYPE_SUFFERING), lib/misc/messages
    /// </summary>
    public static IReadOnlyList<SkillMessage> HourMessages(bool died) => died
        ?
        [
            new(SkillMessageTarget.Actor, "You can only lie still as the last heartbeat ebbs..."),
            new(SkillMessageTarget.Others, "$n suffers from blood lack, and the lack of a beating heart...")
        ]
        :
        [
            new(SkillMessageTarget.Actor, "You lie on the ground suffering from bleeding wounds..."),
            new(SkillMessageTarget.Others, "$n lies immobile on the ground, suffering...")
        ];
}
