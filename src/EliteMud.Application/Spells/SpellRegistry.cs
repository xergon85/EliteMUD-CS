using System.Reflection;
using EliteMud.Application.Effects;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Scripting;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Spells;

/// <summary>
/// The spells that can be cast: those written as a class, found by reflection, and those the content makes of effects
/// (<see cref="EffectSpell"/>). A spell the content defines but that can't be cast is warned about and left out, so
/// neither cast nor setspell offers it; characters keep knowing it. Each reason is a finding too
/// (<see cref="Findings"/>).
///
/// Thread-safety: Dictionary is built once in constructor and never modified.
/// </summary>
public sealed class SpellRegistry
{
    private readonly SortedDictionary<int, ISpellHandler> _spells = new();
    private readonly List<SpellFinding> _findings = [];

    public SpellRegistry(
        SpellMetadataRegistry metadataRegistry, FormulaEvaluator formulaEvaluator, EffectCatalog effects,
        ILogger<SpellRegistry> log)
    {
        var written = DiscoverSpells(metadataRegistry, formulaEvaluator, log);
        foreach (var definition in metadataRegistry.GetAll())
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
                problems = definition.Effects is [var first, ..]
                    ?
                    [
                        first.Adapted
                            ? new ContentProblem(first.At, $"it has a {first.At}, and {spell.GetType().Name} is written for it in code")
                            : new ContentProblem("effects", $"it has effects, and {spell.GetType().Name} is written for it in code")
                    ]
                    : null;
            }
            else if (EffectSpell.TryBind(definition, effects, out var effectSpell, out problems))
            {
                spell = effectSpell;
            }

            if (problems != null)
            {
                log.LogWarning(
                    "Spell {Id} '{Name}' can't be cast: {Why}. Neither cast nor setspell offers it.",
                    definition.Id, definition.Name, string.Join("; ", problems.Select(problem => problem.Message)));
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
    public int Refused { get; }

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
    /// the content doesn't define is left out, with a warning, before it is made.
    /// </summary>
    /// <exception cref="InvalidOperationException">If two classes are written for one number</exception>
    private Dictionary<SpellId, ISpellHandler> DiscoverSpells(
        SpellMetadataRegistry metadataRegistry, FormulaEvaluator formulaEvaluator, ILogger log)
    {
        var spells = new Dictionary<SpellId, ISpellHandler>();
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
                log.LogWarning("Spell {Id}: {Class} {Why}. Neither cast nor setspell offers it.",
                    number.Value, type.Name, why);
                _findings.Add(new SpellFinding(
                    ContentSeverity.Warning, SpellFinding.LeftOut, null, "", number.Value, null, $"{type.Name} {why}"));
                continue;
            }

            // Instantiate the spell with SpellMetadataRegistry and FormulaEvaluator parameters
            spells[number] = (ISpellHandler)Activator.CreateInstance(type, metadataRegistry, formulaEvaluator)!;
        }

        return spells;
    }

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
