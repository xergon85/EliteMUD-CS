namespace EliteMud.Scripting;

/// <summary>
/// One formula in the content and its contract: the input record whose properties are the formula's variables,
/// and what it must return.
/// </summary>
/// <param name="Name">e.g. "kick.hitFormula"; used in error messages.</param>
/// <param name="Formula">The Lua text from content, or null when the content has none (code then uses its fallback).</param>
/// <param name="InputsType">The input record; its properties become camelCase variables.</param>
/// <param name="Result">Whether the formula returns a number or true/false.</param>
/// <param name="Randomness">Whether the formula may use random, at the check and at every use.</param>
public sealed record FormulaSlot(
    string Name, string? Formula, Type InputsType, FormulaResult Result, Randomness Randomness = Randomness.Allowed);

public enum FormulaResult
{
    Number,
    Boolean
}

/// <summary>
/// Whether a formula may roll. One whose number is kept and worked out again later, such as a bonus, must come out
/// the same every time, so it can't use random.
/// </summary>
public enum Randomness
{
    Allowed,
    Forbidden
}

/// <summary>
/// Something whose behavior comes from content formulas (a skill, a spell), listing them for the load-time check.
/// </summary>
public interface IFormulaSource
{
    IEnumerable<FormulaSlot> FormulaSlots { get; }
}
