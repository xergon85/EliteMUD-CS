using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>Bless (legacy mag_affects, magic.c:534): a better chance to hit, and a better saving throw against magic.</summary>
public sealed class BlessSpell : ISpellHandler, IFormulaSource
{
    private readonly FormulaEvaluator _formulaEvaluator;

    public BlessSpell(SpellMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        Metadata = registry.GetBySpellType(SpellType)
            ?? throw new InvalidOperationException("Bless spell metadata not found in registry");
        _formulaEvaluator = formulaEvaluator;
    }

    public SpellType SpellType => SpellType.Bless;

    public SpellMetadata Metadata { get; }

    /// <summary>
    /// Creates TWO Bless affects to apply to the target:
    /// 1. +2 Hitroll bonus (improves chance to hit)
    /// 2. +5 Saving Magic bonus (improves magic resistance)
    /// 
    /// Duration: 6 hours for both affects.
    /// Legacy: "You feel righteous." (to char only, shown once)
    /// </summary>
    public List<Affect> CreateAffects(ICombatant caster, ICombatant target)
    {
        // Calculate duration using Lua formula from spells.json
        // Expected formula: "return 6"
        var duration = Metadata.Mechanics?.DurationFormula != null
            ? _formulaEvaluator.EvaluateInt(
                Metadata.Mechanics.DurationFormula,
                new LevelInputs(Level: caster.Level),
                $"{Metadata.Name}.durationFormula"
            )
            : 6; // Fallback to legacy default

        // Calculate hitroll bonus using Lua formula from spells.json
        // Expected formula: "return 2"
        var hitrollBonus = Metadata.Mechanics?.HitrollBonusFormula != null
            ? _formulaEvaluator.EvaluateInt(
                Metadata.Mechanics.HitrollBonusFormula,
                new LevelInputs(Level: caster.Level),
                $"{Metadata.Name}.hitrollBonusFormula"
            )
            : 2; // Fallback to legacy default

        // Calculate saving throw bonus using Lua formula from spells.json
        // Expected formula: "return 5"
        var savingMagicBonus = Metadata.Mechanics?.SavingMagicBonusFormula != null
            ? _formulaEvaluator.EvaluateInt(
                Metadata.Mechanics.SavingMagicBonusFormula,
                new LevelInputs(Level: caster.Level),
                $"{Metadata.Name}.savingMagicBonusFormula"
            )
            : 5; // Fallback to legacy default

        return new List<Affect>
        {
            // First affect: Hitroll bonus
            new Affect
            {
                Type = AffectType.Bless,
                Location = AffectLocation.Hitroll,
                Modifier = hitrollBonus,
                DurationHours = duration,
                Source = "bless",
                ToCharMessage = "You feel righteous.", // Show message only on first affect
                ToRoomMessage = null, // Legacy: no room message for Bless
                WearOffMessage = "You feel less righteous." // Show wear-off only on first affect
            },
            // Second affect: Saving Magic bonus
            new Affect
            {
                Type = AffectType.Bless,
                Location = AffectLocation.SavingMagic,
                Modifier = savingMagicBonus,
                DurationHours = duration,
                Source = "bless",
                ToCharMessage = null, // Don't show message again
                ToRoomMessage = null,
                WearOffMessage = null // Don't show wear-off message again
            }
        };
    }

    /// <summary>The content formulas this spell uses, for the load-time check.</summary>
    public IEnumerable<FormulaSlot> FormulaSlots =>
    [
        new($"{Metadata.Name}.durationFormula", Metadata.Mechanics?.DurationFormula,
            typeof(LevelInputs), FormulaResult.Number),
        new($"{Metadata.Name}.hitrollBonusFormula", Metadata.Mechanics?.HitrollBonusFormula,
            typeof(LevelInputs), FormulaResult.Number),
        new($"{Metadata.Name}.savingMagicBonusFormula", Metadata.Mechanics?.SavingMagicBonusFormula,
            typeof(LevelInputs), FormulaResult.Number)
    ];
}
