using System.Globalization;
using MoonSharp.Interpreter;

namespace EliteMud.Scripting;

/// <summary>
/// Evaluates Lua formulas for skill mechanics (damage, hit chance, etc.).
/// 
/// Thread Safety: Uses simple lock to ensure sequential evaluation.
/// This is safe for current sequential combat processing in GameTickService.
/// 
/// Formula Examples:
/// - Damage: "return math.max(1, level / 2)"
/// - Hit: "return ((10 - div(victimAC, 10)) * 2) + random(1, 101) &lt;= skillPercent"
/// - Dodge: "return (random(1, 250) + damage) &lt; skillPercent"
///
/// Use div(a, b) where legacy C divides integers; "/" is real division in Lua.
///
/// Sandbox: each evaluation sees only its context's variables and the built-ins (math, random, div).
/// No file, OS or code-loading functions exist, and math is read-only, so a formula can't reach outside
/// the game or change math for other formulas. A formula evaluated with <see cref="Randomness.Forbidden"/> can't
/// reach random or math.random by any name.
///
/// Limits: each evaluation runs in a coroutine that MoonSharp stops every <see cref="CheckEvery"/> instructions. There
/// it stops for good once the formula has used <see cref="MaxSteps"/> instructions, or is found with calls open more
/// than <see cref="MaxCallDepth"/> deep, long before the interpreter's own stack (131072 calls) runs out. Calls that go a
/// little deeper and come back between two checks pass. A formula that
/// finishes in time runs once, as it would without the limits. The limits count instructions, not time or memory:
/// compiling the text, and what a single built-in such as math.floor does, isn't counted.
/// </summary>
public sealed class FormulaEvaluator
{
    /// <summary>The names every formula can use besides its own variables.</summary>
    public static readonly IReadOnlySet<string> BuiltInNames = new HashSet<string>(StringComparer.Ordinal)
    {
        "math", "random", "div"
    };

    private readonly Script _script;
    private readonly Table _builtIns;
    private readonly Table _steadyBuiltIns;
    private readonly Random _random;
    private readonly object _lock = new();

    /// <summary>The most instructions one evaluation may run. The longest shipped formula takes 50.</summary>
    public const int MaxSteps = 100_000;

    /// <summary>How many Lua calls deep one evaluation may go, the formula itself the first. Shipped ones go 1 deep.</summary>
    public const int MaxCallDepth = 200;

    /// <summary>How many instructions run between two checks of the limits.</summary>
    private const int CheckEvery = 100;

    /// <summary>Runs each formula it is given and yields what it returns; see <see cref="Run"/>.</summary>
    private readonly DynValue _runnerLoop;

    /// <summary>A runner waiting for its next formula, or null: one whose formula failed is never used again.</summary>
    private Coroutine? _idleRunner;

    private DynValue _returned = DynValue.Void;

    /// <param name="random">Source for random(); pass a seeded one in tests. Defaults to Random.Shared.</param>
    public FormulaEvaluator(Random? random = null)
    {
        _random = random ?? Random.Shared;
        // Only Lua's math library: no io, os, load, require or debug
        _script = new Script(CoreModules.Math);
        _builtIns = CreateBuiltIns(Randomness.Allowed);
        _steadyBuiltIns = CreateBuiltIns(Randomness.Forbidden);

        var runnerNames = new Table(_script);
        runnerNames["yield"] = DynValue.NewCallback((_, arguments) =>
        {
            _returned = arguments.Count switch
            {
                0 => DynValue.Void,
                1 => arguments[0],
                _ => DynValue.NewTuple(arguments.GetArray())
            };
            return DynValue.NewYieldReq([]);
        });
        _runnerLoop = _script.LoadString("local formula = yield() while true do formula = yield(formula()) end", runnerNames);
    }

