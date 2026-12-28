using EliteMud.Application.Combat;
using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Skills;

/// <summary>The roll of the user's skill: the formula in its file.</summary>
/// <param name="chance">A formula of <see cref="SkillChanceInputs"/></param>
public sealed class SkillRoll(SkillId skill, FormulaSlot chance, FormulaEvaluator formulas) : ISkillCheck
{
    public IEnumerable<FormulaSlot> FormulaSlots => [chance];

    public bool Passes(Attack attack) =>
        formulas.EvaluateBool(chance.Formula!, SkillChanceInputs.For(skill, attack), chance.Name);
}
