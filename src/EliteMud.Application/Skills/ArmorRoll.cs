using EliteMud.Application.Combat;

namespace EliteMud.Application.Skills;

/// <summary>
/// The roll against the victim's armor, which any other blow has to get through too (<see cref="MeleeRoll.Hits"/>).
/// Someone asleep is always hit.
/// </summary>
/// <param name="melee">The game's melee roll, asked for at the use: content is bound before there is a world</param>
/// <param name="afterSkillRoll">Whether the skill's own roll comes before it</param>
public sealed class ArmorRoll(Func<MeleeRoll> melee, bool afterSkillRoll) : ISkillCheck
{
    public bool ImprovesWhenFailed => afterSkillRoll;

    public bool Passes(Attack attack) => melee().Lands(attack.Attacker, attack.Victim);

    /// <summary>The movement a swing takes.</summary>
    public void Pay(Attack attack) => melee().Swing(attack.Attacker);
}
