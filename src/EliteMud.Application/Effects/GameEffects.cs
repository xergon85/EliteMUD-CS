using EliteMud.Application.Affects;
using EliteMud.Application.World;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>Every kind of effect the content can name, with its handler: one line each.</summary>
public static class GameEffects
{
    /// <summary>The renewal policies the content can name: one line each.</summary>
    public static RenewalPolicies Renewals() => new RenewalPolicies()
        .Add("average", new AverageRenewal());

    /// <param name="renewals">The renewal policies the content can name: the game's unless given</param>
    public static EffectCatalog Catalog(FormulaEvaluator formulas, EffectiveStats stats, RenewalPolicies? renewals = null) =>
        new EffectCatalog(formulas)
            .Add(new HealEffect(), new HealHandler(stats))
            .Add(new ApplyAffectEffect(renewals ?? Renewals()), new ApplyAffectHandler());
}
