using EliteMud.Application.World;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>Every kind of effect the content can name, with its handler: one line each.</summary>
public static class GameEffects
{
    public static EffectCatalog Catalog(FormulaEvaluator formulas, EffectiveStats stats) =>
        new EffectCatalog(formulas)
            .Add(new HealEffect(), new HealHandler(stats));
}
