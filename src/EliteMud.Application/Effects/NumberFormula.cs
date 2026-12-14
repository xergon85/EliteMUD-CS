using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>
/// A formula an effect takes from the content, which returns a number from these inputs. The load-time check and
/// every use read it from here, so they can't disagree about the inputs.
/// </summary>
/// <param name="Name">Its field in the content, e.g. "amount"</param>
/// <param name="Purpose">What the number is, for builders</param>
public sealed record NumberFormula<TInputs>(string Name, string Purpose) where TInputs : notnull
{
    /// <param name="name">What error messages call it, e.g. "meadow mend.effects[0].amount"</param>
    public FormulaSlot Slot(string name, string formula) => new(name, formula, typeof(TInputs), FormulaResult.Number);

    public int Evaluate(FormulaEvaluator formulas, string formula, TInputs inputs, string name) =>
        formulas.EvaluateInt(formula, inputs, name);
}
