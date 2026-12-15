using System.Text.Json;
using EliteMud.Application.Stats;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>
/// A field an effect takes from the content, as its kind declares it once: its name, what it is for, whether it must
/// be written, what it takes and the fields inside it. Binding, what builders are told and the values the kind's code
/// gets all come from that declaration.
/// </summary>
public abstract class EffectField(string name, string purpose)
{
    /// <summary>Its name in the content, e.g. "amount"</summary>
    public string Name => name;

    /// <summary>What it is, for builders</summary>
    public string Purpose => purpose;

    /// <summary>Whether the content must write it; one it may leave out has a default.</summary>
    public bool Required { get; private protected set; } = true;

    /// <summary>What it takes, for builders, e.g. "a whole number, or a formula of level"</summary>
    public abstract string Takes { get; }

    /// <summary>The fields inside it: an object's, or the one entry of a list.</summary>
    public virtual IReadOnlyList<EffectField> Parts => [];

    internal abstract object? Fallback { get; }

    /// <summary>Whether what is written counts as not written, as a blank formula does.</summary>
    internal virtual bool Blank(JsonElement value) => false;

    internal abstract object? ReadValue(JsonElement value, string at, FieldReader reader);
}

/// <summary>A field whose value the kind's code gets as a <typeparamref name="T"/>.</summary>
public abstract class EffectField<T>(string name, string purpose) : EffectField(name, purpose)
{
    private T _fallback = default!;

    internal override object? Fallback => _fallback;

    /// <summary>The same field, which the content may leave out, and then is <paramref name="fallback"/>.</summary>
    public EffectField<T> Or(T fallback)
    {
        var optional = (EffectField<T>)MemberwiseClone();
        optional.Required = false;
        optional._fallback = fallback;
        return optional;
    }

    internal override object? ReadValue(JsonElement value, string at, FieldReader reader) => Read(value, at, reader);

    /// <summary>The value written, or, with a problem told to the reader, none.</summary>
    /// <param name="at">Where it is in the spell, e.g. "effects[0].modifiers[1].modifier"</param>
    internal abstract T Read(JsonElement value, string at, FieldReader reader);
}

/// <summary>
/// A number: a whole number as written, or a formula of <typeparamref name="TInputs"/> worked out at each use. One that
/// is kept and worked out again later, such as a bonus, forbids random.
/// </summary>
public sealed class NumberField<TInputs>(string name, string purpose, Randomness randomness)
    : EffectField<BoundNumber<TInputs>>(name, purpose) where TInputs : notnull
{
    public Randomness Randomness => randomness;

    /// <summary>The formula's inputs: their properties are its variables.</summary>
    public Type Inputs => typeof(TInputs);

    public override string Takes =>
        "a whole number, or a formula of "
        + string.Join(", ", Inputs.GetProperties().Select(input => FormulaEvaluator.ToVariableName(input.Name)))
        + (randomness == Randomness.Forbidden ? " without random" : "");

    internal override bool Blank(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString());

    internal override BoundNumber<TInputs> Read(JsonElement value, string at, FieldReader reader)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number when value.TryGetInt32(out var number):
                return new BoundNumber<TInputs>(number, null, reader.Formulas);
            case JsonValueKind.Number:
                reader.Problem(at, value.GetRawText().IndexOfAny(['.', 'e', 'E']) >= 0
                    ? $"is {value.GetRawText()}, which isn't a whole number"
                    : $"is {value.GetRawText()}, beyond the whole numbers the game can count");
                return null!;
            case JsonValueKind.String:
                var formula = new FormulaSlot(
                    reader.Name(at), value.GetString(), typeof(TInputs), FormulaResult.Number, randomness);
                reader.Slots.Add(formula);
                return new BoundNumber<TInputs>(0, formula, reader.Formulas);
            default:
                return reader.Malformed<BoundNumber<TInputs>>(at, value, Takes);
        }
    }
}

/// <summary>A number from the content, bound when it loads: as written, or its formula worked out at each use.</summary>
public sealed class BoundNumber<TInputs> where TInputs : notnull
{
    private readonly int _written;
    private readonly FormulaSlot? _formula;
    private readonly FormulaEvaluator _formulas;

    internal BoundNumber(int written, FormulaSlot? formula, FormulaEvaluator formulas) =>
        (_written, _formula, _formulas) = (written, formula, formulas);

    /// <summary>The number for these inputs; a formula that may roll rolls afresh at each call.</summary>
    public int At(TInputs inputs) => _formula is { } slot
        ? _formulas.EvaluateInt(slot.Formula!, inputs, slot.Name, slot.Randomness)
        : _written;
}

/// <summary>Text, as written: a message is a template its delivery fills in, not something read here.</summary>
public sealed class TextField(string name, string purpose) : EffectField<string>(name, purpose)
{
    public override string Takes => "text";

    internal override string Read(JsonElement value, string at, FieldReader reader) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : reader.Malformed<string>(at, value, Takes);
}

/// <summary>A stat by its key, which the stat catalog must list as one effects can change.</summary>
public sealed class StatField(string name, string purpose) : EffectField<StatInfo>(name, purpose)
{
    public override string Takes => "the name of a stat effects can change";

    internal override StatInfo Read(JsonElement value, string at, FieldReader reader)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return reader.Malformed<StatInfo>(at, value, Takes);
        }

        var key = value.GetString()!;
        var stat = reader.Stats.FirstOrDefault(stat => stat.Key == key);
        if (stat is not { Modifiable: true })
        {
            reader.Problem(at, stat is null ? $"is '{key}', which is no stat" : $"is '{key}', a stat nothing can change");
        }

        return stat!;
    }
}

