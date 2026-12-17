using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using EliteMud.Application.Formulas;
using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;
using MoonSharp.Interpreter;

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
    public bool Required => Default is null;

    /// <summary>
    /// What the field is when the content leaves it out, as JSON, so it is read as the content's own value would be;
    /// the catalog reads it once when the kind is added (<see cref="FieldReader.Defaults"/>).
    /// </summary>
    internal JsonElement? Default { get; private protected set; }

    /// <summary>What it takes, for builders, e.g. "a whole number, or a formula of level"</summary>
    public abstract string Takes { get; }

    /// <summary>The fields inside it: an object's, or the one entry of a list.</summary>
    public virtual IReadOnlyList<EffectField> Parts => [];

    /// <summary>Whether what is written counts as not written, as a blank formula does.</summary>
    internal virtual bool Blank(JsonElement value) => false;

    /// <summary>Where a part of it is, for a default: "messages.room", or "modifiers[].stat" for a list's entry.</summary>
    internal virtual string PartPath(string path, EffectField part) => $"{path}.{part.Name}";

    internal abstract object? ReadValue(JsonElement value, string at, FieldReader reader);
}

/// <summary>A field whose value the kind's code gets as a <typeparamref name="T"/>.</summary>
public abstract class EffectField<T>(string name, string purpose) : EffectField(name, purpose)
{
    /// <summary>The same field, which the content may leave out, and then is this text, e.g. "hitroll".</summary>
    public EffectField<T> Or(string value) =>
        WithDefault(JsonValue.Create(value ?? throw new ArgumentNullException(nameof(value))));

    /// <summary>The same field, which the content may leave out, and then is this whole number.</summary>
    public EffectField<T> Or(int value) => WithDefault(JsonValue.Create(value));

    /// <summary>The same field, which the content may leave out, and then is this JSON, e.g. an object or a list.</summary>
    public EffectField<T> Or(JsonNode value) => WithDefault(value ?? throw new ArgumentNullException(nameof(value)));

    private EffectField<T> WithDefault(JsonNode value)
    {
        var optional = (EffectField<T>)MemberwiseClone();
        optional.Default = JsonSerializer.SerializeToElement(value);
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

    /// <summary>
    /// The least it may be, if any: a number written below it is a problem in the content, and a formula that comes
    /// below it fails when it is worked out, before anything is done with it. So does a formula of such a field that
    /// comes to no number (0/0, 1/0) or to more than a whole number can hold: it is checked before it is made whole,
    /// so -0.5 fails rather than being 0, while 3.7 is 3.
    /// </summary>
    public int? AtLeast { get; init; }

    /// <summary>
    /// Whether a formula's number is checked before it is made whole, as one with <see cref="AtLeast"/> always is: one
    /// that comes to no number or beyond a whole number fails when it is worked out, rather than being made one.
    /// </summary>
    public bool Whole { get; init; }

    /// <summary>The formula's inputs: their properties are its variables.</summary>
    public Type Inputs => typeof(TInputs);

    public override string Takes =>
        "a whole number" + (AtLeast is { } least ? $" of at least {least}" : "") + ", or a formula of "
        + string.Join(", ", Inputs.GetProperties().Select(input => FormulaEvaluator.ToVariableName(input.Name)))
        + (randomness == Randomness.Forbidden ? " without random" : "");

    internal override bool Blank(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString());

    internal override BoundNumber<TInputs> Read(JsonElement value, string at, FieldReader reader)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number when value.TryGetInt32(out var number) && number < AtLeast:
                reader.Problem(at, $"is {number}; it takes {Takes}");
                return null!;
            case JsonValueKind.Number when value.TryGetInt32(out var number):
                return new BoundNumber<TInputs>(number, null, reader.Formulas);
            case JsonValueKind.Number:
                reader.Problem(at, value.GetRawText().IndexOfAny(['.', 'e', 'E']) >= 0
                    ? $"is {value.GetRawText()}, which isn't a whole number"
                    : $"is {value.GetRawText()}, beyond the whole numbers the game can count");
                return null!;
            case JsonValueKind.String:
                // The field's limits go with its formula, so the check and every use refuse the same numbers
                var formula = new FormulaSlot(
                    reader.Name(at), value.GetString(), typeof(TInputs), FormulaResult.Number, randomness,
                    Whole || AtLeast != null ? new WholeNumber(AtLeast) : null);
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
    /// <exception cref="FormulaEvaluationException">
    /// If the formula fails, or, for a field with a least value, comes below it, to no number or beyond a whole number
    /// </exception>
    public int At(TInputs inputs) => _formula is { } slot ? Evaluate(slot, inputs) : _written;

    /// <summary>
    /// The number when there are no inputs to give, as for a saved affect whose level an old save didn't hold: as
    /// written, or what a formula that reads none of its inputs comes to; null for a formula that reads one.
    /// </summary>
    public int? WithoutInputs()
    {
        if (_formula is not { } slot)
        {
            return _written;
        }

        if (FormulaNames.FindUnknown(slot.Formula!, FormulaChecker.AllowedNames(typeof(NoInputs))).Count > 0)
        {
            return null;
        }

        // A name the formula declares can still be read before that, as in `local level = math.min(level, 30)`; a
        // formula that fails for another reason fails here too
        try
        {
            return Evaluate(slot, new NoInputs());
        }
        catch (FormulaEvaluationException error) when (error.InnerException is ScriptRuntimeException
                                                       && error.Message.Contains("unknown variable"))
        {
            return null;
        }
    }

    /// <summary>Worked out once, so a formula that rolls rolls once, and checked as its slot says, as at the check.</summary>
    private int Evaluate(FormulaSlot slot, object inputs) => _formulas.EvaluateInt(slot, inputs);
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

/// <summary>
/// A saving throw by its stat's key, which the stat catalog must list as one, or "none" for no save. The content says
/// which: nothing else, a mistake least of all, is read as none.
/// </summary>
public sealed class SavingThrowField(string name, string purpose) : EffectField<SaveChoice>(name, purpose)
{
    /// <summary>What content writes for no saving throw. No stat can have it for its key (ESTAT010).</summary>
    public const string NoSave = "none";

    public override string Takes => $"the name of a saving throw, or {NoSave}";

    internal override SaveChoice Read(JsonElement value, string at, FieldReader reader)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return reader.Malformed<SaveChoice>(at, value, Takes);
        }

        var key = value.GetString()!;
        if (key == NoSave)
        {
            return new SaveChoice.None();
        }

        var stat = reader.Stats.FirstOrDefault(stat => stat.Key == key);
        if (stat?.Save is { } save)
        {
            return new SaveChoice.Against(save);
        }

        reader.Problem(at,
            $"is '{key}', {(stat is null ? "which is no stat" : "a stat that is no saving throw")}; it takes {Takes}");
        return null!;
    }
}

