using EliteMud.Application.Characters;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>Restore this many hit points: what a heal comes to for one use.</summary>
public readonly record struct Heal(int Amount);

/// <summary>The hit points a heal restored, and whether they got someone who was stunned or worse on their feet.</summary>
public readonly record struct Healed(int Restored, bool RegainedConsciousness = false);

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
        SkillMessage[] heal = target == use.Actor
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
        return healed.RegainedConsciousness
            ? heal.Concat(RegainConsciousness.Messages(use.Actor, target))
            : heal;
    }
}

/// <summary>Applies a heal to anyone, players and mobs alike.</summary>
public sealed class HealHandler(EffectiveStats stats) : IEffectHandler<FriendlyUse, Heal, Healed>
{
    /// <summary>
    /// Heals the target up to their maximum. What that does to them, <see cref="ICombatant.RestoreHitPoints"/> decides:
    /// it never takes hit points away, since hurting someone takes an attack.
    /// </summary>
    public Healed Apply(Heal heal, FriendlyUse use)
    {
        var restored = use.Target.RestoreHitPoints(heal.Amount, stats.Read<MaxHit>(use.Target).Value);
        return new Healed(restored.Amount, restored.RegainedConsciousness);
    }
}
