using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>Burning hands (legacy mag_damage, magic.c:163).</summary>
public sealed class BurningHandsSpell : ISpellHandler, IFormulaSource
{
    private readonly FormulaEvaluator _formulaEvaluator;

    public BurningHandsSpell(SpellMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        Metadata = registry.GetBySpellType(SpellType)
            ?? throw new InvalidOperationException("Burning Hands spell metadata not found in registry");
        _formulaEvaluator = formulaEvaluator;
    }

    public SpellType SpellType => SpellType.BurningHands;

    public SpellMetadata Metadata { get; }

    public AffectLocation? DamageSave => AffectLocation.SavingPhysical;

    public int? CalculateDamage(ICombatant caster, ICombatant target)
    {
        if (Metadata.Mechanics?.DamageFormula == null)
        {
            throw new InvalidOperationException("Burning Hands damage formula not found in metadata");
        }

        return _formulaEvaluator.EvaluateInt(
            Metadata.Mechanics.DamageFormula,
            new LevelInputs(Level: caster.Level),
            $"{Metadata.Name}.damageFormula");
    }

    /// <summary>The content formulas this spell uses, for the load-time check.</summary>
    public IEnumerable<FormulaSlot> FormulaSlots =>
    [
        new($"{Metadata.Name}.damageFormula", Metadata.Mechanics?.DamageFormula,
            typeof(LevelInputs), FormulaResult.Number)
    ];
}
