using EliteMud.Application.Combat.DamageSteps;
using EliteMud.Application.Commands;
using EliteMud.Application.Progression;
using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Combat;

/// <summary>
/// The one place damage is dealt (legacy fight.c damage()). A damage source decides whether it hits and for how
/// much; everything after that happens here, as a fixed list of steps: fighting state, damage experience, and the
/// victim's death.
/// </summary>
public sealed class CombatDamage
{
    public CombatDamage(
        CombatCalculator combatCalculator,
        CombatExperience combatExperience,
        IWorldState worldState,
        IEnumerable<ICombatListener> listeners,
        FleeCommand flee,
        EffectiveStats stats,
        IWayOut wayOut,
        ILogger<IgnoreCorpse> corpseLog)
    {
        var listenerList = listeners.ToList();

        // Legacy damage() order: memory before death, the victim's state before the kill, kill experience before the
        // death penalty
        Steps = new IDamageStep[]
        {
            new IgnoreCorpse(corpseLog),
            new StartFighting(combatCalculator),
            new NotifyHurt(listenerList),
            new CapDamage(),
            new LoseHitPoints(combatExperience),
            new UpdatePosition(combatCalculator),
            new Fall(),
            new PositionMessages(stats),
            new Wimpy(flee),
            new StopFightingBelowStunned(),
            new Kill(combatCalculator, combatExperience, listenerList),
            new PlayerDeath(combatExperience, worldState, wayOut),
            new MobDeath(worldState)
        };
    }

    /// <summary>The steps of one hit, in the order they run.</summary>
    public IReadOnlyList<IDamageStep> Steps { get; }

    /// <summary>
    /// Deal an attack's damage. A miss is damage 0: it still starts the fight. The messages cover what follows the
    /// source's own hit message (death, kill experience), in order.
    /// </summary>
    /// <param name="fallsTo">The position a victim who is still conscious is knocked into; null leaves them as they are</param>
    public DamageOutcome Apply(Attack attack, int damage, Position? fallsTo = null) =>
        Apply(attack.Attacker, attack.Victim, damage, fallsTo);

    /// <summary>
    /// Damage someone does to themselves, such as poison (legacy damage(ch, ch, ...)). It is no attack: no rules and no
    /// fight, and nobody is rewarded if they die.
    /// </summary>
    public DamageOutcome HurtSelf(ICombatant who, int damage) => Apply(who, who, damage, fallsTo: null);

    private DamageOutcome Apply(ICombatant attacker, ICombatant victim, int damage, Position? fallsTo)
    {
        var context = new DamageContext(attacker, victim, damage, fallsTo);
        foreach (var step in Steps)
        {
            step.Apply(context);
            if (context.Stopped)
            {
                break;
            }
        }

        return new DamageOutcome(context.Damage, context.VictimDied, context.Messages);
    }
}
