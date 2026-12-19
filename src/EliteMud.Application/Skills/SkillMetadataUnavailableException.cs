using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>Signal used by a handler constructor when its definition is not part of this game's content.</summary>
internal sealed class SkillMetadataUnavailableException(SkillId skillId)
    : InvalidOperationException($"Skill metadata for {skillId.Value} isn't available")
{
    public SkillId SkillId { get; } = skillId;
}
