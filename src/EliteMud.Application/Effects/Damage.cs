using EliteMud.Application.Combat;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>Do this much damage, unless it is resisted; the save named, if any, halves it: what damage comes to for one use.</summary>
/// <param name="ResistedByMagic">Whether magic resistance can stop it</param>
/// <param name="FallsTo">Where a victim who is still conscious is knocked down to; null leaves them as they are</param>
public sealed record Damage(int Amount, SaveChoice Save, bool ResistedByMagic = false, Position? FallsTo = null);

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
/// <c>damage</c> in the content (legacy mag_damage, magic.c:125). Content chooses how much, what can resist it, which
/// save halves it and whether it knocks the victim down; what a resistance and a save do is the handler's.
/// </summary>
public sealed class DamageEffect : EffectKind<HostileUse, Damage, DamageResult>
{
    private static readonly NumberField<LevelInputs> Amount =
        new("amount", "hit points to take away", Randomness.Allowed) { AtLeast = 0 };

    private static readonly EffectField<SaveChoice> Save =
        new SavingThrowField("save", "saving throw that halves it, or none").Or(SavingThrowField.NoSave);

    private static readonly EffectField<bool> ResistedBy = new NamedField<bool>("resistedBy", "resistance that stops it, or none",
    [
        KeyValuePair.Create("none", false),
        KeyValuePair.Create("magic", true)
    ]).Or("none");

    private static readonly EffectField<Position?> FallsTo = new NamedField<Position?>(
        "fallsTo", "position it knocks the victim down to, or none",
        FallEffect.Downs.Select(down => KeyValuePair.Create(down.ToString(), (Position?)down))
            .Append(KeyValuePair.Create("none", (Position?)null))).Or("none");

    public override string Kind => "damage";

    public override string Purpose => "takes hit points away from an enemy who doesn't resist it";

    public override IReadOnlyList<EffectField> Fields => [Amount, Save, ResistedBy, FallsTo];

    protected override Damage Resolve(BoundFields fields, HostileUse use) =>
        new(fields.Get(Amount).At(new LevelInputs(use.Level)), fields.Get(Save), fields.Get(ResistedBy),
            fields.Get(FallsTo));

    protected override IEnumerable<SkillMessage> Tell(DamageResult result, HostileUse use, EffectOwner owner) =>
        result is DamageResult.Hit(_, var outcome)
            ? Hurt(outcome, use.Attack, owner).Concat(outcome.Messages)
            : use.Attack.Messages(new SeenTexts(
                Attacker: ["Your magic fails to affect $N."],
                Victim: ["$n's magic fails to affect you."],
                Room: [new RoomLine("$n's spell fails to affect $N.", OnlySeen: true)]));

    /// <summary>
    /// By the texts of what the damage belongs to, without a number when it is 0, or else as a spell of that name.
    /// </summary>
    internal static IEnumerable<SkillMessage> Hurt(DamageOutcome outcome, Attack attack, EffectOwner owner) =>
        owner.Texts is { } texts
            ? attack.Messages(
                outcome.VictimDied ? texts.Kill : texts.Hit, outcome.Damage == 0 ? null : outcome.Damage)
            : attack.Messages(
                toAttacker: $"Your $t hits $N! [{outcome.Damage}]",
                toVictim: $"$n casts $t at you! [{outcome.Damage}]",
                toOthers: $"$n casts $t at $N! [{outcome.Damage}]",
                owner.Name);
}

/// <summary>
/// How an effect hurts anyone, players and mobs alike: magic resistance first, if it can stop it, then the save, then the
/// hit itself, which <see cref="CombatDamage"/> deals as it does any other. The fall is part of that hit, after the hit
/// points are lost and before the victim tries to flee.
/// </summary>
/// <param name="combat">The game's combat, asked for at the hit: content is bound before there is a world to fight in</param>
public sealed class DamageHandler(EffectiveStats stats, Func<CombatDamage> combat)
    : IEffectHandler<HostileUse, Damage, DamageResult>
{
    public DamageResult Apply(Damage damage, HostileUse use)
    {
        var victim = use.Attack.Victim;
        if (damage.ResistedByMagic && stats.MagicResists(victim))
        {
            return new DamageResult.Resisted();
        }

        var saved = damage.Save is SaveChoice.Against(var save) && stats.Saves(victim, save);
        return new DamageResult.Hit(saved,
            combat().Apply(use.Attack, saved ? damage.Amount / 2 : damage.Amount, damage.FallsTo));
    }
}
