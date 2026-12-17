using System.Reflection;
using EliteMud.Application.Effects;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>
/// The spells that can be cast: those written as a class, found by reflection, and those the content makes of effects
/// (<see cref="EffectSpell"/>). A spell the content defines but that can't be cast is left out, so neither cast nor
/// setspell offers it; characters keep knowing it. Each reason is a finding (<see cref="Findings"/>), which is all it
/// tells: startup logs them, and --validate prints them.
///
/// Thread-safety: Dictionary is built once in constructor and never modified.
/// </summary>
public sealed class SpellRegistry
{
    private readonly SortedDictionary<int, ISpellHandler> _spells = new();
    private readonly List<SpellFinding> _findings = [];

    public SpellRegistry(
        SpellMetadataRegistry metadataRegistry, FormulaEvaluator formulaEvaluator, EffectCatalog effects)
    {
        var (written, wrongTarget) = DiscoverSpells(metadataRegistry, formulaEvaluator);
        foreach (var definition in metadataRegistry.GetAll().Where(definition => !wrongTarget.Contains(definition.Id)))
        {
            IReadOnlyList<ContentProblem>? problems;
            ISpellHandler? spell = null;
            if (definition.ContentProblems.Count > 0)
            {
                problems = definition.ContentProblems;
            }
            else if (written.TryGetValue(new SpellId(definition.Id), out spell))
            {
                // An adapted effect is told at the older field it was made from, which the file has
                problems = definition.Effects switch
                {
                    null => null,
                    [{ Adapted: true } first, ..] =>
                        [new ContentProblem(first.At, $"it has a {first.At}, and {spell.GetType().Name} is written for it in code")],
                    _ =>
                    [
                        new ContentProblem(definition.WrittenAs("effects"),
                            $"it has effects, and {spell.GetType().Name} is written for it in code")
                    ]
                };
            }
            else if (EffectSpell.TryBind(definition, effects, out var effectSpell, out problems))
            {
                spell = effectSpell;
            }

            if (problems != null)
            {
                _findings.AddRange(problems.Select(problem => new SpellFinding(
                    ContentSeverity.Error, SpellFinding.CantBeCast, definition.Source?.File,
                    Join(definition.Source?.Path, problem.Path), definition.Id, definition.Name, problem.Message)));
                Refused++;
                continue;
            }

            _spells[definition.Id] = spell!;
        }
    }

    /// <summary>Why each spell it left out can't be cast, and each class it couldn't make, in the order found.</summary>
    public IReadOnlyList<SpellFinding> Findings => _findings;

    /// <summary>How many spells the content defines that can't be cast.</summary>
    public int Refused { get; private set; }

    /// <summary>
    /// The spell someone typed, by its number or its name. The start of a name works too; if several fit, the lowest
    /// number wins (legacy search_block, interpreter.c:671). Only spells that can be cast are found.
    /// </summary>
    public ISpellHandler? Find(string typed)
    {
        if (int.TryParse(typed, out var number))
        {
            return _spells.GetValueOrDefault(number);
        }

        return typed.Length == 0
            ? null
            : _spells.Values.FirstOrDefault(spell => spell.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Every spell that can be cast, by number.</summary>
    public IReadOnlyCollection<ISpellHandler> GetAllSpells()
    {
        return _spells.Values;
    }

    /// <summary>
    /// Every spell written as a class in EliteMud.Application, by number. Each takes its metadata from the registry; one
    /// the content doesn't define is left out, with a warning finding, before it is made.
    /// </summary>
    /// <exception cref="InvalidOperationException">If two classes are written for one number</exception>
    private (Dictionary<SpellId, ISpellHandler> Spells, HashSet<int> WrongTarget) DiscoverSpells(
        SpellMetadataRegistry metadataRegistry, FormulaEvaluator formulaEvaluator)
    {
        var spells = new Dictionary<SpellId, ISpellHandler>();
        var wrongTarget = new HashSet<int>();
        var numbers = new Dictionary<SpellId, Type>();
        var assembly = Assembly.GetExecutingAssembly(); // EliteMud.Application

        var spellTypes = assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ISpellHandler).IsAssignableFrom(t))
            .Where(t => t != typeof(EffectSpell)); // made from the content, not written for one spell

        foreach (var type in spellTypes)
        {
            var number = Number(type);
            if (!numbers.TryAdd(number, type))
            {
                throw new InvalidOperationException(
                    $"Duplicate spell registration for spell {number.Value}: {numbers[number].Name} and {type.Name}");
            }

            if (!metadataRegistry.HasSpell(number))
            {
                const string why = "is written for it in code, and the content has no definition of it to use";
                _findings.Add(new SpellFinding(
                    ContentSeverity.Warning, SpellFinding.LeftOut, null, "", number.Value, null, $"{type.Name} {why}"));
                continue;
            }

            // The class is written for one target: a definition that gives another, or none, leaves the spell out
            var definition = metadataRegistry.Get(number)!;
            var target = Target(type);
            var leftOut = definition.TargetTypeLeftOut;
            if (leftOut is not null
                || !string.Equals(definition.TargetType, target.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                _findings.Add(new SpellFinding(
                    ContentSeverity.Error, SpellFinding.CantBeCast, definition.Source?.File,
                    Join(definition.Source?.Path, definition.WrittenAs("targetType")), definition.Id,
                    definition.Name,
                    $"{leftOut ?? $"is '{definition.TargetType}'"}; {type.Name} is written for {target}"));
                wrongTarget.Add(definition.Id);
                Refused++;
                continue;
            }

            // Instantiate the spell with SpellMetadataRegistry and FormulaEvaluator parameters
            spells[number] = (ISpellHandler)Activator.CreateInstance(type, metadataRegistry, formulaEvaluator)!;
        }

        return (spells, wrongTarget);
    }

    /// <summary>The target a spell class is written for, which it has before it is made.</summary>
    private static SpellTargetType Target(Type type) => (SpellTargetType)type
        .GetProperty(nameof(IWrittenSpell.Target), BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

    /// <summary>The number a spell class is written for, which it has before it is made.</summary>
    /// <exception cref="InvalidOperationException">If it isn't an <see cref="IWrittenSpell"/></exception>
    private static SpellId Number(Type type) => typeof(IWrittenSpell).IsAssignableFrom(type)
        ? (SpellId)type.GetProperty(nameof(IWrittenSpell.Number), BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!
        : throw new InvalidOperationException(
            $"{type.Name} is a spell class without a number of its own: make it an {nameof(IWrittenSpell)}");

    /// <summary>A path inside a definition, from where the definition is: "spells[1]" and "effects[0]".</summary>
    private static string Join(string? at, string path) =>
        string.IsNullOrEmpty(at) ? path : path.Length == 0 ? at : $"{at}.{path}";
}
