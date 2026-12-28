using System.Diagnostics;
using EliteMud.Application.Combat;
using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Skills;

/// <summary>Makes the checks a skill's file lists: one line for each kind.</summary>
/// <param name="melee">The game's melee roll, asked for only when a check needs it</param>
public sealed class SkillChecks(FormulaEvaluator formulas, Func<MeleeRoll> melee)
{
    public IReadOnlyList<ISkillCheck> Bind(SkillMetadata skill, IReadOnlyList<WrittenCheck> written) =>
        written.Select((check, index) =>
                Bind(skill, check, written.Take(index).Any(before => before is WrittenCheck.SkillRoll)))
            .ToList();

    private ISkillCheck Bind(SkillMetadata skill, WrittenCheck written, bool afterSkillRoll) => written switch
    {
        WrittenCheck.SkillRoll(var chance, var at) =>
            new SkillRoll(skill.Id, SkillChanceInputs.Slot(skill, at, chance), formulas),
        WrittenCheck.ArmorRoll => new ArmorRoll(melee, afterSkillRoll),
        _ => throw new UnreachableException($"Unknown check: {written}")
    };
}
