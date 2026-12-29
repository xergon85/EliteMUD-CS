using EliteMud.Application.Skills;

namespace EliteMud.Application.Effects;

/// <summary>Do what another skill came to for one use.</summary>
public sealed record OtherSkill(PreparedUse Use);

/// <summary>What the other skill did, hit or miss, as it tells it.</summary>
public sealed record SkillUsed(IReadOnlyList<SkillMessage> Messages);

/// <summary>
/// <c>use_skill</c> in the content: a whole other skill, with its checks, effects and texts, and its own chance to make
/// whoever uses it better at it. What that skill requires, its position and its wait are left out: the skill with the
/// effect has its own. It is worked out with the use, before anything of either skill happens.
/// </summary>
/// <param name="skills">The game's skills, asked for at the use: the other skill may be bound after this effect</param>
public sealed class UseSkillEffect(Func<AttackSkills> skills) : EffectKind<HostileUse, OtherSkill, SkillUsed>
{
    private static readonly TextField Skill = new("skill", "slug of the skill to use");

    public override string Kind => "use_skill";

    public override string Purpose => "uses another skill on the same enemy, with its own rolls, damage and texts";

    public override IReadOnlyList<EffectField> Fields => [Skill];

    public override bool ForSkillsOnly => true;

    protected override EffectField<string> SkillField => Skill;

    protected override OtherSkill Resolve(BoundFields fields, HostileUse use) =>
        new(skills().Named(fields.Get(Skill)).Prepare(use.Attack));

    /// <summary>The hit of the skill it belongs to, which leads to the other skill, and then the other's own texts.</summary>
    protected override IEnumerable<SkillMessage> Tell(SkillUsed result, HostileUse use, EffectOwner owner) =>
        owner is { Missed: false, Texts: { } texts }
            ? use.Attack.Messages(texts.Hit).Concat(result.Messages)
            : result.Messages;
}

/// <summary>How a skill uses another: it does what was worked out.</summary>
public sealed class UseSkillHandler : IEffectHandler<HostileUse, OtherSkill, SkillUsed>
{
    public SkillUsed Apply(OtherSkill other, HostileUse use) => new(other.Use.Apply());
}
