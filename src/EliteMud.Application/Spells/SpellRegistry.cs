using System.Reflection;
using EliteMud.Application.Effects;
using EliteMud.Game;
using EliteMud.Scripting;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Spells;

/// <summary>
/// The spells that can be cast: those written as a class, found by reflection, and those the content makes of effects
/// (<see cref="EffectSpell"/>). A spell the content defines but that can't be cast is warned about and left out, so
/// neither cast nor setspell offers it; characters keep knowing it.
///
/// Thread-safety: Dictionary is built once in constructor and never modified.
/// </summary>
public sealed class SpellRegistry
{
    private readonly SortedDictionary<int, ISpellHandler> _spells = new();

    public SpellRegistry(
        SpellMetadataRegistry metadataRegistry, FormulaEvaluator formulaEvaluator, EffectCatalog effects,
        ILogger<SpellRegistry> log)
    {
        var written = DiscoverSpells(metadataRegistry, formulaEvaluator);
        foreach (var definition in metadataRegistry.GetAll())
        {
            string? why;
            ISpellHandler? spell = null;
            if (definition.ContentProblems.Count > 0)
            {
                why = string.Join("; ", definition.ContentProblems);
            }
            else if (written.TryGetValue(new SpellId(definition.Id), out spell))
            {
                why = definition.Effects == null
                    ? null
                    : $"it has effects, and {spell.GetType().Name} is written for it in code";
            }
            else if (EffectSpell.TryBind(definition, effects, out var effectSpell, out why))
            {
                spell = effectSpell;
            }

            if (why != null)
            {
                log.LogWarning(
                    "Spell {Id} '{Name}' can't be cast: {Why}. Neither cast nor setspell offers it.",
                    definition.Id, definition.Name, why);
                continue;
            }

            _spells[definition.Id] = spell!;
        }
    }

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
    /// Every spell written as a class in EliteMud.Application, by number. Each takes its metadata from the registry.
    /// </summary>
    private static Dictionary<SpellId, ISpellHandler> DiscoverSpells(SpellMetadataRegistry metadataRegistry, FormulaEvaluator formulaEvaluator)
    {
        var spells = new Dictionary<SpellId, ISpellHandler>();
        var assembly = Assembly.GetExecutingAssembly(); // EliteMud.Application

        var spellTypes = assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ISpellHandler).IsAssignableFrom(t))
            .Where(t => t != typeof(EffectSpell)); // made from the content, not written for one spell

        foreach (var type in spellTypes)
        {
            // Instantiate the spell with SpellMetadataRegistry and FormulaEvaluator parameters
            if (Activator.CreateInstance(type, metadataRegistry, formulaEvaluator) is ISpellHandler spell)
            {
                if (spells.TryGetValue(spell.Id, out var existingSpell))
                {
                    throw new InvalidOperationException(
                        $"Duplicate spell registration for spell {spell.Id.Value}: " +
                        $"{existingSpell.GetType().Name} and {type.Name}");
                }

                spells[spell.Id] = spell;
            }
        }

        return spells;
    }
}
