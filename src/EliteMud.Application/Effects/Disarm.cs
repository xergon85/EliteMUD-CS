using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Effects;

/// <summary>Knock what the victim wields out of their hand.</summary>
public sealed record Disarm;

/// <summary>Whether anything fell: nothing does from empty hands.</summary>
public sealed record Disarmed(bool Fell);

/// <summary>
/// <c>disarm</c> in the content: what the victim wields, in one hand or both, ends up on the floor of the room they are in,
/// whatever it is (legacy do_disarm, act.offensive.c:797). What they hold in the other hand stays.
/// </summary>
public sealed class DisarmEffect : EffectKind<HostileUse, Disarm, Disarmed>
{
    public override string Kind => "disarm";

    public override string Purpose => "knocks what the victim wields to the floor";

    public override IReadOnlyList<EffectField> Fields => [];

    public override bool ForSkillsOnly => true;

    protected override Disarm Resolve(BoundFields fields, HostileUse use) => new();

    /// <summary>Nothing: the texts of what it belongs to say it.</summary>
    protected override IEnumerable<SkillMessage> Tell(Disarmed result, HostileUse use, EffectOwner owner) => [];
}

/// <param name="world">Where the floor is, asked for at the use: content is bound before there is a world</param>
public sealed class DisarmHandler(Func<IWorldState> world) : IEffectHandler<HostileUse, Disarm, Disarmed>
{
    public Disarmed Apply(Disarm disarm, HostileUse use)
    {
        var victim = use.Attack.Victim;
        return new Disarmed(victim.WieldedSlot() is { } slot && world().DropEquipment(victim, slot));
    }
}
