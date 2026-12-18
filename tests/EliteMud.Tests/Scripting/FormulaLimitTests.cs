using EliteMud.Application.Formulas;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Isolation;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Scripting;

/// <summary>
/// docs/intents/29-formula-limit.md: every evaluation has the same limits, stops when it reaches one, and leaves the
/// evaluator as it was. What could hang or end the test process runs in a process of its own (<see cref="Isolated"/>).
/// </summary>
public sealed class FormulaLimitTests
{
    private const string Loop = "while true do end";
    private const string Repeat = "repeat until false";
    private const string TailRecursion = "local function f() return f() end return f()";
    private const string Recursion = "local function f() return 1 + f() end return f()";
    private const string NestedLoop = "local function spin() while true do end end return spin()";

    private static readonly LevelInputs Level20 = new(20);

    // ===== Scenario 1: the evaluator recovers =====

    /// <summary>
    /// A formula that loops or recurses without end stops with its name and reason, through every way in: numbers and
    /// true or false, both whole-number calls, with and without dice. The same evaluator works at once after, and again
    /// after each of three rounds of failures.
    /// </summary>
    [Theory]
    [InlineData(Loop, FormulaFailure.BudgetExhausted)]
    [InlineData(Repeat, FormulaFailure.BudgetExhausted)]
    [InlineData(NestedLoop, FormulaFailure.BudgetExhausted)]
    [InlineData(TailRecursion, FormulaFailure.RecursionTooDeep)]
    [InlineData(Recursion, FormulaFailure.RecursionTooDeep)]
    public Task AFormulaWithoutEnd_Stops_AndTheEvaluatorGoesOn(string formula, FormulaFailure reason) =>
        Isolated.Run<FormulaLimitTests>(nameof(StopsAndGoesOn), formula, reason.ToString());

    internal void StopsAndGoesOn(string formula, string reason)
    {
        var dice = new CountingDice();
        var evaluator = new FormulaEvaluator(dice);
        var slot = new FormulaSlot("test.slot", formula, typeof(LevelInputs), FormulaResult.Number, Randomness.Forbidden,
            new WholeNumber(0));
        for (var round = 0; round < 3; round++)
        {
            AssertStops(reason, "test.direct", () => evaluator.EvaluateInt(formula, Level20, "test.direct"));
            AssertStops(reason, "test.slot", () => evaluator.EvaluateInt(slot, Level20));
            AssertStops(reason, "test.number",
                () => evaluator.EvaluateNumber(formula, Level20, "test.number", Randomness.Forbidden));
            AssertStops(reason, "test.bool", () => evaluator.EvaluateBool(formula, Level20, "test.bool"));

            Assert.Equal(23, evaluator.EvaluateInt("return level + random(1, 6)", Level20));
            Assert.True(evaluator.EvaluateBool("return level == 20", Level20));
        }

        // The lock is free: another thread evaluates too
        Assert.Equal(21, Task.Run(() => evaluator.EvaluateInt("return level + 1", Level20)).Result);
        Assert.Equal(3, dice.Rolls);
    }

    /// <summary>
    /// A formula that rolls while it loops stops rolling when it stops: nothing goes on with it after the failure.
    /// </summary>
    [Fact]
    public Task AStoppedFormula_DoesNothingMore() => Isolated.Run<FormulaLimitTests>(nameof(DoesNothingMore));

    internal async Task DoesNothingMore()
    {
        var dice = new CountingDice();
        var evaluator = new FormulaEvaluator(dice);

        AssertStops(nameof(FormulaFailure.BudgetExhausted), "test.rolls",
            () => evaluator.EvaluateInt("while true do random(1, 6) end", Level20, "test.rolls"));
        var rolled = dice.Rolls;
        await Task.Delay(200);

        Assert.InRange(rolled, 1, FormulaEvaluator.MaxSteps);
        Assert.Equal(rolled, dice.Rolls);
    }

