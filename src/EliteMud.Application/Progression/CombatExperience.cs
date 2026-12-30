using EliteMud.Game;
using EliteMud.Scripting;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Progression;

/// <summary>
/// Experience from fighting, for players (legacy fight.c damage() and die()): some for each hit, at once, and some for
/// the kill. Every damage source (melee, skills, spells) calls the same methods, so the rules can't drift apart.
/// A mob gains none. In legacy it does, and since a kill gives a quarter of what the mob has, one that hurt you was
/// worth more.
/// </summary>
public sealed class CombatExperience
{
    private const int ImmortalLevel = ExperienceService.MaxMortalLevel + 1;

    private static readonly ProgressionResult Nothing = new(Array.Empty<string>(), false);

    private readonly PlayerProgression _progression;
    private readonly ILogger<CombatExperience> _log;

    public CombatExperience(PlayerProgression progression, ILogger<CombatExperience> log)
    {
        _progression = progression;
        _log = log;
    }

    /// <summary>
    /// Experience for damage dealt: victim level × damage / 2. Not between two players, and not for immortals.
    /// Added directly, not through gain_exp, as legacy does: no cap, no message, and a level-up waits for the
    /// next real gain.
    /// </summary>
    public void DamageDealt(ICombatant attacker, ICombatant victim, int damage)
    {
        if (attacker is not PlayerState player || victim is PlayerState || damage <= 0 || player.Level >= ImmortalLevel)
        {
            return;
        }

        player.Experience += victim.Level * damage / 2;
    }

    /// <summary>
    /// Experience for a kill: a quarter of the victim's experience, at least 1, through the normal rules (cap, messages,
    /// level-up). A mob is worth the same however the fight went.
    /// Call before <see cref="Died"/>, so the killer's share comes from the victim's experience before the penalty.
    /// A progression formula that fails gives the killer nothing for this kill, and the kill goes on.
    /// </summary>
    public ProgressionResult Killed(ICombatant killer, ICombatant victim)
    {
        if (killer is not PlayerState player)
        {
            return Nothing;
        }

        try
        {
            return _progression.GainExperience(player, Math.Max(1, victim.Experience / 4));
        }
        catch (FormulaEvaluationException error)
        {
            _log.LogError(error, "[Progression] {Killer} killed {Victim} and gains nothing: a progression formula failed",
                killer.Name, victim.Name);
            return Nothing;
        }
    }

    /// <summary>
    /// The cost of fleeing a fight, through the normal rules: never below 0, immortals exempt. Mobs lose nothing
    /// (legacy do_flee, act.offensive.c:450).
    /// </summary>
    public ProgressionResult Fled(ICombatant fleer, int loss) =>
        fleer is PlayerState player && loss > 0 ? _progression.GainExperience(player, -loss) : Nothing;

    /// <summary>The death penalty: half the experience needed for the next level, never below 0.</summary>
    public ProgressionResult Died(PlayerState victim) =>
        _progression.GainExperience(victim, -(_progression.ExpNeeded(victim) / 2));
}
