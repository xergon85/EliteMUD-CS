using EliteMud.Application.Formulas;
using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>Burning hands (legacy mag_damage, magic.c:163).</summary>
public sealed class BurningHandsSpell : IWrittenSpell, IFormulaSource
{
    private readonly FormulaEvaluator _formulaEvaluator;

    public BurningHandsSpell(SpellMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        Metadata = registry.Get(Id)
            ?? throw new InvalidOperationException("Burning Hands spell metadata not found in registry");
        _formulaEvaluator = formulaEvaluator;
    }

    public static SpellId Number => new(5);

    public static SpellTargetType Target => SpellTargetType.SingleEnemy;

    public SpellId Id => Number;

    public SpellMetadata Metadata { get; }

    public SavingThrow DamageSave => new SavingThrow<SavingPhysical>();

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
        new($"{Metadata.Name}.mechanics.damageFormula", Metadata.Mechanics?.DamageFormula,
            typeof(LevelInputs), FormulaResult.Number)
    ];
}
