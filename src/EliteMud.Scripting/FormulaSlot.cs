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
/// <param name="AtLeast">
/// For a number, the least it may be, if its field has one: checked with the rest of <see cref="WholeNumber"/> before
/// it is made whole, at the check and at every use (<see cref="FormulaEvaluator.EvaluateInt(FormulaSlot, object)"/>).
/// </param>
public sealed record FormulaSlot(
    string Name, string? Formula, Type InputsType, FormulaResult Result, Randomness Randomness = Randomness.Allowed,
    int? AtLeast = null);

/// <summary>
/// What every number a formula comes to must be before the game makes it whole: a number (not 0/0 or 1/0), within an
/// int, and at least <paramref name="AtLeast"/> if given, all checked before it is made whole, so -0.5 is below 0 and
/// 2147483647.5 beyond an int, while 3.7 is 3. <see cref="FormulaEvaluator.EvaluateInt(string, object, string?, Randomness)"/>
/// and <see cref="FormulaEvaluator.EvaluateInt(FormulaSlot, object)"/> check it.
/// </summary>
public sealed record WholeNumber(int? AtLeast = null)
{
    /// <summary>Why the number isn't one, or null if it is.</summary>
    public string? Refuses(double number) =>
        double.IsNaN(number) || double.IsInfinity(number) ? "which is no number"
        : number < AtLeast ? $"below the least it takes, {AtLeast}"
        : number < int.MinValue || number > int.MaxValue ? "beyond the whole numbers the game can count"
        : null;
}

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
