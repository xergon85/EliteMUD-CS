using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>Cure critic (legacy mag_points, magic.c:433).</summary>
public sealed class CureCriticSpell : ISpellHandler, IFormulaSource
{
    private readonly FormulaEvaluator _formulaEvaluator;

    public CureCriticSpell(SpellMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        Metadata = registry.GetBySpellType(SpellType)
            ?? throw new InvalidOperationException("Cure Critic spell metadata not found in registry");
        _formulaEvaluator = formulaEvaluator;
    }

    public SpellType SpellType => SpellType.CureCritic;

    public SpellMetadata Metadata { get; }

    public int? CalculateHealing(ICombatant caster, ICombatant target)
    {
        if (Metadata.Mechanics?.HealingFormula == null)
        {
            throw new InvalidOperationException("Cure Critic healing formula not found in metadata");
        }

        return _formulaEvaluator.EvaluateInt(
            Metadata.Mechanics.HealingFormula,
            new LevelInputs(Level: caster.Level),
            $"{Metadata.Name}.healingFormula");
    }

    /// <summary>The content formulas this spell uses, for the load-time check.</summary>
    public IEnumerable<FormulaSlot> FormulaSlots =>
    [
        new($"{Metadata.Name}.healingFormula", Metadata.Mechanics?.HealingFormula,
            typeof(LevelInputs), FormulaResult.Number)
    ];
}
