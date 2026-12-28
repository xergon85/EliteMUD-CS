using EliteMud.Application.Combat;
using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Skills;

/// <summary>
/// Rescue skill - switch combat targets to protect an ally.
/// Legacy reference: act.offensive.c:597-642 (do_rescue)
/// 
/// Mechanics:
/// - Rescuer takes over combat from ally who is being attacked
/// - Stops ally's combat, redirects attacker to rescuer
/// - Both rescuer and attacker become fighting each other
/// 
/// Metadata loaded from the skill's content file
/// </summary>
public sealed class RescueSkill : ISkillHandler, IFormulaSource
{
    private readonly SkillMetadata _metadata;
    private readonly FormulaEvaluator _formulaEvaluator;

    public RescueSkill(SkillMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        var id = new SkillId(325);
        _metadata = registry.GetById(id)
            ?? throw new SkillMetadataUnavailableException(id);
        _formulaEvaluator = formulaEvaluator;
    }

    public SkillId SkillId => _metadata.Id;
    
    public string Name => _metadata.Name;
    
    public string Description => _metadata.Description;
    
    public int MinimumLevel => _metadata.MinimumLevel;
    
    public int WaitStateRounds => _metadata.WaitStateRounds;

    public bool CanUse(ICombatant user)
    {
        // Must have skill proficiency
        if (user.GetProficiency(SkillId) == 0)
            return false;

        // Must be in standing or fighting position (not sitting/resting/sleeping)
        if (user.Position < Position.Fighting)
            return false;

        if (user.IsExhausted())
            return false;

        return true;
    }

    public string GetCannotUseMessage(ICombatant user)
    {
        if (user.GetProficiency(SkillId) == 0)
            return "You don't know how to rescue.";

        if (user.Position < Position.Fighting)
            return "You can't rescue from this position.";

        return Exhaustion.WhyNot(user) ?? "You can't rescue right now.";
    }

    /// <summary>
    /// Roll to see if rescue succeeds using its Lua formula.
    /// Formula: "return random(1,101) <= skillPercent"
    /// Legacy formula: random(1, 101) vs skill_percent
    /// Reference: act.offensive.c:625-626
    /// </summary>
    public bool RollSuccess(ICombatant rescuer)
    {
        var hitFormula = _metadata.Mechanics?.HitFormula;
        if (string.IsNullOrEmpty(hitFormula))
        {
            // Fallback to legacy hardcoded logic
            var roll = Random.Shared.Next(1, 102);
            return roll <= rescuer.GetProficiency(SkillId);
        }

        var context = new SkillCheckInputs(SkillPercent: rescuer.GetProficiency(SkillId));

        return _formulaEvaluator.EvaluateBool(hitFormula, context, $"{_metadata.Name}.hitFormula");
    }

    /// <summary>The content formulas this skill uses, for the load-time check.</summary>
    public IEnumerable<FormulaSlot> FormulaSlots =>
    [
        new($"{_metadata.Name}.hitFormula", _metadata.Mechanics?.HitFormula,
            typeof(SkillCheckInputs), FormulaResult.Boolean)
    ];
}
