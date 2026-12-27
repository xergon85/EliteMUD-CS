using System.Reflection;
using EliteMud.Application.Combat;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Skills;

/// <summary>
/// Central registry for all skill handlers (active and passive).
/// Auto-discovers skill implementations via reflection and provides dependency-injected access.
/// 
/// Design:
/// - Active skills (ISkillHandler) are triggered by player commands (kick, bash, etc.)
/// - Passive skills (IPassiveSkillHandler) are triggered automatically (dodge, parry, etc.)
/// - Both are registered together for unified skill discovery and metadata access
/// 
/// Thread-safety: All dictionaries are built once in constructor and never modified.
/// </summary>
public sealed class SkillRegistry
{
    private readonly Dictionary<SkillId, ISkillHandler> _activeSkills;
    private readonly Dictionary<SkillId, IPassiveSkillHandler> _passiveSkills;
    private readonly HashSet<SkillId> _available = [];
    private readonly SkillMetadataRegistry _metadata;

    public SkillRegistry(SkillMetadataRegistry metadataRegistry, FormulaEvaluator formulaEvaluator)
    {
        _metadata = metadataRegistry;
        var active = DiscoverActiveSkills(metadataRegistry, formulaEvaluator);
        var passive = DiscoverPassiveSkills(metadataRegistry, formulaEvaluator);
        var extraAttacks = AttackPass.ExtraAttackSkills.ToHashSet();
        var formulas = new List<FormulaSlot>();
        var findings = new List<SkillFinding>();

        foreach (var definition in metadataRegistry.GetAll())
        {
            var id = definition.Id;
            if (definition.Status == AbilityStatus.Planned)
            {
                continue;
            }

            var activeHandler = active.GetValueOrDefault(id);
            var passiveHandler = passive.GetValueOrDefault(id);
            if (activeHandler is null && passiveHandler is null && !extraAttacks.Contains(id))
            {
                findings.Add(Finding(definition, "id", "has no executable skill implementation"));
                continue;
            }

            var firstFinding = findings.Count;
            foreach (var source in new object?[] { activeHandler, passiveHandler }.OfType<IFormulaSource>())
            {
                foreach (var slot in source.FormulaSlots)
                {
                    var path = FormulaPath(definition, slot.Name);
                    var finding = Finding(definition, path, "needs a formula");
                    if (string.IsNullOrWhiteSpace(slot.Formula))
                    {
                        findings.Add(finding);
                    }
                    else
                    {
                        formulas.Add(slot with { Name = finding.Location });
                    }
                }
            }

            if (definition.Status == AbilityStatus.Active && firstFinding == findings.Count)
            {
                _available.Add(id);
            }
        }

        Findings = findings;
        ValidationFormulas = formulas;
        _activeSkills = active.Where(pair => _available.Contains(pair.Key)).ToDictionary();
        _passiveSkills = passive.Where(pair => _available.Contains(pair.Key)).ToDictionary();
    }

    public IReadOnlyList<SkillFinding> Findings { get; }

    /// <summary>Formulas used by implemented skills, including intentionally disabled definitions.</summary>
    public IReadOnlyList<FormulaSlot> ValidationFormulas { get; }

    /// <summary>Loaded, implemented skills with active status.</summary>
    public int AvailableCount => _available.Count;

    public bool IsAvailable(SkillId skillId) => _available.Contains(skillId);

    public SkillMetadata? Metadata(SkillId skillId) => _metadata.GetById(skillId);

    private static SkillFinding Finding(SkillMetadata skill, string field, string message) =>
        new(ContentSeverity.Error, SkillFinding.MalformedSkill, skill.Source?.File, field, skill.Id.Value, skill.Name,
            message);

    private static string FormulaPath(SkillMetadata skill, string slot)
    {
        var prefix = $"{skill.Name}.";
        var field = slot.StartsWith(prefix, StringComparison.Ordinal) ? slot[prefix.Length..] : slot;
        var mechanics = skill.FieldNames.GetValueOrDefault("mechanics", "mechanics");
        return $"{mechanics}.{skill.Mechanics?.WrittenAs(field) ?? field}";
    }

    /// <summary>
    /// Get an active skill handler by type.
    /// Throws if skill is not registered.
    /// </summary>
    public ISkillHandler GetActiveSkill(SkillId skillId)
    {
        if (_activeSkills.TryGetValue(skillId, out var skill))
        {
            return skill;
        }

        throw new InvalidOperationException($"Active skill {skillId.Value} is not registered");
    }

