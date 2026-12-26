using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>The skills that can be used as an attack, by their number.</summary>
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
    }

    /// <summary>Every kind there is in the game's own code.</summary>
    public static IEnumerable<Type> Kinds => typeof(IAttackSkill).Assembly
        .GetTypes()
        .Where(type => type is { IsAbstract: false, IsInterface: false } && typeof(IAttackSkill).IsAssignableFrom(type));

    /// <summary>The skill with that number, or null when nothing handles it as an attack.</summary>
    public IAttackSkill? ForAttack(SkillId id) => _skills.GetValueOrDefault(id);
}