/// <summary>The save an effect names, or that it names none. These are all the cases there are.</summary>
public abstract record SaveChoice
{
    private SaveChoice()
    {
    }

    public sealed record None : SaveChoice;

    public sealed record Against(SavingThrow Save) : SaveChoice;
}

/// <summary>An object of these fields, which <paramref name="make"/> turns into one value.</summary>
/// <remarks>Its parts are copied when it is made, so the array they came from can't change it later.</remarks>
public sealed class ObjectField<T>(string name, string purpose, Func<BoundFields, T> make, params EffectField[] parts)
    : EffectField<T>(name, purpose)
{
    private readonly ImmutableArray<EffectField> _parts = [.. parts];

    public override IReadOnlyList<EffectField> Parts => _parts;

    public override string Takes => _parts.Length switch
    {
        0 => "an object",
        1 => $"an object with {_parts[0].Name}",
        _ => $"an object with {string.Join(", ", _parts[..^1].Select(part => part.Name))} and {_parts[^1].Name}"
    };

    internal override T Read(JsonElement value, string at, FieldReader reader)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return reader.Malformed<T>(at, value, Takes);
        }

        var problems = reader.Problems.Count;
        var fields = reader.Object(
            value.EnumerateObject().Select(field => KeyValuePair.Create(field.Name, field.Value)), at, _parts);
        return reader.Problems.Count == problems ? make(fields) : default!;
    }
}

/// <summary>A list, each entry of which is read as <paramref name="entry"/>.</summary>
public sealed class ListField<T>(string name, string purpose, EffectField<T> entry)
    : EffectField<IReadOnlyList<T>>(name, purpose)
{
    public override IReadOnlyList<EffectField> Parts => [entry];

    /// <summary>Whether an empty list is a problem in the content.</summary>
    public bool AtLeastOne { get; init; }

    /// <summary>
    /// If set, no two entries may have the same key: one that repeats an earlier one's is a problem at its part
    /// (<c>modifiers[1].stat</c>), named by that key.
    /// </summary>
    public (EffectField Part, Func<T, string> Key)? UniqueBy { get; init; }

    internal override string PartPath(string path, EffectField part) => $"{path}[]";

    public override string Takes => AtLeastOne ? $"a list of one or more, each {entry.Takes}" : "a list";

    internal override IReadOnlyList<T> Read(JsonElement value, string at, FieldReader reader)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            return reader.Malformed<IReadOnlyList<T>>(at, value, Takes);
        }

        if (AtLeastOne && value.GetArrayLength() == 0)
        {
            reader.Problem(at, $"is an empty list; it takes {Takes}");
        }

        var entries = value.EnumerateArray().Select((item, index) => entry.Read(item, $"{at}[{index}]", reader)).ToList();
        if (UniqueBy is var (part, key))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (read, index) in entries.Select((read, index) => (read, index)).Where(read => read.read is not null))
            {
                if (!seen.Add(key(read)))
                {
                    reader.Problem($"{at}[{index}].{part.Name}",
                        $"is '{key(read)}' a second time; an effect changes each {part.Name} once");
                }
            }
        }

        return entries;
    }
}

