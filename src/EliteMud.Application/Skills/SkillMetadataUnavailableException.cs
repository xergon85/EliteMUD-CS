using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>Signal used by a handler constructor when its definition is not part of this game's content.</summary>
internal sealed class SkillMetadataUnavailableException(SkillType skillType)
    : InvalidOperationException($"Skill metadata for {skillType} isn't available")
{
    public SkillType SkillType { get; } = skillType;
}
