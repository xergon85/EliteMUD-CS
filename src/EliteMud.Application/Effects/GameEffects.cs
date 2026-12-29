using EliteMud.Application.Affects;
using EliteMud.Application.Combat;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>Every kind of effect the content can name, with its handler: one line each.</summary>
public static class GameEffects
{
    /// <summary>The renewal policies the content can name: one line each.</summary>
    public static RenewalPolicies Renewals() => new RenewalPolicies()
        .Add("average", new AverageRenewal());

    /// <param name="combat">Where damage is dealt, asked for only when some is (<see cref="DamageHandler"/>)</param>
    /// <param name="renewals">The renewal policies the content can name: the game's unless given</param>
    /// <param name="melee">
    /// What a blow with a weapon does, asked for only when one is rolled; without it none can be, but content still binds
    /// </param>
    /// <param name="skills">
    /// The skills an effect can use, asked for only when one is; without it none can be, but content still binds
    /// </param>
    /// <param name="world">
    /// Where things fall, asked for only when one does; without it none can, but content still binds
    /// </param>
    /// <param name="affects">The affects with a file of their own, which an effect can name: none unless given</param>
    public static EffectCatalog Catalog(
        FormulaEvaluator formulas, EffectiveStats stats, Func<CombatDamage> combat, RenewalPolicies? renewals = null,
        Func<MeleeRoll>? melee = null, Func<AttackSkills>? skills = null, Func<IWorldState>? world = null,
        AffectCatalog? affects = null) =>
        new EffectCatalog(formulas)
            .Add(new HealEffect(), new HealHandler(stats))
            .Add(new DamageEffect(), new DamageHandler(stats, combat))
            .Add(new ApplyAffectEffect(renewals ?? Renewals()), new ApplyAffectHandler())
            .Add(new FallEffect(), new FallHandler())
            .Add(new WaitEffect(), new WaitHandler())
            .Add(new WeaponDamageEffect(melee ?? (() => throw new InvalidOperationException("There is no melee roll here."))),
                new DamageHandler(stats, combat))
            .Add(new UseSkillEffect(skills ?? (() => throw new InvalidOperationException("There are no skills to use here."))),
                new UseSkillHandler())
            .Add(new DisarmEffect(),
                new DisarmHandler(world ?? (() => throw new InvalidOperationException("There is no world here."))))
            .Add(new AfflictEffect(affects ?? AffectCatalog.Empty), new AfflictHandler(stats, new AverageRenewal()));
}
