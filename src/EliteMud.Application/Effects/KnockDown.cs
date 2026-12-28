using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Effects;

/// <summary>Someone falls, the attacker or else the victim: what a fall comes to for one use.</summary>
public sealed record KnockDown(bool Attacker, Position To);

/// <summary>Whether they fell: whoever is stunned or worse lies there already.</summary>
public sealed record KnockedDown(bool Fell);

/// <summary>
/// <c>fall</c> in the content: someone ends up on the ground, such as whoever misses with a bash (legacy do_bash,
/// act.offensive.c:571). A victim who is hurt by what knocks them down falls with the damage instead
/// (<see cref="Damage.FallsTo"/>).
/// </summary>
public sealed class FallEffect : EffectKind<HostileUse, KnockDown, KnockedDown>
{
    /// <summary>The positions someone can be knocked down to.</summary>
    internal static readonly IReadOnlyList<Position> Downs =
        [Position.Stunned, Position.Sleeping, Position.Resting, Position.Sitting];

    private static readonly NamedField<bool> Who = new("who", "one who falls",
    [
        KeyValuePair.Create("self", true),
        KeyValuePair.Create("victim", false)
    ]);

    private static readonly NamedField<Position> To = new("to", "position they fall to",
        Downs.Select(down => KeyValuePair.Create(down.ToString(), down)));

    public override string Kind => "fall";

    public override string Purpose => "puts the attacker or the victim on the ground";

    public override IReadOnlyList<EffectField> Fields => [Who, To];

    public override bool ForSkillsOnly => true;

    protected override KnockDown Resolve(BoundFields fields, HostileUse use) => new(fields.Get(Who), fields.Get(To));

    /// <summary>Not when it is the attacker who falls: whoever misses a bash falls also if the victim has fled.</summary>
    protected override bool OnTarget(KnockDown fall) => !fall.Attacker;

    /// <summary>Nothing: the texts of what it belongs to say who fell.</summary>
    protected override IEnumerable<SkillMessage> Tell(KnockedDown result, HostileUse use, EffectOwner owner) => [];
}

/// <summary>Leaves the stunned and worse as they are, so a fall helps nobody up.</summary>
public sealed class FallHandler : IEffectHandler<HostileUse, KnockDown, KnockedDown>
{
    public KnockedDown Apply(KnockDown fall, HostileUse use)
    {
        var who = fall.Attacker ? use.Attack.Attacker : use.Attack.Victim;
        if (who.Position <= Position.Stunned)
        {
            return new KnockedDown(false);
        }

        who.Position = fall.To;
        return new KnockedDown(true);
    }
}
