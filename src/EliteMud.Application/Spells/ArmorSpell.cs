using EliteMud.Application.Affects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>Armor (legacy mag_affects, magic.c:526): lower armor class is better.</summary>
public sealed class ArmorSpell : ISpellHandler, IAffectDefinition, IFormulaSource
{
    private readonly FormulaEvaluator _formulaEvaluator;

    public ArmorSpell(SpellMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        Metadata = registry.Get(Id)
            ?? throw new InvalidOperationException("Armor spell metadata not found in registry");
        _formulaEvaluator = formulaEvaluator;
        Bonuses =
        [
            // Expected formula: "return -20"; legacy default -20
            AffectBonus.Of<ArmorClass>(level => SpellFormula.Amount(_formulaEvaluator,
                Metadata.Mechanics?.ArmorClassBonusFormula, $"{Metadata.Name}.armorClassBonusFormula", level, -20))
        ];
    }

    public SpellId Id => new(1);

    public SpellMetadata Metadata { get; }

    public IAffectDefinition Affect => this;

    public AffectSource Source => AffectSource.Spell(Id);

    string IAffectDefinition.Name => SpellFormula.DisplayName(Metadata);

    /// <summary>Legacy: "You feel someone protecting you." (to char only)</summary>
    public string? ToCharMessage => "You feel someone protecting you.";

    public string? ToRoomMessage => null;

    public string? WearOffMessage => "You feel less protected.";

    /// <summary>Expected formula: "return 24"; legacy default 24.</summary>
    public int Duration(int level) => SpellFormula.Amount(_formulaEvaluator, Metadata.Mechanics?.DurationFormula,
        $"{Metadata.Name}.durationFormula", level, 24)!.Value;

    public IReadOnlyList<AffectBonus> Bonuses { get; }

    /// <summary>The content formulas this spell uses, for the load-time check.</summary>
    public IEnumerable<FormulaSlot> FormulaSlots =>
    [
        new($"{Metadata.Name}.durationFormula", Metadata.Mechanics?.DurationFormula,
            typeof(LevelInputs), FormulaResult.Number),
        new($"{Metadata.Name}.armorClassBonusFormula", Metadata.Mechanics?.ArmorClassBonusFormula,
            typeof(LevelInputs), FormulaResult.Number)
    ];
}