    /// <summary>
    /// A fault of the game's own while a formula runs, such as dice that throw, is no formula error: it comes out as it
    /// was, and the evaluator goes on.
    /// </summary>
    [Fact]
    public void AFaultOfTheGame_IsntAFormulaError()
    {
        var evaluator = new FormulaEvaluator(new FaultyDice());

        var fault = Assert.Throws<InvalidOperationException>(
            () => evaluator.EvaluateInt("return random(1, 6)", Level20, "test.dice"));

        Assert.Equal("a fault", fault.Message);
        Assert.Equal(21, evaluator.EvaluateInt("return level + 1", Level20));
    }

    /// <summary>Lua's own errors and a wrong result keep their messages, and now say which kind of failure they are.</summary>
    [Theory]
    [InlineData("return levle", FormulaFailure.LuaError, "unknown variable 'levle'")]
    [InlineData("return level +", FormulaFailure.LuaError, "Lua syntax error in formula test.kind")]
    [InlineData("return true", FormulaFailure.WrongResult, "returned Boolean but expected a number")]
    public void OtherFailures_SayWhatTheyAre(string formula, FormulaFailure reason, string message)
    {
        var error = Assert.Throws<FormulaEvaluationException>(
            () => new FormulaEvaluator().EvaluateInt(formula, Level20, "test.kind"));

        Assert.Equal((reason, "test.kind"), (error.Reason, error.FormulaName));
        Assert.Contains(message, error.Message);
    }

    // ===== Scenario 6: normal work still fits =====

    /// <summary>
    /// A loop finishes within the limit, and one a little longer doesn't. Each turn of this loop takes 11 steps; with
    /// the evaluator's own few, 9000 turns are 99000 steps or so and 9100 are over 100000.
    /// </summary>
    [Fact]
    public Task ALoop_FitsUpToTheLimit_AndNoFurther() => Isolated.Run<FormulaLimitTests>(nameof(UpToTheLimit));

    internal void UpToTheLimit()
    {
        var evaluator = new FormulaEvaluator();
        const string Sum = "local sum = 0 for i = 1, turns do sum = sum + i end return sum";

        Assert.Equal(9000 * 9001 / 2, evaluator.EvaluateInt(Sum, new { turns = 9000 }, "test.sum"));
        AssertStops(nameof(FormulaFailure.BudgetExhausted), "test.sum",
            () => evaluator.EvaluateInt(Sum, new { turns = 9100 }, "test.sum"));
    }

    /// <summary>
    /// Calls 199 deep, the formula itself the first, are fine; 250 deep aren't. The depth is checked every 100 steps, so
    /// calls can go a little past 200 between two checks, never near the interpreter's own 131072.
    /// </summary>
    [Fact]
    public Task NestedCalls_FitUpToTheLimit() => Isolated.Run<FormulaLimitTests>(nameof(NestedUpToTheLimit));

    internal void NestedUpToTheLimit()
    {
        var evaluator = new FormulaEvaluator();
        const string Down = "local function f(n) if n == 0 then return 0 end return 1 + f(n - 1) end return f(depth)";

        Assert.Equal(198, evaluator.EvaluateInt(Down, new { depth = 198 }, "test.down"));
        AssertStops(nameof(FormulaFailure.RecursionTooDeep), "test.down",
            () => evaluator.EvaluateInt(Down, new { depth = 250 }, "test.down"));
        Assert.Equal(198, evaluator.EvaluateInt(Down, new { depth = 198 }, "test.down"));
    }

    /// <summary>
    /// Each evaluation has all the steps to itself: fifty that each take nine tenths of them all finish, and so do ten
    /// thousand small ones, through the same runner.
    /// </summary>
    [Fact]
    public Task EachEvaluation_HasAFreshBudget() => Isolated.Run<FormulaLimitTests>(nameof(FreshBudget));

