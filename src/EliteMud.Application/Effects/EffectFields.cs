using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>A field an effect takes from the content, such as a heal's amount.</summary>
public interface IEffectField
{
    /// <summary>Its name in the content, e.g. "amount"</summary>
    string Name { get; }

    /// <summary>What it is, for builders</summary>
    string Purpose { get; }

    /// <summary>The formula check for the text the content gives it.</summary>
    /// <param name="name">What error messages call it, e.g. "meadow mend.effects[0].amount"</param>
    FormulaSlot Slot(string name, string text);
}

/// <summary>
/// A formula field that returns a number from these inputs. The load-time check and every use read the inputs from
/// here, so the two can't disagree.
/// </summary>
public sealed record NumberFormula<TInputs>(string Name, string Purpose) : IEffectField where TInputs : notnull
{
    public FormulaSlot Slot(string name, string text) => new(name, text, typeof(TInputs), FormulaResult.Number);
}

/// <summary>The content's text for each field of one effect, and what error messages call it.</summary>
public sealed class BoundFields
{
    private readonly FormulaEvaluator _formulas;
    private readonly IReadOnlyDictionary<IEffectField, (string Text, string Name)> _fields;

    internal BoundFields(FormulaEvaluator formulas, IReadOnlyDictionary<IEffectField, (string Text, string Name)> fields)
    {
        _formulas = formulas;
        _fields = fields;
    }

    /// <summary>The field's formula worked out with these inputs; each call rolls afresh.</summary>
    public int Evaluate<TInputs>(NumberFormula<TInputs> field, TInputs inputs) where TInputs : notnull
    {
        var (text, name) = _fields[field];
        return _formulas.EvaluateInt(text, inputs, name);
    }

    internal IEnumerable<FormulaSlot> Slots =>
        _fields.Select(bound => bound.Key.Slot(bound.Value.Name, bound.Value.Text));
}
