using EliteMud.Application.Formulas;
using EliteMud.Scripting;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Scripting;

/// <summary>
/// docs/intents/30-numeric-range-validation.md: every number a formula comes to where the game needs a whole one is
/// checked before it is made whole, the same way whether it is worked out from its text, from a slot with no limits of
/// its own, from a slot with a least value, or at the check at startup.
/// </summary>
public sealed class NumericRangeTests
{
    private const string NoNumber = "which is no number";
    private const string Beyond = "beyond the whole numbers the game can count";
    private const string BelowZero = "below the least it takes, 0";

    private readonly FormulaEvaluator _evaluator = new();

    // ===== Scenario 1: both paths agree at the edges =====

    /// <summary>Both ends of an int, and a fraction just inside either, are whole numbers, made whole toward 0.</summary>
    [Theory]
    [InlineData("return 2147483647", 2147483647)]
    [InlineData("return -2147483648", -2147483648)]
    [InlineData("return 2147483646.5", 2147483646)]
    [InlineData("return -2147483647.5", -2147483647)]
    [InlineData("return 3.7", 3)]
    [InlineData("return -3.7", -3)]
    [InlineData("return -0.5", 0)]
    public void ANumberWithinAnInt_IsMadeWholeTowardZero_EveryWay(string formula, int expected)
    {
        Assert.Equal(expected, _evaluator.EvaluateInt(formula, new LevelInputs(1), "test.direct"));
        Assert.Equal(expected, _evaluator.EvaluateInt(Slot(formula), new LevelInputs(1)));
        Assert.Empty(FormulaChecker.Check(_evaluator, [Slot(formula)]));
    }

    /// <summary>
    /// A number even a fraction past either end of an int, or none at all, fails by its name, with the number and why,
    /// whether worked out from its text, from a slot or at the check; it is never made whole.
    /// </summary>
    [Theory]
    [InlineData("return 2147483647.5", "2147483647.5", Beyond)]
    [InlineData("return -2147483648.5", "-2147483648.5", Beyond)]
    [InlineData("return 1e12", "1000000000000", Beyond)]
    [InlineData("return -1e12", "-1000000000000", Beyond)]
    [InlineData("return 0/0", "NaN", NoNumber)]
    [InlineData("return 1/0", "Infinity", NoNumber)]
    [InlineData("return -1/0", "-Infinity", NoNumber)]
    public void ANumberBeyondAnInt_Fails_EveryWay(string formula, string number, string why)
    {
        var told = $"Formula test.slot ({formula}) came to {number}, {why}.";

        AssertRefused($"Formula test.direct ({formula}) came to {number}, {why}.", "test.direct",
            () => _evaluator.EvaluateInt(formula, new LevelInputs(1), "test.direct"));
        AssertRefused($"Formula ({formula}) came to {number}, {why}.", null,
            () => _evaluator.EvaluateInt(formula, new LevelInputs(1)));
        AssertRefused(told, "test.slot", () => _evaluator.EvaluateInt(Slot(formula), new LevelInputs(1)));
        Assert.Equal([told], FormulaChecker.Check(_evaluator, [Slot(formula)]));

        // A slot with a least value refuses it too, as no number or as below the least
        var constrained = Assert.Throws<FormulaEvaluationException>(
            () => _evaluator.EvaluateInt(Slot(formula, atLeast: 0), new LevelInputs(1)));
        Assert.Equal(FormulaFailure.WrongResult, constrained.Reason);
        Assert.Contains($"came to {number}, ", constrained.Message);
        Assert.Single(FormulaChecker.Check(_evaluator, [Slot(formula, atLeast: 0)]));
    }

    /// <summary>A least value of 0 refuses −0.5 before it is made whole, and takes 0; without one, −0.5 is 0.</summary>
    [Fact]
    public void ALeastValue_IsCheckedBeforeTheNumberIsMadeWhole()
    {
        AssertRefused($"Formula test.slot (return -0.5) came to -0.5, {BelowZero}.", "test.slot",
            () => _evaluator.EvaluateInt(Slot("return -0.5", atLeast: 0), new LevelInputs(1)));
        Assert.Equal([$"Formula test.slot (return -0.5) came to -0.5, {BelowZero}."],
            FormulaChecker.Check(_evaluator, [Slot("return -0.5", atLeast: 0)]));
        Assert.Equal(0, _evaluator.EvaluateInt(Slot("return 0", atLeast: 0), new LevelInputs(1)));
        Assert.Empty(FormulaChecker.Check(_evaluator, [Slot("return 0", atLeast: 0)]));
        Assert.Equal(0, _evaluator.EvaluateInt(Slot("return -0.5"), new LevelInputs(1)));
    }

    /// <summary>A formula that rolls is worked out once, whole or refused: its dice are rolled once either way.</summary>
    [Fact]
    public void AFormulaThatRolls_RollsOnce()
    {
        var dice = new ScriptedDice().Then(1, 6, 4, 4, 4, 4);
        var evaluator = new FormulaEvaluator(dice);

        Assert.Equal(4, evaluator.EvaluateInt("return random(1, 6) + 0.5", new LevelInputs(1)));
        Assert.Equal(1, dice.Rolls(1, 6));
        Assert.Equal(4, evaluator.EvaluateInt(Slot("return random(1, 6) + 0.5", atLeast: 0), new LevelInputs(1)));
        Assert.Equal(2, dice.Rolls(1, 6));
        Assert.Throws<FormulaEvaluationException>(
            () => evaluator.EvaluateInt("return random(1, 6) * 1e12", new LevelInputs(1)));
        Assert.Equal(3, dice.Rolls(1, 6));
    }

    /// <summary>The number as Lua has it and true or false are as they were: no number is checked there.</summary>
    [Fact]
    public void TheRawNumber_AndTrueOrFalse_AreAsBefore()
    {
        Assert.Equal(2147483647.5, _evaluator.EvaluateNumber("return 2147483647.5", new { }));
        Assert.Equal(1e12, _evaluator.EvaluateNumber("return 1e12", new { }));
        Assert.True(double.IsNaN(_evaluator.EvaluateNumber("return 0/0", new { })));
        Assert.Equal(double.NegativeInfinity, _evaluator.EvaluateNumber("return -1/0", new { }));
        Assert.True(_evaluator.EvaluateBool("return 1/0 > 2147483647", new { }));
        var wrongType = Assert.Throws<FormulaEvaluationException>(
            () => _evaluator.EvaluateInt("return true", new { }, "test.type"));
        Assert.Contains("returned Boolean but expected a number", wrongType.Message);
    }

    private static FormulaSlot Slot(string formula, int? atLeast = null) =>
        new("test.slot", formula, typeof(LevelInputs), FormulaResult.Number, Randomness.Allowed, atLeast);

    private static void AssertRefused(string message, string? name, Action evaluate)
    {
        var error = Assert.Throws<FormulaEvaluationException>(evaluate);
        Assert.Equal((message, FormulaFailure.WrongResult, name), (error.Message, error.Reason, error.FormulaName));
        Assert.Null(error.InnerException);
    }
}
