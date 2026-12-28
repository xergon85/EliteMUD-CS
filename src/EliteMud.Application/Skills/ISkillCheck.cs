using EliteMud.Application.Combat;
using EliteMud.Scripting;

namespace EliteMud.Application.Skills;

/// <summary>One of the things that decide whether a skill hits. The first that fails makes the use a miss.</summary>
public interface ISkillCheck
{
    /// <summary>Whether this use gets past it. Nobody is hurt and nothing is paid by asking.</summary>
    /// <exception cref="FormulaEvaluationException">If its formula fails</exception>
    bool Passes(Attack attack);

    /// <summary>What having been asked costs the attacker, passed or not. It is paid once the whole use is worked out.</summary>
    void Pay(Attack attack)
    {
    }

    /// <summary>
    /// Whether the attacker can get better at the skill though this check stopped it: the skill's own roll was passed.
    /// </summary>
    bool ImprovesWhenFailed => false;

    /// <summary>The formulas it reads from the content.</summary>
    IEnumerable<FormulaSlot> FormulaSlots => [];
}