    /// <summary>
    /// Evaluate a formula that returns an integer.
    /// </summary>
    /// <param name="formula">Lua code that returns a number (e.g., "return div(level, 2)")</param>
    /// <param name="context">Object whose properties are the formula's variables (e.g., new { level = 10 })</param>
    /// <param name="name">Name used in error messages, e.g. "kick.damageFormula"</param>
    /// <param name="randomness">Whether the formula may use random</param>
    /// <returns>Integer result (truncated toward zero)</returns>
    /// <exception cref="FormulaEvaluationException">
    /// If the formula fails, reads an unknown variable, returns the wrong type or comes to no <see cref="WholeNumber"/>
    /// </exception>
    public int EvaluateInt(
        string formula, object context, string? name = null, Randomness randomness = Randomness.Allowed) =>
        Whole(EvaluateNumber(formula, context, name, randomness), new WholeNumber(), formula, name);

    /// <summary>
    /// Evaluate a slot's number formula with its inputs, as the formula check and every use do: once, so one that
    /// rolls rolls once, and checked against <see cref="WholeNumber"/> with the slot's least value before it is made whole.
    /// </summary>
    /// <exception cref="FormulaEvaluationException">If the formula fails, or comes to a number its slot refuses</exception>
    public int EvaluateInt(FormulaSlot slot, object inputs) =>
        Whole(EvaluateNumber(slot.Formula!, inputs, slot.Name, slot.Randomness), new WholeNumber(slot.AtLeast),
            slot.Formula!, slot.Name);

    /// <summary>The number made whole, toward 0, once it is checked: never clamped, wrapped or worked out again.</summary>
    private static int Whole(double number, WholeNumber whole, string formula, string? name) =>
        whole.Refuses(number) is { } why
            ? throw new FormulaEvaluationException(
                $"Formula {(name is null ? "" : name + " ")}({formula}) came to "
                + $"{number.ToString(CultureInfo.InvariantCulture)}, {why}.", FormulaFailure.WrongResult, name)
            : (int)number;

    /// <summary>
    /// Evaluate a formula that returns a number, as Lua has it: a fraction, a number beyond an int's or not a number
    /// at all (0/0, 1/0) as it came, for a caller that checks it before making it whole.
    /// </summary>
    /// <exception cref="FormulaEvaluationException">If the formula fails, reads an unknown variable or returns the wrong type</exception>
    public double EvaluateNumber(
        string formula, object context, string? name = null, Randomness randomness = Randomness.Allowed)
    {
        var result = Evaluate(formula, context, name, randomness);
        if (result.Type != DataType.Number)
        {
            throw new FormulaEvaluationException(
                $"{Describe(formula, name)} returned {result.Type} but expected a number.", FormulaFailure.WrongResult, name);
        }

        return result.Number;
    }

    /// <summary>
    /// Evaluate a formula that returns a boolean.
    /// </summary>
    /// <param name="formula">Lua code that returns true/false (e.g., "return level > 10")</param>
    /// <param name="context">Object whose properties are the formula's variables</param>
    /// <param name="name">Name used in error messages, e.g. "kick.hitFormula"</param>
    /// <returns>Boolean result</returns>
    /// <exception cref="FormulaEvaluationException">If the formula fails, reads an unknown variable or returns the wrong type</exception>
    public bool EvaluateBool(string formula, object context, string? name = null)
    {
        var result = Evaluate(formula, context, name, Randomness.Allowed);
        if (result.Type != DataType.Boolean)
        {
            throw new FormulaEvaluationException(
                $"{Describe(formula, name)} returned {result.Type} but expected true or false.", FormulaFailure.WrongResult,
                name);
        }

        return result.Boolean;
    }

    /// <summary>
    /// Validate that a formula is syntactically correct and can be compiled.
    /// Call this at startup to fail fast if formulas are invalid.
    /// </summary>
    /// <param name="formula">Lua code to validate</param>
    /// <exception cref="FormulaEvaluationException">If formula is invalid</exception>
    public void ValidateFormula(string formula)
    {
        if (string.IsNullOrWhiteSpace(formula))
        {
            throw new FormulaEvaluationException("Formula cannot be null or empty", FormulaFailure.LuaError);
        }

        lock (_lock)
        {
            try
            {
                // Try to load (compile) the formula
                // This catches syntax errors without executing the code
                _script.LoadString(formula);
            }
            catch (SyntaxErrorException ex)
            {
                throw new FormulaEvaluationException(
                    $"Invalid formula syntax: {formula}\nError: {ex.DecoratedMessage}", FormulaFailure.LuaError, null, ex);
            }
        }
    }