    /// <summary>
    /// Get a passive skill handler by type.
    /// Throws if skill is not registered.
    /// </summary>
    public IPassiveSkillHandler GetPassiveSkill(SkillId skillId)
    {
        if (_passiveSkills.TryGetValue(skillId, out var skill))
        {
            return skill;
        }

        throw new InvalidOperationException($"Passive skill {skillId.Value} is not registered");
    }

    /// <summary>
    /// Try to get an active skill handler by type.
    /// Returns false if skill is not registered.
    /// </summary>
    public bool TryGetActiveSkill(SkillId skillId, out ISkillHandler? skill)
    {
        return _activeSkills.TryGetValue(skillId, out skill);
    }

    /// <summary>
    /// Try to get a passive skill handler by type.
    /// Returns false if skill is not registered.
    /// </summary>
    public bool TryGetPassiveSkill(SkillId skillId, out IPassiveSkillHandler? skill)
    {
        return _passiveSkills.TryGetValue(skillId, out skill);
    }

    /// <summary>
    /// Get all registered active skills.
    /// </summary>
    public IReadOnlyCollection<ISkillHandler> GetAllActiveSkills()
    {
        return _activeSkills.Values;
    }

    /// <summary>
    /// Get all registered passive skills.
    /// </summary>
    public IReadOnlyCollection<IPassiveSkillHandler> GetAllPassiveSkills()
    {
        return _passiveSkills.Values;
    }

    /// <summary>
    /// Auto-discover all ISkillHandler implementations via reflection.
    /// Searches EliteMud.Application assembly for concrete classes implementing ISkillHandler.
    /// </summary>
    private static Dictionary<SkillId, ISkillHandler> DiscoverActiveSkills(SkillMetadataRegistry metadataRegistry, FormulaEvaluator formulaEvaluator)
    {
        var skills = new Dictionary<SkillId, ISkillHandler>();
        var assembly = Assembly.GetExecutingAssembly(); // EliteMud.Application

        var handlerTypes = assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ISkillHandler).IsAssignableFrom(t));

        foreach (var type in handlerTypes)
        {
            ISkillHandler? skill;
            try
            {
                skill = Activator.CreateInstance(type, metadataRegistry, formulaEvaluator) as ISkillHandler;
            }
            catch (TargetInvocationException error) when (error.InnerException is SkillMetadataUnavailableException)
            {
                continue;
            }

            if (skill is not null)
            {
                if (skills.TryGetValue(skill.SkillId, out var skill1))
                {
                    throw new InvalidOperationException(
                        $"Duplicate active skill registration for {skill.SkillId.Value}: " +
                        $"{skill1.GetType().Name} and {type.Name}");
                }

                skills[skill.SkillId] = skill;
            }
        }

        return skills;
    }

    /// <summary>
    /// Auto-discover all IPassiveSkillHandler implementations via reflection.
    /// Searches EliteMud.Application assembly for concrete classes implementing IPassiveSkillHandler.
    /// </summary>
    private static Dictionary<SkillId, IPassiveSkillHandler> DiscoverPassiveSkills(SkillMetadataRegistry metadataRegistry, FormulaEvaluator formulaEvaluator)
    {
        var skills = new Dictionary<SkillId, IPassiveSkillHandler>();

        // Passive skills now live in EliteMud.Application (same as active skills for easier maintenance)
        var assembly = typeof(SkillRegistry).Assembly;

        var handlerTypes = assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IPassiveSkillHandler).IsAssignableFrom(t));

        foreach (var type in handlerTypes)
        {
            IPassiveSkillHandler? skill;
            try
            {
                skill = Activator.CreateInstance(type, metadataRegistry, formulaEvaluator) as IPassiveSkillHandler;
            }
            catch (TargetInvocationException error) when (error.InnerException is SkillMetadataUnavailableException)
            {
                continue;
            }

            if (skill is not null)
            {
                if (skills.TryGetValue(skill.SkillId, out var skill1))
                {
                    throw new InvalidOperationException(
                        $"Duplicate passive skill registration for {skill.SkillId.Value}: " +
                        $"{skill1.GetType().Name} and {type.Name}");
                }

                skills[skill.SkillId] = skill;
            }
        }

        return skills;
    }

}
