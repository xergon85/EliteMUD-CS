namespace EliteMud.Scripting;

/// <summary>
/// A content formula failed: the builder's error, not the game's. The message tells which formula and why. A fault in
/// the game's own code while a formula runs, such as dice that throw, is never one of these: it comes out as it was.
/// </summary>
public sealed class FormulaEvaluationException : Exception
{
    public FormulaEvaluationException(
        string message, FormulaFailure reason, string? formulaName = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Reason = reason;
        FormulaName = formulaName;
    }

    public FormulaFailure Reason { get; }

    /// <summary>The name the caller gave the formula, e.g. "kick.hitFormula"; null when it gave none.</summary>
    public string? FormulaName { get; }
}

public enum FormulaFailure
{
    /// <summary>Lua refused it: a syntax error, an unknown name, arithmetic on nothing, dice it can't roll.</summary>
    LuaError,

    /// <summary>It came to the wrong kind of value, or to a number that is no <see cref="WholeNumber"/> where one is needed.</summary>
    WrongResult,

    /// <summary>It ran out of its steps (<see cref="FormulaEvaluator.MaxSteps"/>) before it finished.</summary>
    BudgetExhausted,

    /// <summary>Its calls went deeper than <see cref="FormulaEvaluator.MaxCallDepth"/>.</summary>
    RecursionTooDeep
}