    /// <summary>
    /// Run a formula in its own environment: the context's properties plus the built-ins (math, random, div).
    /// Reading any other name is an error, so a typo or a variable from another formula can't silently
    /// pick up a leftover value.
    /// </summary>
    private DynValue Evaluate(string formula, object context, string? name, Randomness randomness)
    {
        lock (_lock)
        {
            try
            {
                return Run(_script.LoadString(formula, CreateEnvironment(context, randomness)), formula, name);
            }
            catch (ScriptRuntimeException ex)
            {
                throw new FormulaEvaluationException(
                    $"Lua runtime error in {Describe(formula, name)}\nError: {ex.DecoratedMessage}", FormulaFailure.LuaError,
                    name, ex);
            }
            catch (SyntaxErrorException ex)
            {
                throw new FormulaEvaluationException(
                    $"Lua syntax error in {Describe(formula, name)}\nError: {ex.DecoratedMessage}", FormulaFailure.LuaError,
                    name, ex);
            }
        }
    }

    /// <summary>
    /// Call the compiled formula in a runner, a coroutine that MoonSharp stops every <see cref="CheckEvery"/>
    /// instructions, and check the limits each time it stops. A runner is used again only after its formula returned:
    /// one whose formula failed, whatever the reason, is left where it stopped and never resumed.
    /// </summary>
    private DynValue Run(DynValue function, string formula, string? name)
    {
        var runner = _idleRunner ?? StartRunner();
        _idleRunner = null;
        var steps = 0;
        runner.Resume(function);
        while (runner.State == CoroutineState.ForceSuspended)
        {
            steps += CheckEvery;
            // The runner's own loop is the first call on its stack
            if (runner.GetStackTrace(0).Length - 1 > MaxCallDepth)
            {
                throw new FormulaEvaluationException(
                    $"{Describe(formula, name)} went more than {MaxCallDepth} calls deep; it may call itself without end.",
                    FormulaFailure.RecursionTooDeep, name);
            }

            if (steps >= MaxSteps)
            {
                throw new FormulaEvaluationException(
                    $"{Describe(formula, name)} didn't finish within {MaxSteps} steps; it may loop without end.",
                    FormulaFailure.BudgetExhausted, name);
            }

            runner.Resume();
        }

        _idleRunner = runner;
        var returned = _returned;
        _returned = DynValue.Void;
        return returned;
    }

    /// <summary>A new runner, waiting at its first yield for a formula.</summary>
    private Coroutine StartRunner()
    {
        var runner = _script.CreateCoroutine(_runnerLoop).Coroutine;
        runner.AutoYieldCounter = CheckEvery;
        do
        {
            runner.Resume();
        } while (runner.State == CoroutineState.ForceSuspended);

        return runner;
    }

    private Table CreateEnvironment(object context, Randomness randomness)
    {
        var builtIns = randomness == Randomness.Allowed ? _builtIns : _steadyBuiltIns;
        var environment = new Table(_script);
        foreach (var property in context.GetType().GetProperties())
        {
            environment[ToVariableName(property.Name)] = property.GetValue(context);
        }

        // Names that aren't the formula's own variables can only be the built-ins
        var metatable = new Table(_script);
        metatable["__index"] = (Func<Table, DynValue, DynValue>)((_, key) =>
        {
            var builtin = builtIns.Get(key);
            if (builtin.IsNil())
            {
                throw randomness == Randomness.Forbidden && key.String == "random"
                    ? NoRandom()
                    : new ScriptRuntimeException($"unknown variable '{key.ToPrintString()}'");
            }

            return builtin;
        });
        environment.MetaTable = metatable;
        return environment;
    }

    /// <summary>
    /// Formula variables are camelCase: an input record's VictimAC is "victimAC" in the formula.
    /// </summary>
    public static string ToVariableName(string propertyName) =>
        propertyName.Length == 0 ? propertyName : char.ToLowerInvariant(propertyName[0]) + propertyName[1..];

