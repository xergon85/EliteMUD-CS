namespace EliteMud.Game;

/// <summary>
/// A character class (content/classes/&lt;id&gt;.json). References are resolved when content loads.
/// </summary>
/// <param name="Id">Content id, e.g. "magic-user".</param>
/// <param name="LegacyNumber">CLASS_* number in the legacy code.</param>
/// <param name="MenuKey">The letter a player types to pick it at character creation (legacy letters).</param>
/// <param name="PrimeStats">Stats that improve more often on level-up (legacy improve_abilities).</param>
/// <param name="StrengthBonus">Gets the legacy strength bonus (str_add) on level-up.</param>
/// <param name="Titles">40 rows, one per 3 levels.</param>
/// <param name="Training">What its members can learn: the skills in the file's order, then the spells.</param>
public sealed record ClassDefinition(
    string Id,
    string Name,
    string Abbreviation,
    int LegacyNumber,
    string MenuKey,
    XpCurveDefinition XpCurve,
    LevelUpProfileDefinition LevelUpProfile,
    IReadOnlyList<string> PrimeStats,
    bool StrengthBonus,
    int Thac0LevelDivisor,
    IReadOnlyList<ClassTitle> Titles,
    IReadOnlyList<Taught> Training)
{
    /// <summary>Legacy get_thaco(): 20 - level / divisor (fight.c:1075). Lower hits more often.</summary>
    public int Thac0(int level) => 20 - level / Thac0LevelDivisor;
}

public sealed record ClassTitle(string Male, string Female);

/// <summary>Something a class can learn.</summary>
/// <param name="MinLevel">The level from which it can be learned, 1 or more.</param>
/// <param name="MaxProficiency">How well it can be learned at most, 1 to 100.</param>
/// <param name="PracticeFactor">How much a practice gives, 1 or more; a higher number gives more.</param>
public sealed record Taught(AbilityId Ability, int MinLevel, int MaxProficiency, int PracticeFactor);