    internal void FreshBudget()
    {
        var evaluator = new FormulaEvaluator();
        const string Sum = "local sum = 0 for i = 1, 8200 do sum = sum + i end return sum";

        for (var i = 0; i < 50; i++)
        {
            Assert.Equal(8200 * 8201 / 2, evaluator.EvaluateInt(Sum, Level20, "test.sum"));
        }

        for (var i = 0; i < 10_000; i++)
        {
            Assert.Equal(20 + i, evaluator.EvaluateInt("return level + i", new { level = 20, i }));
        }
    }

    /// <summary>
    /// Every formula the content ships, run a thousand times over in one evaluation, still finishes: each takes less than
    /// a thousandth of the limit. None of them calls a function of its own, so none goes deeper than 2 here.
    /// </summary>
    [Fact]
    public Task ShippedFormulas_FitAThousandTimesOver() => Isolated.Run<FormulaLimitTests>(nameof(ThousandTimesOver));

    internal void ThousandTimesOver()
    {
        var rules = ServerBootstrap.BuildRules(Path.Combine(RealWorld.RepositoryRoot, "content"));
        var slots = ServerBootstrap.FormulaSlots(rules.SkillRegistry, rules.SpellRegistry, rules.Rules)
            .Where(slot => !string.IsNullOrWhiteSpace(slot.Formula))
            .ToList();
        var evaluator = new FormulaEvaluator(new Random(7));

        Assert.True(slots.Count >= 20, $"only {slots.Count} formulas");
        Assert.All(slots, slot =>
        {
            var inputs = FormulaChecker.CreateSample(slot.InputsType);
            var repeated = $"local function once() {slot.Formula} end for i = 1, 999 do once() end return once()";
            if (slot.Result == FormulaResult.Number)
            {
                evaluator.EvaluateNumber(repeated, inputs, slot.Name);
            }
            else
            {
                evaluator.EvaluateBool(repeated, inputs, slot.Name);
            }
        });
    }

    /// <summary>A seeded evaluator rolls what the same seed does, failure or not in between.</summary>
    [Fact]
    public Task Dice_RollAsBefore() => Isolated.Run<FormulaLimitTests>(nameof(RollAsBefore));

    internal void RollAsBefore()
    {
        var seeded = new Random(42);
        var expected = Enumerable.Range(0, 6).Select(_ => seeded.Next(1, 7)).ToList();
        var evaluator = new FormulaEvaluator(new Random(42));

        var first = evaluator.EvaluateInt("return random(1, 6) * 100 + random(1, 6) * 10 + random(1, 6)", Level20);
        AssertStops(nameof(FormulaFailure.BudgetExhausted), null, () => evaluator.EvaluateInt(Loop, Level20));
        var second = evaluator.EvaluateInt("return random(1, 6) * 100 + random(1, 6) * 10 + random(1, 6)", Level20);

        Assert.Equal(expected[0] * 100 + expected[1] * 10 + expected[2], first);
        Assert.Equal(expected[3] * 100 + expected[4] * 10 + expected[5], second);
    }

    private static void AssertStops(string reason, string? name, Func<object> evaluate)
    {
        var error = Assert.Throws<FormulaEvaluationException>(evaluate);
        Assert.Equal((Enum.Parse<FormulaFailure>(reason), name), (error.Reason, error.FormulaName));
        Assert.Contains(reason == nameof(FormulaFailure.BudgetExhausted)
                ? $"didn't finish within {FormulaEvaluator.MaxSteps} steps"
                : $"went more than {FormulaEvaluator.MaxCallDepth} calls deep",
            error.Message);
        if (name != null)
        {
            Assert.Contains($"formula {name} (", error.Message);
        }
    }

    private sealed class CountingDice : Random
    {
        public int Rolls { get; private set; }

        public override int Next(int minValue, int maxValue)
        {
            Rolls++;
            return minValue + 2;
        }
    }

    private sealed class FaultyDice : Random
    {
        public override int Next(int minValue, int maxValue) => throw new InvalidOperationException("a fault");
    }
}