    private static string Describe(string formula, string? name) =>
        name is null ? $"formula \"{formula}\"" : $"formula {name} (\"{formula}\")";

    /// <summary>
    /// The built-ins a formula can use: math (read-only), random and div; without random, and math without its random,
    /// for one that must come out the same every time.
    /// </summary>
    private Table CreateBuiltIns(Randomness randomness)
    {
        var builtIns = new Table(_script);
        builtIns["math"] = ReadOnly(_script.Globals.Get("math").Table, "math", randomness);

        // random(min, max) - inclusive range
        // Legacy EliteMUD: number(from, to) returns from..to inclusive
        if (randomness == Randomness.Allowed)
        {
            // The bounds as Lua has them, checked before they are made whole (toward 0, as they always were)
            builtIns["random"] = (Func<double, double, int>)((min, max) =>
            {
                CheckRange(min, max);
                return _random.Next((int)min, (int)max + 1); // +1 because Random.Next is exclusive on upper bound
            });
        }

        // div(a, b): integer division like C, truncating toward zero (-55 / 10 = -5).
        // Lua's "/" is real division (-5.5), so formulas ported from legacy C use div where C divides.
        builtIns["div"] = (Func<double, double, double>)((a, b) =>
        {
            if (b == 0)
            {
                throw new ScriptRuntimeException("div: division by zero");
            }

            return Math.Truncate(a / b);
        });

        return builtIns;
    }

    /// <summary>
    /// Lua's math.random, after checking its range as random's: math.random() as it is, math.random(m) as
    /// random(1, m), math.random(m, n) as random(m, n), each bound as Lua reads it ("6" is 6); a bound that isn't a
    /// number is an error here, before it rolls.
    /// </summary>
    private static DynValue CheckedMathRandom(DynValue random, ScriptExecutionContext context, CallbackArguments arguments)
    {
        var values = arguments.GetArray();
        if (values.Length > 0)
        {
            var bounds = values.Take(2).Select(value => value.CastToNumber()
                ?? throw new ScriptRuntimeException(
                    $"random: {value.ToPrintString()} is no number")).ToList();
            var (min, max) = bounds.Count == 1 ? (1, bounds[0]) : (bounds[0], bounds[1]);
            CheckRange(min, max);
        }

        return context.GetScript().Call(random, values);
    }

    /// <summary>
    /// A range the dice can roll: numbers, from the least to the most, within an int and short of its largest (Next
    /// is exclusive above). Any other is the formula's error, told as one, never the CLR's.
    /// </summary>
    private static void CheckRange(double min, double max)
    {
        if (!(min <= max) || min < int.MinValue || max >= int.MaxValue)
        {
            throw new ScriptRuntimeException(
                $"random: no number from {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    /// <summary>
    /// An empty table that reads through to <paramref name="source"/> and refuses writes, so a formula can't
    /// replace e.g. math.floor for every other formula. Without randomness, it refuses math.random and randomseed too.
    /// </summary>
    private Table ReadOnly(Table source, string name, Randomness randomness)
    {
        var proxy = new Table(_script);
        var metatable = new Table(_script);
        var random = source.Get("random");
        metatable["__index"] = randomness == Randomness.Allowed
            ? (Func<Table, DynValue, DynValue>)((_, key) => key.String == "random"
                ? DynValue.NewCallback((context, arguments) => CheckedMathRandom(random, context, arguments))
                : source.Get(key))
            : (Func<Table, DynValue, DynValue>)((_, key) =>
                key.String is "random" or "randomseed" ? throw NoRandom() : source.Get(key));
        metatable["__newindex"] = (Action<Table, DynValue, DynValue>)((_, key, _) =>
            throw new ScriptRuntimeException($"{name} is read-only (tried to set {name}.{key.ToPrintString()})"));
        proxy.MetaTable = metatable;
        return proxy;
    }

    private static ScriptRuntimeException NoRandom() =>
        new("random isn't allowed here: this formula must come out the same every time");
}