/// <summary>An object of these fields, which <paramref name="make"/> turns into one value.</summary>
public sealed class ObjectField<T>(string name, string purpose, Func<BoundFields, T> make, params EffectField[] parts)
    : EffectField<T>(name, purpose)
{
    public override IReadOnlyList<EffectField> Parts => parts;

    public override string Takes => parts.Length switch
    {
        0 => "an object",
        1 => $"an object with {parts[0].Name}",
        _ => $"an object with {string.Join(", ", parts[..^1].Select(part => part.Name))} and {parts[^1].Name}"
    };

    internal override T Read(JsonElement value, string at, FieldReader reader)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return reader.Malformed<T>(at, value, Takes);
        }

        var problems = reader.Problems.Count;
        var fields = reader.Object(
            value.EnumerateObject().Select(field => KeyValuePair.Create(field.Name, field.Value)), at,
            field => $"{at}.{field}", parts);
        return reader.Problems.Count == problems ? make(fields) : default!;
    }
}

/// <summary>A list, each entry of which is read as <paramref name="entry"/>.</summary>
public sealed class ListField<T>(string name, string purpose, EffectField<T> entry)
    : EffectField<IReadOnlyList<T>>(name, purpose)
{
    public override IReadOnlyList<EffectField> Parts => [entry];

    public override string Takes => "a list";

    internal override IReadOnlyList<T> Read(JsonElement value, string at, FieldReader reader) =>
        value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select((item, index) => entry.Read(item, $"{at}[{index}]", reader)).ToList()
            : reader.Malformed<IReadOnlyList<T>>(at, value, Takes);
}

/// <summary>The values of one object's fields, as its fields declare them.</summary>
public sealed class BoundFields
{
    private readonly IReadOnlyDictionary<EffectField, object?> _values;

    internal BoundFields(IReadOnlyDictionary<EffectField, object?> values) => _values = values;

    /// <summary>The field's value, which is there for every field the object declared.</summary>
    /// <exception cref="InvalidOperationException">If the field isn't one the object declared</exception>
    public T Get<T>(EffectField<T> field) => _values.TryGetValue(field, out var value)
        ? (T)value!
        : throw new InvalidOperationException(
            $"Field '{field.Name}' ({field.Purpose}) isn't one of the effect's declared fields. .Or() returns a new " +
            "field: read the one .Or() returned.");
}

/// <summary>
/// Reads one effect's fields from the content, for its kind: every problem, at its path, and every formula, named
/// "&lt;spell&gt;.&lt;path&gt;" for the formula check.
/// </summary>
internal sealed class FieldReader(string kind, string owner, FormulaEvaluator formulas, IReadOnlyList<StatInfo> stats)
{
    public List<string> Problems { get; } = [];

    public List<FormulaSlot> Slots { get; } = [];

    public FormulaEvaluator Formulas => formulas;

    public IReadOnlyList<StatInfo> Stats => stats;

    /// <summary>What error messages call a field, e.g. "meadow mend.effects[0].amount"</summary>
    public string Name(string at) => $"{owner}.{at}";

    public void Problem(string at, string problem) => Problems.Add($"{at} ({kind}) {problem}");

    /// <summary>A value of the wrong JSON type: told, and none.</summary>
    public T Malformed<T>(string at, JsonElement value, string takes)
    {
        var written = value.ValueKind switch
        {
            JsonValueKind.Object => "an object",
            JsonValueKind.Array => "a list",
            JsonValueKind.String => "text",
            _ => value.GetRawText()
        };
        Problem(at, $"is {written}; it takes {takes}");
        return default!;
    }

    /// <summary>
    /// An object's fields: none it doesn't take, none written twice, each it must have, and a null or blank one counts
    /// as not written.
    /// </summary>
    /// <param name="at">Where the object is, e.g. "effects[0]"</param>
    /// <param name="locate">Where each of its fields is</param>
    public BoundFields Object(
        IEnumerable<KeyValuePair<string, JsonElement>> written, string at, Func<string, string> locate,
        IReadOnlyList<EffectField> fields)
    {
        var names = written.GroupBy(field => field.Key).ToList();
        foreach (var name in names
                     .Where(name => name.Any(field => field.Value.ValueKind != JsonValueKind.Null))
                     .Select(name => name.Key)
                     .Where(name => fields.All(field => field.Name != name)))
        {
            Problem(at, $"has '{name}', which {kind} doesn't take");
        }

        // Readers disagree on which copy counts, so neither does
        foreach (var name in names.Where(name => name.Count() > 1).Select(name => name.Key))
        {
            Problem(at, $"has {name} twice");
        }

        var values = names.Where(name => name.Count() == 1 && name.Single().Value.ValueKind != JsonValueKind.Null)
            .ToDictionary(name => name.Key, name => name.Single().Value);
        var bound = new Dictionary<EffectField, object?>();
        foreach (var field in fields)
        {
            if (names.Any(name => name.Key == field.Name && name.Count() > 1))
            {
                continue;
            }

            if (values.TryGetValue(field.Name, out var value) && !field.Blank(value))
            {
                bound[field] = field.ReadValue(value, locate(field.Name), this);
            }
            else if (field.Required)
            {
                Problem(at, $"has no {field.Name}, the {field.Purpose}");
            }
            else
            {
                bound[field] = field.Fallback;
            }
        }

        return new BoundFields(bound);
    }
}
