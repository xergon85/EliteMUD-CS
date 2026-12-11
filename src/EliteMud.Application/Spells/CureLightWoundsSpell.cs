using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>Cure light (legacy mag_points, magic.c:430).</summary>
public sealed class CureLightWoundsSpell : ISpellHandler, IFormulaSource
{
    private readonly FormulaEvaluator _formulaEvaluator;

    public CureLightWoundsSpell(SpellMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        Metadata = registry.GetBySpellType(SpellType)
            ?? throw new InvalidOperationException("Cure Light spell metadata not found in registry");
        _formulaEvaluator = formulaEvaluator;
    }

    public SpellType SpellType => SpellType.CureLightWounds;

    public SpellMetadata Metadata { get; }

    public int? CalculateHealing(ICombatant caster, ICombatant target)
    {
        if (Metadata.Mechanics?.HealingFormula == null)
        {
            throw new InvalidOperationException("Cure Light healing formula not found in metadata");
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
