using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Skills;

/// <summary>
/// Dodge skill - passive defensive skill that reduces incoming damage.
/// 
/// Legacy: fight.c:1543-1551
/// - Activation: random(1, 250) + damage < skill%
/// - Effect: Reduce damage by (level * 2)
/// - Improves on successful dodge
/// 
/// Metadata loaded from the skill's content file
/// </summary>
public sealed class DodgeSkill : IPassiveSkillHandler, IFormulaSource
{
    private readonly SkillMetadata _metadata;
    private readonly FormulaEvaluator _formulaEvaluator;

    public DodgeSkill(SkillMetadataRegistry registry, FormulaEvaluator formulaEvaluator)
    {
        var id = new SkillId(318);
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

        return true;
    }

    /// <summary>
    /// Attempt to dodge incoming damage using its Lua formulas.
    /// Activation formula: "return (random(1,250) + damage) < skillPercent"
    /// Effect formula: "return math.max(0, damage - (level * 2))"
    /// Legacy formula: (random(1, 250) + damage) &lt; GET_SKILL(victim, SKILL_DODGE)
    /// If successful, reduce damage by (level * 2).
    /// </summary>
    /// <param name="user">The combatant attempting to dodge</param>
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
        int dodgeSkillLevel = user.GetProficiency(SkillId);

        // Check if dodge activates using Lua formula
        var activationFormula = _metadata.Mechanics?.ActivationFormula;
        bool activated;

        if (string.IsNullOrEmpty(activationFormula))
        {
            // Fallback to legacy hardcoded logic
            int check = Random.Shared.Next(1, 251) + damage;
            activated = check < dodgeSkillLevel;
        }
        else
        {
            var context = new DefenseCheckInputs(Damage: damage, SkillPercent: dodgeSkillLevel);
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
                int reduction = user.Level * 2;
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
                Messages: new DefenseMessages(
                    ToDefender: "You dodge the attack!",
                    ToAttacker: "$N dodges your attack.",
                    ToOthers: "$N gracefully dodges $n's attack."));
        }

        // Dodge failed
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
