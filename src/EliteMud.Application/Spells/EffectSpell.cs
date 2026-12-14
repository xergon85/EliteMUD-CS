using System.Diagnostics.CodeAnalysis;
using EliteMud.Application.Effects;
using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>
/// A spell the content makes of effects, with no class of its own. For now that is one heal, on a SingleAlly spell, or a
/// spell written before effects with a healingFormula, whatever its target.
/// </summary>
public sealed class EffectSpell : ISpellHandler, IFormulaSource
{
    private readonly FormulaEvaluator _formulas;
    private readonly string _amount;
    private readonly string _amountName;

    private EffectSpell(SpellMetadata metadata, string amount, string amountName, FormulaEvaluator formulas)
    {
        Metadata = metadata;
        _amount = amount;
        _amountName = amountName;
        _formulas = formulas;
    }

    public SpellId Id => new(Metadata.Id);

    public SpellMetadata Metadata { get; }

    public Heal? HealAt(int level) =>
        new Heal(HealEffect.Amount.Evaluate(_formulas, _amount, new LevelInputs(level), _amountName));

    public IEnumerable<FormulaSlot> FormulaSlots => [HealEffect.Amount.Slot(_amountName, _amount)];

    /// <summary>
    /// The spell the content's effects make, or why they can't be cast. Every effect is checked before any is used. A
    /// spell written before effects, with a <c>healingFormula</c>, is one heal of that amount.
    /// </summary>
    public static bool TryBind(
        SpellMetadata metadata, FormulaEvaluator formulas,
        [NotNullWhen(true)] out EffectSpell? spell, [NotNullWhen(false)] out string? why)
    {
        spell = null;
        var problems = new List<string>();
        var effects = metadata.Effects;
        var amountName = $"{metadata.Name}.effects[0].{HealEffect.Amount.Name}";
        if (metadata.Mechanics?.HealingFormula is { } healingFormula)
        {
            if (effects != null)
            {
                problems.Add("it has effects and a mechanics.healingFormula, the old way to write a heal; keep one");
            }

            effects ??= [new SpellEffect(HealEffect.Kind, new Dictionary<string, string>
            {
                [HealEffect.Amount.Name] = healingFormula
            })];
            amountName = $"{metadata.Name}.healingFormula";
        }

        if (effects == null)
        {
            why = "it has no effects, and no spell class is written for it";
            return false;
        }

        problems.AddRange(effects.SelectMany(Problems));
        if (effects.Count != 1)
        {
            problems.Add($"a spell has one effect for now, and this one has {effects.Count}");
        }

        if (metadata.Effects != null
            && !string.Equals(metadata.TargetType, nameof(SpellTargetType.SingleAlly), StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"effects are for targetType SingleAlly for now, not '{metadata.TargetType}'");
        }

        if (problems.Count > 0)
        {
            why = string.Join("; ", problems);
            return false;
        }

        why = null;
        spell = new EffectSpell(metadata, effects[0].Parameters[HealEffect.Amount.Name], amountName, formulas);
        return true;
    }

    private static IEnumerable<string> Problems(SpellEffect effect, int index)
    {
        var at = $"effects[{index}]";
        if (effect.Kind != HealEffect.Kind)
        {
            yield return effect.Kind == null
                ? $"{at} has no kind"
                : $"{at} has unknown kind '{effect.Kind}' (there is: {HealEffect.Kind}, {HealEffect.Purpose})";
            yield break;
        }

        foreach (var field in effect.Parameters.Keys.Where(field => field != HealEffect.Amount.Name))
        {
            yield return $"{at} ({HealEffect.Kind}) has '{field}', which {HealEffect.Kind} doesn't take";
        }

        if (string.IsNullOrWhiteSpace(effect.Parameters.GetValueOrDefault(HealEffect.Amount.Name)))
        {
            yield return $"{at} ({HealEffect.Kind}) has no {HealEffect.Amount.Name}, the {HealEffect.Amount.Purpose}";
        }
    }
}
