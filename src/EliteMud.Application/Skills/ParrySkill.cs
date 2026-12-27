using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Skills;

/// <summary>
/// Parry skill - passive defensive skill that blocks incoming damage with a shield.
/// 
/// Legacy reference: fight.c:1523-1535
/// - Requirements: Must have shield equipped
/// - Activation formula: (random(1, 300) + damage) < skill%
/// - Effect: Reduce damage by (level) - so victim takes (damage - level)
/// - Improves on successful parry
/// - TODO: Shield/weapon durability damage (not yet implemented)
/// 
/// Metadata loaded from the skill's content file
/// </summary>
public sealed class ParrySkill : IPassiveSkillHandler, IFormulaSource
{
    private readonly SkillMetadata _metadata;
    private readonly FormulaEvaluator _formulaEvaluator;

    public ParrySkill(SkillMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        var id = new SkillId(328);
        _metadata = registry.GetById(id)
            ?? throw new SkillMetadataUnavailableException(id);
        _formulaEvaluator = formulaEvaluator;
    }

    public SkillId SkillId => _metadata.Id;
    
    public string Name => _metadata.Name;
    
    public string Description => _metadata.Description;
    
    public int MinimumLevel => _metadata.MinimumLevel;
    
    public bool CanActivate(ICombatant user)
    {
        // Must have the skill
        if (user.GetProficiency(SkillId) == 0)
        {
            return false;
        }
        
        // Must be at minimum level
        if (user.Level < MinimumLevel)
        {
            return false;
        }
        
        // Legacy: victim->equipment[WEAR_SHIELD]
        return user.Equipment.ContainsKey(EquipmentSlot.Shield);
    }
    
    /// <summary>
    /// Attempt to parry incoming damage using its Lua formulas.
    /// Activation formula: "return (random(1,300) + damage) < skillPercent"
    /// Effect formula: "return math.max(0, damage - level)"
    /// Legacy formula: (random(1, 300) + damage) < GET_SKILL(victim, SKILL_PARRY)
    /// If successful, reduce damage by user level.
    /// </summary>
    /// <param name="user">The combatant attempting to parry</param>
    /// <param name="inputValue">Incoming damage</param>
    /// <returns>Result with potentially reduced damage</returns>
    public PassiveSkillResult TryActivate(ICombatant user, int inputValue)
    {
        // Check if can activate
        if (!CanActivate(user))
        {
            return new PassiveSkillResult(false, inputValue, null);
        }
        
        int damage = inputValue;
        int parrySkillLevel = user.GetProficiency(SkillId);
        
        // Check if parry activates using Lua formula
        var activationFormula = _metadata.Mechanics?.ActivationFormula;
        bool activated;

        if (string.IsNullOrEmpty(activationFormula))
        {
            // Fallback to legacy hardcoded logic
            int check = Random.Shared.Next(1, 301) + damage;
            activated = check < parrySkillLevel;
        }
        else
        {
            var context = new DefenseCheckInputs(Damage: damage, SkillPercent: parrySkillLevel);
            activated = _formulaEvaluator.EvaluateBool(activationFormula, context,
                $"{_metadata.Name}.activationFormula");
        }
        
        if (activated)
        {
            // Calculate reduced damage using Lua formula
            var effectFormula = _metadata.Mechanics?.EffectFormula;
            int modifiedDamage;

            if (string.IsNullOrEmpty(effectFormula))
            {
                // Fallback to legacy hardcoded logic
                int reduction = user.Level;
                modifiedDamage = Math.Max(0, damage - reduction);
            }
            else
            {
                var context = new DefenseEffectInputs(Damage: damage, Level: user.Level);
                modifiedDamage = _formulaEvaluator.EvaluateInt(effectFormula, context,
                    $"{_metadata.Name}.effectFormula");
            }
            
            return new PassiveSkillResult(
                Activated: true,
                ModifiedValue: modifiedDamage,
                // Legacy tells nobody of a parry, so these follow its texts for a dodge
                Messages: new DefenseMessages(
                    ToDefender: "You parry the attack with your shield!",
                    ToAttacker: "$N parries your attack.",
                    ToOthers: "$N parries $n's attack."));
        }
        
        // Parry failed
        return new PassiveSkillResult(false, damage, null);
    }

    /// <summary>The content formulas this skill uses, for the load-time check.</summary>
    public IEnumerable<FormulaSlot> FormulaSlots =>
    [
        new($"{_metadata.Name}.activationFormula", _metadata.Mechanics?.ActivationFormula,
            typeof(DefenseCheckInputs), FormulaResult.Boolean),
        new($"{_metadata.Name}.effectFormula", _metadata.Mechanics?.EffectFormula,
            typeof(DefenseEffectInputs), FormulaResult.Number)
    ];
}
