using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>Armor (legacy mag_affects, magic.c:526).</summary>
public sealed class ArmorSpell : ISpellHandler, IFormulaSource
{
    private readonly FormulaEvaluator _formulaEvaluator;

    public ArmorSpell(SpellMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        Metadata = registry.GetBySpellType(SpellType)
            ?? throw new InvalidOperationException("Armor spell metadata not found in registry");
        _formulaEvaluator = formulaEvaluator;
    }

    public SpellType SpellType => SpellType.Armor;

    public SpellMetadata Metadata { get; }

    /// <summary>
    /// Creates the Armor affect to apply to the target.
    /// Lower armor class is better.
    /// Legacy: "You feel someone protecting you." (to char only)
    /// </summary>
    public List<Affect> CreateAffects(ICombatant caster, ICombatant target)
    {
        // Calculate duration using Lua formula from spells.json
        // Expected formula: "return 24"
        var duration = Metadata.Mechanics?.DurationFormula != null
            ? _formulaEvaluator.EvaluateInt(
                Metadata.Mechanics.DurationFormula,
                new LevelInputs(Level: caster.Level),
                $"{Metadata.Name}.durationFormula"
            )
            : 24; // Fallback to legacy default

        // Calculate AC modifier using Lua formula from spells.json
        // Expected formula: "return -20"
        var modifier = Metadata.Mechanics?.ArmorClassBonusFormula != null
            ? _formulaEvaluator.EvaluateInt(
                Metadata.Mechanics.ArmorClassBonusFormula,
                new LevelInputs(Level: caster.Level),
                $"{Metadata.Name}.armorClassBonusFormula"
            )
            : -20; // Fallback to legacy default

        return new List<Affect>
        {
            new Affect
            {
                Type = AffectType.Armor,
                Location = AffectLocation.ArmorClass,
                Modifier = modifier,
                DurationHours = duration,
                Source = "armor",
                ToCharMessage = "You feel someone protecting you.",
                ToRoomMessage = null, // Legacy: no room message for Armor
                WearOffMessage = "You feel less protected."
            }
        };
    }

    /// <summary>The content formulas this spell uses, for the load-time check.</summary>
    public IEnumerable<FormulaSlot> FormulaSlots =>
    [
        new($"{Metadata.Name}.durationFormula", Metadata.Mechanics?.DurationFormula,
            typeof(LevelInputs), FormulaResult.Number),
        new($"{Metadata.Name}.armorClassBonusFormula", Metadata.Mechanics?.ArmorClassBonusFormula,
            typeof(LevelInputs), FormulaResult.Number)
    ];
}