/// <summary>
/// One of the names it is made with, such as a policy's, bound to what that name stands for. The names are copied when
/// it is made, so what is checked is what binds.
/// </summary>
public sealed class NamedField<T>(string name, string purpose, IEnumerable<KeyValuePair<string, T>> named)
    : EffectField<T>(name, purpose)
{
    private readonly ImmutableSortedDictionary<string, T> _named =
        ImmutableSortedDictionary.CreateRange(StringComparer.Ordinal, named);

    public override string Takes => $"one of: {string.Join(", ", _named.Keys)}";

    internal override T Read(JsonElement value, string at, FieldReader reader)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return reader.Malformed<T>(at, value, Takes);
        }

        if (!_named.TryGetValue(value.GetString()!, out var chosen))
        {
            reader.Problem(at, $"is '{value.GetString()}'; it takes {Takes}");
        }

        return chosen!;
    }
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
/// "&lt;spell&gt;.&lt;path&gt;" for the formula check. Paths are read inside the effect ("amount", "modifiers[1].stat")
/// and told where <paramref name="locate"/> says they are written.
/// </summary>
internal sealed class FieldReader(
    string kind, string owner, Func<string, string> locate, FormulaEvaluator formulas, IReadOnlyList<StatInfo> stats)
{
    public List<ContentProblem> Problems { get; } = [];

    public List<FormulaSlot> Slots { get; } = [];

    public FormulaEvaluator Formulas => formulas;

    public IReadOnlyList<StatInfo> Stats => stats;

    /// <summary>What error messages call a field, e.g. "meadow mend.effects[0].amount"</summary>
    public string Name(string at) => $"{owner}.{locate(at)}";

    /// <param name="field">The field of the object at <paramref name="at"/> the problem is with, if it is one</param>
    public void Problem(string at, string problem, string? field = null) => Problems.Add(new ContentProblem(
        locate(field is null ? at : Join(at, field)), $"{locate(at)} ({kind}) {problem}"));

    private static string Join(string at, string field) => at.Length == 0 ? field : $"{at}.{field}";

    /// <summary>A value of the wrong JSON type: told, and none.</summary>
    public T Malformed<T>(string at, JsonElement value, string takes)
    {
        Problem(at, $"is {ContentProblem.Written(value)}; it takes {takes}");
        return default!;
    }

    /// <summary>
    /// Every problem the kind's defaults have, read as content would be, nested ones included, and their formulas
    /// checked: a default content couldn't have is a mistake in the kind.
    /// </summary>
    public static IReadOnlyList<string> Defaults(
        string kind, IReadOnlyList<EffectField> fields, FormulaEvaluator formulas, IReadOnlyList<StatInfo> stats)
    {
        var reader = new FieldReader(kind, $"{kind} default", path => path, formulas, stats);
        reader.ReadDefaults(fields.Select(field => (field, field.Name)));
        return [.. reader.Problems.Select(problem => problem.Message), .. FormulaChecker.Check(formulas, reader.Slots)];
    }

    private void ReadDefaults(IEnumerable<(EffectField Field, string Path)> fields)
    {
        foreach (var (field, path) in fields)
        {
            if (field.Default is { } value)
            {
                if (field.Blank(value))
                {
                    Problem(path, $"is blank; it takes {field.Takes}");
                }
                else
                {
                    field.ReadValue(value, path, this);
                }
            }

            ReadDefaults(field.Parts.Select(part => (part, field.PartPath(path, part))));
        }
    }

    /// <summary>
    /// An object's fields: none it doesn't take, none written twice, each it must have, and a null or blank one counts
    /// as not written. One not written is its default, read the same way.
    /// </summary>
    /// <param name="at">Where the object is in the effect, e.g. "modifiers[1]", or "" for the effect itself</param>
    public BoundFields Object(
        IEnumerable<KeyValuePair<string, JsonElement>> written, string at, IReadOnlyList<EffectField> fields)
    {
        var names = written.GroupBy(field => field.Key).ToList();
        foreach (var name in names
                     .Where(name => name.Any(field => field.Value.ValueKind != JsonValueKind.Null))
                     .Select(name => name.Key)
                     .Where(name => fields.All(field => field.Name != name)))
        {
            Problem(at, $"has '{name}', which {kind} doesn't take", name);
        }

        // Readers disagree on which copy counts, so neither does
        foreach (var name in names.Where(name => name.Count() > 1).Select(name => name.Key))
        {
            Problem(at, $"has {name} twice", name);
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

            var value = values.TryGetValue(field.Name, out var given) && !field.Blank(given) ? given : field.Default;
            if (value is { } read)
            {
                bound[field] = field.ReadValue(read, Join(at, field.Name), this);
            }
            else
            {
                Problem(at, $"has no {field.Name}, the {field.Purpose}");
            }
        }

        return new BoundFields(bound);
    }
}
