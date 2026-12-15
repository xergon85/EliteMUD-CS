using System.Globalization;
using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Spells;

/// <summary>An amount a spell's content formula gives, by the level it is cast at.</summary>
internal static class SpellFormula
{
    /// <summary>
    /// The formula's amount at that level, or the default when the content has none. With no level, the amount if the
    /// formula doesn't read the level, else null (a formula reading a name it isn't given fails).
    /// </summary>
    public static int? Amount(FormulaEvaluator formulas, string? formula, string name, int? level, int fallback)
    {
        if (formula is null)
        {
            return fallback;
        }

        if (level is { } known)
        {
            return formulas.EvaluateInt(formula, new LevelInputs(known), name);
        }

        try
        {
            return formulas.EvaluateInt(formula, new NoInputs(), name);
        }
        catch (FormulaEvaluationException)
        {
            return null;
        }
    }

    /// <summary>The spell's name as affects shows it: "armor" is Armor.</summary>
    public static string DisplayName(SpellMetadata metadata) =>
        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(metadata.Name);
}
