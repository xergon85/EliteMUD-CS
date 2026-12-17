using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>Restore this many hit points: what a heal comes to for one use.</summary>
public readonly record struct Heal(int Amount);

/// <summary>The hit points a heal restored.</summary>
public readonly record struct Healed(int Restored);

/// <summary><c>heal</c> in the content (legacy mag_points, magic.c:415).</summary>
public sealed class HealEffect : EffectKind<FriendlyUse, Heal, Healed>
{
    /// <summary>Hit points, at the level whoever uses it supplies: a caster's own; each use rolls afresh.</summary>
    public static readonly NumberField<LevelInputs> Amount = new("amount", "hit points to restore", Randomness.Allowed);

    public override string Kind => "heal";

    public override string Purpose => "restores hit points, up to the target's maximum";

    public override IReadOnlyList<EffectField> Fields => [Amount];

    protected override Heal Resolve(BoundFields fields, FriendlyUse use) =>
        new(fields.Get(Amount).At(new LevelInputs(use.Level)));

    protected override IEnumerable<SkillMessage> Tell(Healed healed, FriendlyUse use, EffectOwner owner)
    {
        var (name, target) = (owner.Name, use.Target);
        return target == use.Actor
            ?
            [
                new(SkillMessageTarget.Actor,
                    $"You cast $t and heal yourself for {healed.Restored} hit points.", Text: name),
                new(SkillMessageTarget.Others, "$n casts $t on $mself.", Text: name)
            ]
            :
            [
                new(SkillMessageTarget.Actor,
                    $"You cast $t on $N, healing them for {healed.Restored} hit points.", target, name),
                new(SkillMessageTarget.Victim,
                    $"$n casts $t on you, healing you for {healed.Restored} hit points.", target, name),
                new(SkillMessageTarget.Others, "$n casts $t on $N.", target, name)
            ];
    }
}

/// <summary>Applies a heal to anyone, players and mobs alike.</summary>
public sealed class HealHandler(EffectiveStats stats) : IEffectHandler<FriendlyUse, Heal, Healed>
{
    /// <summary>
    /// Heals the target up to their maximum. A heal never takes hit points away: below 0 it restores nothing, since
    /// hurting someone takes an attack, and a target above their maximum, as after changing out of regeneration gear,
    /// keeps what they have.
    /// </summary>
    public Healed Apply(Heal heal, FriendlyUse use)
    {
        var target = use.Target;
        // A mob's maximum can be more than hit points can hold
        var maximum = Math.Min(stats.Read<MaxHit>(target).Value, short.MaxValue);
        var before = target.HitPoints;
        target.HitPoints = (short)Math.Max(before, Math.Min((long)before + Math.Max(heal.Amount, 0), maximum));
        return new Healed(target.HitPoints - before);
    }
}
