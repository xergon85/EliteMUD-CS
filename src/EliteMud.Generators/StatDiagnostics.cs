using Microsoft.CodeAnalysis;

namespace EliteMud.Generators;

/// <summary>The build errors for a stat declaration the generator can't wire. The IDs stay as they are.</summary>
internal static class StatDiagnostics
{
    private const string Category = "EliteMud.Stats";

    public static readonly DiagnosticDescriptor DuplicateKey = Error(
        "ESTAT001", "Two stats have the same key",
        "Stats '{0}' and '{1}' both have the key '{2}'; give one of them another key");

    public static readonly DiagnosticDescriptor MissingDependency = Error(
        "ESTAT002", "A calculation needs a stat that doesn't exist",
        "{0}.Calculate needs '{1}' (parameter '{2}'), which is not a stat; declare '{1}' as a partial type implementing IStat, or remove the parameter");

    public static readonly DiagnosticDescriptor UnsupportedParameter = Error(
        "ESTAT003", "A calculation takes something other than a stat",
        "{0}.Calculate's parameter '{1}' is a '{2}'; a calculation takes only Effective<TStat> parameters");

    public static readonly DiagnosticDescriptor Cycle = Error(
        "ESTAT004", "Stats depend on each other in a cycle",
        "Stat '{0}' depends on itself: {1}");

    public static readonly DiagnosticDescriptor NotOneWay = Error(
        "ESTAT005", "A stat needs exactly one way to get its value",
        "Stat '{0}' has {1}; give it exactly one: a static Calculate method, IModifiableStat or IAdaptedStat");

    public static readonly DiagnosticDescriptor NoConstantKey = Error(
        "ESTAT006", "A stat's key must be known at build time",
        "Stat '{0}' needs a constant, non-empty key as an expression body, which nothing can change while the game runs: public static string Key => \"some_key\";");

    public static readonly DiagnosticDescriptor CantComplete = Error(
        "ESTAT007", "The generator can't complete the stat",
        "Stat '{0}' must be a top-level, non-generic, non-file-local partial type that derives from no other stat, so its Resolve can be generated");

    public static readonly DiagnosticDescriptor CalculateShape = Error(
        "ESTAT008", "Calculate has the wrong shape",
        "{0}.Calculate must be one static, non-generic method that returns int");

    public static readonly DiagnosticDescriptor WrittenResolve = Error(
        "ESTAT009", "A stat's Resolve is generated",
        "Stat '{0}' writes Resolve, which the build generates from what the stat declares; remove it");

    public static readonly DiagnosticDescriptor ReservedKey = Error(
        "ESTAT010", "The key is a word content reads as something else",
        "Stat '{0}' has the key '{1}', which content writes for no saving throw; give it another key");

    private static DiagnosticDescriptor Error(string id, string title, string message) =>
        new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);
}
