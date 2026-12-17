using EliteMud.Application.Combat;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>Do this much damage, unless it is resisted; the save named, if any, halves it: what damage comes to for one use.</summary>
public sealed record Damage(int Amount, SaveChoice Save);

/// <summary>What came of damage. These are all the cases there are.</summary>
public abstract record DamageResult
{
    private DamageResult()
    {
    }

    /// <summary>Magic resistance stopped it: no save, no damage and no fight.</summary>
    public sealed record Resisted : DamageResult;

    /// <summary>It hit, if only for 0.</summary>
    /// <param name="Saved">Whether a save halved it</param>
    public sealed record Hit(bool Saved, DamageOutcome Outcome) : DamageResult;
}

/// <summary>
/// <c>damage</c> in the content (legacy mag_damage, magic.c:125). Content chooses how much and which save halves it;
/// what magic resistance and a save do is the handler's.
/// </summary>
public sealed class DamageEffect : EffectKind<HostileUse, Damage, DamageResult>
{
    private static readonly NumberField<LevelInputs> Amount =
        new("amount", "hit points to take away", Randomness.Allowed) { AtLeast = 0 };

    private static readonly SavingThrowField Save = new("save", "saving throw that halves it, or none");

    public override string Kind => "damage";

    public override string Purpose => "takes hit points away from an enemy who doesn't resist it";

    public override IReadOnlyList<EffectField> Fields => [Amount, Save];

    protected override Damage Resolve(BoundFields fields, HostileUse use) =>
        new(fields.Get(Amount).At(new LevelInputs(use.Level)), fields.Get(Save));

    protected override IEnumerable<SkillMessage> Tell(DamageResult result, HostileUse use, EffectOwner owner) =>
        result is DamageResult.Hit(_, var outcome)
            ? use.Attack.Messages(
                    toAttacker: $"Your $t hits $N! [{outcome.Damage}]",
                    toVictim: $"$n casts $t at you! [{outcome.Damage}]",
                    toOthers: $"$n casts $t at $N! [{outcome.Damage}]",
                    owner.Name)
                .Concat(outcome.Messages)
            : use.Attack.Messages(
                toAttacker: "Your magic fails to affect $N.",
                toVictim: "$n's magic fails to affect you.",
                toOthers: "$n's spell fails to affect $N.");
}

/// <summary>
/// How magic hurts anyone, players and mobs alike: magic resistance first, then the save, then the hit itself, which
/// <see cref="CombatDamage"/> deals as it does any other.
/// </summary>
/// <param name="combat">The game's combat, asked for at the hit: content is bound before there is a world to fight in</param>
public sealed class DamageHandler(EffectiveStats stats, Func<CombatDamage> combat)
    : IEffectHandler<HostileUse, Damage, DamageResult>
{
    public DamageResult Apply(Damage damage, HostileUse use)
    {
        var victim = use.Attack.Victim;
        if (stats.MagicResists(victim))
        {
            return new DamageResult.Resisted();
        }

        var saved = damage.Save is SaveChoice.Against(var save) && stats.Saves(victim, save);
        return new DamageResult.Hit(saved, combat().Apply(use.Attack, saved ? damage.Amount / 2 : damage.Amount));
    }
}
