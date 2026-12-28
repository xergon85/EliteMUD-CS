using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// One hit on its way through <see cref="CombatDamage"/>'s steps: who hits whom, for how much, and what has happened
/// so far. Steps read and change it in order; none calls another.
/// </summary>
public sealed class DamageContext
{
    public DamageContext(ICombatant attacker, ICombatant victim, int damage, Position? fallsTo = null)
    {
        Attacker = attacker;
        Victim = victim;
        Damage = damage;
        FallsTo = fallsTo;
    }

    public ICombatant Attacker { get; }

    public ICombatant Victim { get; }

    /// <summary>The damage to deal; steps may change it (e.g. the cap). 0 is a miss.</summary>
    public int Damage { get; set; }

    /// <summary>The position the hit knocks the victim into, or null when it knocks nobody down.</summary>
    public Position? FallsTo { get; }

    /// <summary>Whether the listeners have been told of the attack already, as when it started the fight by itself.</summary>
    public bool Noticed { get; init; }

    /// <summary>Set by a step that ends the hit: no later step runs.</summary>
    public bool Stopped { get; set; }

    public bool VictimDied { get; set; }

    /// <summary>What follows the source's own hit message, in order.</summary>
    public List<SkillMessage> Messages { get; } = new();

    /// <summary>Legacy ch == victim: no fight, no memory, no kill reward.</summary>
    public bool SelfInflicted => ReferenceEquals(Attacker, Victim);
}
