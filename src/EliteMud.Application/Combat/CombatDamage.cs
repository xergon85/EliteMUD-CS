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
    /// <summary>The first steps of a hit, which start the fight.</summary>
    private readonly IReadOnlyList<IDamageStep> _start;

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
        // death cry and the death penalty
        _start =
        [
            new IgnoreCorpse(corpseLog),
            new StartFighting(combatCalculator),
            new NotifyHurt(listenerList)
        ];
        Steps =
        [
            .. _start,
            new CapDamage(),
            new LoseHitPoints(combatExperience),
            new UpdatePosition(combatCalculator),
            new Fall(),
            new PositionMessages(stats),
            new Wimpy(flee),
            new StopFightingBelowStunned(),
            new Kill(combatCalculator, combatExperience, listenerList),
            new DeathCry(),
            new PlayerDeath(combatExperience, worldState, wayOut),
            new MobDeath(worldState)
        ];
    }

    /// <summary>The steps of one hit, in the order they run.</summary>
    public IReadOnlyList<IDamageStep> Steps { get; }

    /// <summary>
    /// Deal an attack's damage. A miss is damage 0: it still starts the fight. The messages cover what follows the
    /// source's own hit message (death, kill experience), in order.
    /// </summary>
    /// <param name="fallsTo">The position a victim who is still conscious is knocked into; null leaves them as they are</param>
    public DamageOutcome Apply(Attack attack, int damage, Position? fallsTo = null) =>
        Run(Steps, Context(attack, damage, fallsTo));

    /// <summary>
    /// Starts the fight and nothing else, for an attack that may do no damage. Damage it deals after this is still the same
    /// attack: the fight has started, and nobody is told of it twice.
    /// </summary>
    public void StartFight(Attack attack) => Run(_start, Context(attack, damage: 0, fallsTo: null));

    /// <summary>
    /// Damage someone does to themselves, such as poison (legacy damage(ch, ch, ...)). It is no attack: no rules and no
    /// fight, and nobody is rewarded if they die.
    /// </summary>
    public DamageOutcome HurtSelf(ICombatant who, int damage) => Run(Steps, new DamageContext(who, who, damage));

    private static DamageContext Context(Attack attack, int damage, Position? fallsTo) =>
        new(attack.Attacker, attack.Victim, damage, fallsTo) { Noticed = !attack.Notice() };

    private static DamageOutcome Run(IReadOnlyList<IDamageStep> steps, DamageContext context)
    {
        foreach (var step in steps)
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
