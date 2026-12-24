using EliteMud.Application.Effects;
using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Application.Spells;

/// <summary>
/// The spells that can be cast: those the content makes of effects the game has (<see cref="EffectSpell"/>). A spell
/// the content defines but that can't be cast is left out, so cast doesn't offer it; characters keep knowing it, and
/// skillset can still set how well. Each reason is a finding (<see cref="Findings"/>), which is all it tells: startup logs them, and
/// --validate prints them.
///
/// Thread-safety: Dictionary is built once in constructor and never modified.
/// </summary>
public sealed class SpellRegistry
{
    private readonly SortedDictionary<int, ISpellHandler> _spells = new();
    private readonly List<SpellFinding> _findings = [];
    private readonly List<ISpellHandler> _validationSpells = [];

    public SpellRegistry(SpellMetadataRegistry metadataRegistry, EffectCatalog effects)
    {
        Names = metadataRegistry.Names;
        foreach (var definition in metadataRegistry.GetAll())
        {
            if (definition.Status == AbilityStatus.Planned)
            {
                continue;
            }

            IReadOnlyList<ContentProblem>? problems = definition.ContentProblems;
            if (problems.Count == 0 && EffectSpell.TryBind(definition, effects, out var spell, out problems))
            {
                _validationSpells.Add(spell);
                if (definition.Status == AbilityStatus.Active)
                {
                    _spells[definition.Id] = spell;
                }
                continue;
            }

            _findings.AddRange(problems.Select(problem => new SpellFinding(
                ContentSeverity.Error, SpellFinding.CantBeCast, definition.Source?.File,
                problem.Path, definition.Id, definition.Name, problem.Message)));
            Refused++;
        }
    }

    /// <summary>What spells are called, those that can't be cast too (<see cref="SpellMetadataRegistry.Names"/>).</summary>
    public IReadOnlyDictionary<SpellId, string> Names { get; }

    /// <summary>Bound spells, including those disabled, for formula validation.</summary>
    public IReadOnlyList<ISpellHandler> ValidationSpells => _validationSpells;

    /// <summary>Why each spell it left out can't be cast, in the order found.</summary>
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
}
