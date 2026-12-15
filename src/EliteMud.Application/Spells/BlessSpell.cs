using EliteMud.Application.Affects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>Bless (legacy mag_affects, magic.c:534): a better chance to hit, and a better saving throw against magic.</summary>
public sealed class BlessSpell : ISpellHandler, IAffectDefinition, IFormulaSource
{
    private readonly FormulaEvaluator _formulaEvaluator;

    public BlessSpell(SpellMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        Metadata = registry.Get(Id)
            ?? throw new InvalidOperationException("Bless spell metadata not found in registry");
        _formulaEvaluator = formulaEvaluator;
        Bonuses =
        [
            // Expected formula: "return 2"; legacy default +2
            AffectBonus.Of<Hitroll>(level => SpellFormula.Amount(_formulaEvaluator,
                Metadata.Mechanics?.HitrollBonusFormula, $"{Metadata.Name}.hitrollBonusFormula", level, 2)),
            // Expected formula: "return 5"; legacy default +5
            AffectBonus.Of<SavingMagic>(level => SpellFormula.Amount(_formulaEvaluator,
                Metadata.Mechanics?.SavingMagicBonusFormula, $"{Metadata.Name}.savingMagicBonusFormula", level, 5))
        ];
    }

    public SpellId Id => new(3);

    public SpellMetadata Metadata { get; }

    public IAffectDefinition Affect => this;

    public AffectSource Source => AffectSource.Spell(Id);

    string IAffectDefinition.Name => SpellFormula.DisplayName(Metadata);

    /// <summary>Legacy: "You feel righteous." (to char only)</summary>
    public string? ToCharMessage => "You feel righteous.";

    public string? ToRoomMessage => null;

    public string? WearOffMessage => "You feel less righteous.";

    /// <summary>Expected formula: "return 6"; legacy default 6.</summary>
    public int Duration(int level) => SpellFormula.Amount(_formulaEvaluator, Metadata.Mechanics?.DurationFormula,
        $"{Metadata.Name}.durationFormula", level, 6)!.Value;

    public IReadOnlyList<AffectBonus> Bonuses { get; }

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
