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
    /// formula doesn't read the level, else null.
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

        // Read as written, not run: a formula that fails for another reason fails here too
        return FormulaNames.FindUnknown(formula, FormulaChecker.AllowedNames(typeof(NoInputs))).Count > 0
            ? null
            : formulas.EvaluateInt(formula, new NoInputs(), name);
    }

    /// <summary>The spell's name as affects shows it: "armor" is Armor.</summary>
    public static string DisplayName(SpellMetadata metadata) =>
        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(metadata.Name);
}
