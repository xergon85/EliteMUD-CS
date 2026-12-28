using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>The skills that can be used as an attack, by their number, and those of them that happen by themselves.</summary>
public sealed class AttackSkills
{
    private readonly Dictionary<SkillId, IAttackSkill> _skills = [];

    public AttackSkills(IEnumerable<IAttackSkill> skills)
    {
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
}
