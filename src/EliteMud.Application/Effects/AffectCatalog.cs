using System.Text.Json;
using EliteMud.Application.Affects;
using EliteMud.Application.Stats;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>The affects that have a file of their own, by the slug an effect names them by, and what is wrong with the rest.</summary>
public sealed class AffectCatalog
{
    /// <summary>What an affect's file is told as, when it has a mistake.</summary>
    private const string Malformed = "Malformed affect";

    public static readonly AffectCatalog Empty = new([], [], new FormulaEvaluator());

    private readonly Dictionary<string, IAffectDefinition> _bySlug = new(StringComparer.Ordinal);
    private readonly HashSet<string> _written;

    /// <param name="affects">The files without a mistake so far, each number and slug once</param>
    /// <param name="written">What every file says it is, those with a mistake too</param>
    /// <param name="stats">The stats an affect can change: the game's catalog unless given</param>
    public AffectCatalog(
        IEnumerable<AffectMetadata> affects, IEnumerable<AffectIdentity> written, FormulaEvaluator formulas,
        IReadOnlyList<StatInfo>? stats = null)
    {
        var identities = written.ToList();
        _written = identities.Select(affect => affect.Slug).OfType<string>().ToHashSet(StringComparer.Ordinal);
        Names = identities.Where(affect => affect is { Id: not null, Name: not null })
            .GroupBy(affect => affect.Id!.Value)
            .ToDictionary(same => AffectSource.File(same.Key), same => same.First().Name!);

        var findings = new List<ContentFinding>();
        var slots = new List<FormulaSlot>();
        foreach (var affect in affects)
        {
            var reader = new FieldReader(
                "affect", affect.Name, path => affect.ModifiersAt + path[AffectParts.Modifiers.Name.Length..], formulas,
                stats ?? StatCatalog.All);
            var bonuses = Bonuses(affect, reader);
            if (reader.Problems.Count > 0)
            {
                findings.AddRange(reader.Problems.Select(problem => Finding(
                    affect.Source.File, problem.Path, affect.Id, affect.Name, problem.Message)));
                continue;
            }

            _bySlug.Add(affect.Slug, new FileAffect(affect, bonuses));
            slots.AddRange(reader.Slots.Select(slot => slot with
            {
                Name = Location(affect.Source.File, slot.Name[(affect.Name.Length + 1)..], affect.Id, affect.Name)
            }));
        }

        (Findings, FormulaSlots) = (findings, slots);
    }

    public IReadOnlyCollection<IAffectDefinition> Definitions => _bySlug.Values;

    /// <summary>What affects are called, also those left out for a mistake.</summary>
    public IReadOnlyDictionary<AffectSource, string> Names { get; }

    /// <summary>What is wrong with the modifiers of the affects it was given. Each such affect is left out.</summary>
    public IReadOnlyList<ContentFinding> Findings { get; }

    /// <summary>The affects' formulas, by where they are written.</summary>
    public IReadOnlyList<FormulaSlot> FormulaSlots { get; }

    public IAffectDefinition? Find(string slug) => _bySlug.GetValueOrDefault(slug);

    /// <summary>Why an effect can't give the affect it names: there is none, or its own file has a mistake.</summary>
    internal string WhyNot(string slug) => _written.Contains(slug)
        ? "which is left out for a mistake in its own file"
        : "but no affect has that slug";

    /// <summary>A mistake in an affect's file.</summary>
    /// <param name="path">Where in the file; "" for the file itself</param>
    public static ContentFinding Finding(string file, string path, int? id, string? name, string message) =>
        new(ContentSeverity.Error, Malformed, Location(file, path, id, name), OneLine(message));

    private static string Location(string file, string path, int? id, string? name)
    {
        var who = (id, name) switch
        {
            (null, null) => "",
            (null, _) => $" ('{name}')",
            (_, null) => $" (affect {id})",
            _ => $" (affect {id} '{name}')"
        };
        return OneLine((path.Length == 0 ? file : $"{file}, {path}") + who);
    }

    private static string OneLine(string text) =>
        text.Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");

    private static IReadOnlyList<AffectBonus> Bonuses(AffectMetadata affect, FieldReader reader)
    {
        var at = AffectParts.Modifiers.Name;
        if (affect.Modifiers is { ValueKind: not JsonValueKind.Null } written)
        {
            return AffectParts.Modifiers.Read(written, at, reader);
        }

        if (!affect.Blinds)
        {
            reader.Problem(at, "isn't written, and the affect doesn't blind, so it would do nothing");
        }

        return [];
    }

    /// <summary>An affect as its file writes it. Whoever gives it decides for how long.</summary>
    private sealed class FileAffect(AffectMetadata affect, IReadOnlyList<AffectBonus> bonuses) : IAffectDefinition
    {
        public AffectSource Source { get; } = AffectSource.File(affect.Id);

        public string Name { get; } = new EffectOwner(AffectSource.File(affect.Id), affect.Name).DisplayName;

        public string? Flag { get; } = affect.Blinds ? Blindness.Flag : null;

        public string? ToCharMessage => null;

        public string? ToRoomMessage => null;

        public string? WearOffMessage { get; } = affect.WearOff;

        public IReadOnlyList<AffectBonus> Bonuses { get; } = [.. bonuses];

        public int Duration(int level) =>
            throw new InvalidOperationException($"{Name}: whoever gives it decides for how long.");
    }
}

/// <summary>An affect with a file of its own, by its slug.</summary>
internal sealed class AffectField(string name, string purpose, AffectCatalog affects)
    : EffectField<IAffectDefinition>(name, purpose)
{
    public override string Takes => "the slug of an affect with a file of its own";

    internal override IAffectDefinition Read(JsonElement value, string at, FieldReader reader)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            return reader.Malformed<IAffectDefinition>(at, value, Takes);
        }

        var slug = value.GetString()!;
        var affect = affects.Find(slug);
        if (affect is null)
        {
            reader.Problem(at, $"is '{slug}', {affects.WhyNot(slug)}");
        }

        return affect!;
    }
}
