using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>The victim loses this many rounds: what a wait comes to for one use.</summary>
public sealed record Delay(int Rounds);

/// <summary>What the victim lost.</summary>
public sealed record Delayed(int Rounds);

/// <summary><c>wait</c> in the content: the victim can't do anything for a while (legacy WAIT_STATE on the victim).</summary>
public sealed class WaitEffect : EffectKind<HostileUse, Delay, Delayed>
{
    private static readonly NumberField<LevelInputs> Rounds =
        new("rounds", "rounds the victim has to wait", Randomness.Allowed) { AtLeast = 0 };

    public override string Kind => "wait";

    public override string Purpose => "makes the victim wait, and lose as many passes of the round";

    public override IReadOnlyList<EffectField> Fields => [Rounds];

    public override bool ForSkillsOnly => true;

    protected override Delay Resolve(BoundFields fields, HostileUse use) =>
        new(fields.Get(Rounds).At(new LevelInputs(use.Level)));

    /// <summary>Nothing: the texts of what it belongs to say what happened to them.</summary>
    protected override IEnumerable<SkillMessage> Tell(Delayed result, HostileUse use, EffectOwner owner) => [];
}

/// <summary>
/// Waiting is two things: rounds before what they type and trigger is carried out, and passes of the combat round. The
/// passes are only lost by someone in a fight, so the fight must have started.
/// </summary>
public sealed class WaitHandler : IEffectHandler<HostileUse, Delay, Delayed>
{
    public Delayed Apply(Delay wait, HostileUse use)
    {
        use.Attack.Victim.Wait(wait.Rounds);
        use.Attack.Victim.LosePasses(wait.Rounds);
        return new Delayed(wait.Rounds);
    }
}
