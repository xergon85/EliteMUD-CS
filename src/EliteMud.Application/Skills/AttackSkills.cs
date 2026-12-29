using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>The skills that can be used as an attack, by their number, and those of them that happen by themselves.</summary>
public sealed class AttackSkills
{
    private readonly Dictionary<SkillId, IAttackSkill> _skills = [];
    private readonly AbilityCatalog<SkillId>? _catalog;

    /// <param name="catalog">The skills' slugs; without it none can be found by its slug</param>
    public AttackSkills(IEnumerable<IAttackSkill> skills, AbilityCatalog<SkillId>? catalog = null)
    {
        _catalog = catalog;
        foreach (var skill in skills)
        {
            if (!_skills.TryAdd(skill.Id, skill))
            {
                throw new InvalidOperationException(
                    $"Duplicate attack skill registration for {skill.Id.Value}: " +
                    $"{_skills[skill.Id].GetType().Name} and {skill.GetType().Name}");
            }
        }

        Triggers = _skills.Values
            .Select(skill => skill.Trigger)
            .OfType<Trigger>()
            .OrderBy(trigger => trigger.Skill.Value)
            .ToList();
    }

    /// <summary>The skills' own triggers, by number, found once: few skills have one. Legacy tries them in that order.</summary>
    public IReadOnlyList<Trigger> Triggers { get; }

    /// <summary>The skill with that number, or null when nothing handles it as an attack.</summary>
    public IAttackSkill? ForAttack(SkillId id) => _skills.GetValueOrDefault(id);

    /// <summary>The skill with that slug.</summary>
    /// <exception cref="InvalidOperationException">If nothing handles one by that slug as an attack</exception>
    public IAttackSkill Named(string slug) =>
        _catalog is not null && _catalog.TryResolve(slug, out var id) && ForAttack(id) is { } skill
            ? skill
            : throw new InvalidOperationException($"No skill '{slug}' can be used as an attack.");
}
