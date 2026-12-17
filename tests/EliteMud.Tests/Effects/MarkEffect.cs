using EliteMud.Application.Effects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Tests.Effects;

/// <summary>Mark the target with this number: an effect only the tests have, to show a second one needs no new code.</summary>
public readonly record struct Mark(int Value);

/// <summary>The number a mark left.</summary>
public readonly record struct Marked(int Value);

/// <summary><c>test-mark</c>: its value is a formula at the level supplied.</summary>
public sealed class MarkEffect : EffectKind<FriendlyUse, Mark, Marked>
{
    private static readonly NumberField<LevelInputs> Value = new("value", "the number to mark with", Randomness.Allowed);

    public override string Kind => "test-mark";

    public override string Purpose => "marks the target with a number";

    public override IReadOnlyList<EffectField> Fields => [Value];

    protected override Mark Resolve(BoundFields fields, FriendlyUse use) =>
        new(fields.Get(Value).At(new LevelInputs(use.Level)));

    protected override IEnumerable<SkillMessage> Tell(Marked marked, FriendlyUse use, EffectOwner owner) =>
        [new(SkillMessageTarget.Actor, $"Your $t marks $N with {marked.Value}.", use.Target, owner.Name)];
}

public sealed class MarkHandler : IEffectHandler<FriendlyUse, Mark, Marked>
{
    public Marked Apply(Mark mark, FriendlyUse use) => new(mark.Value);
}
