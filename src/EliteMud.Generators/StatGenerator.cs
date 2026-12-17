using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EliteMud.Generators;

/// <summary>
/// Finds every concrete stat (a type implementing IStat) declared in the compilation it builds, and writes what the stat
/// itself can't: its Resolve, which reads the stats its Calculate method takes, and a StatCatalog of the assembly's
/// stats by key. A stat it can't wire is a build error at its declaration (<see cref="StatDiagnostics"/>). It knows
/// stats only through these contracts, never by name.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class StatGenerator : IIncrementalGenerator
{
    private const string Contracts = "EliteMud.Application.Stats";
    private const string StatContract = Contracts + ".IStat";
    private const string ModifiableContract = Contracts + ".IModifiableStat";
    private const string SavingThrowContract = Contracts + ".ISavingThrow";
    private const string AdaptedContract = Contracts + ".IAdaptedStat";
    private const string EffectiveType = Contracts + ".Effective<T>";
    private const string Reader = "global::" + Contracts + ".StatReader";
    private const string Info = "global::" + Contracts + ".StatInfo";
    private const string ModifiableInfo = "global::" + Contracts + ".ModifiableStatInfo";
    private const string SavingThrowInfo = "global::" + Contracts + ".SavingThrowInfo";

    /// <summary>What content writes for no saving throw: SavingThrowField.NoSave, which a test holds it to.</summary>
    private const string NoSave = "none";

    private const string Combatant = "global::EliteMud.Game.ICombatant";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var stats = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is TypeDeclarationSyntax { BaseList: not null },
                static (syntax, cancellation) => Describe(syntax, cancellation))
            .Where(static stat => stat is not null)
            .Collect();
        var assembly = context.CompilationProvider.Select(static (compilation, _) => compilation.AssemblyName ?? "Stats");

        context.RegisterSourceOutput(stats.Combine(assembly),
            static (output, input) => Emit(output, input.Left!, input.Right));
    }

    private static StatModel? Describe(GeneratorSyntaxContext syntax, CancellationToken cancellation)
    {
        var declaration = (TypeDeclarationSyntax)syntax.Node;
        if (syntax.SemanticModel.GetDeclaredSymbol(declaration, cancellation) is not INamedTypeSymbol type
            || type.IsAbstract
            || type.TypeKind is not (TypeKind.Class or TypeKind.Struct)
            || !type.AllInterfaces.Any(contract => Is(contract, StatContract)))
        {
            return null;
        }

        var calculates = type.GetMembers("Calculate").OfType<IMethodSymbol>().ToList();
        var calculateValid = calculates.Count == 1
                             && calculates[0].IsStatic
                             && calculates[0].TypeParameters.Length == 0
                             && calculates[0].ReturnType.SpecialType == SpecialType.System_Int32;
        var inputs = calculateValid
            ? calculates[0].Parameters.Select(DescribeInput).ToImmutableArray()
            : ImmutableArray<Input>.Empty;

        var key = ReadKey(type, syntax.SemanticModel, cancellation);
        return new StatModel(
            type.Name,
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            type.ContainingNamespace.IsGlobalNamespace ? null : type.ContainingNamespace.ToDisplayString(),
            Keyword(type),
            declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
            && type.ContainingType is null
            && type.TypeParameters.Length == 0
            && !type.IsFileLocal
            && type.BaseType?.AllInterfaces.Any(contract => Is(contract, StatContract)) != true,
            key?.Key,
            key?.Place,
            Place.From(declaration.Identifier.GetLocation()),
            type.AllInterfaces.Any(contract => Is(contract, ModifiableContract)),
            type.AllInterfaces.Any(contract => Is(contract, SavingThrowContract)),
            type.AllInterfaces.Any(contract => Is(contract, AdaptedContract)),
            calculates.Count > 0,
            calculateValid,
            type.GetMembers().OfType<IMethodSymbol>().Any(method =>
                method.Name == "Resolve"
                || method.ExplicitInterfaceImplementations.Any(contract => contract.Name == "Resolve")),
            new EquatableArray<Input>(inputs));
    }

    private static Input DescribeInput(IParameterSymbol parameter)
    {
        var place = Place.From(parameter.Locations.FirstOrDefault() ?? Location.None);
        if (parameter.RefKind == RefKind.None
            && parameter.Type is INamedTypeSymbol { IsGenericType: true } named
            && Is(named.OriginalDefinition, EffectiveType))
        {
            var stat = named.TypeArguments[0];
            var isStat = stat.TypeKind is TypeKind.Class or TypeKind.Struct
                         && !stat.IsAbstract
                         && stat.AllInterfaces.Any(contract => Is(contract, StatContract));
            return new Input(parameter.Name, isStat ? InputKind.Stat : InputKind.Missing,
                stat.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), stat.Name, place);
        }

        var written = parameter.Type.ToDisplayString();
        return new Input(parameter.Name, InputKind.Unsupported, written, written, place);
    }

    /// <summary>
    /// The stat's Key when it is a constant expression body (<c>Key => "luck"</c>), which nothing can change while the
    /// game runs, and where that is written; otherwise null.
    /// </summary>
    private static (string Key, Place Place)? ReadKey(INamedTypeSymbol type, SemanticModel model, CancellationToken cancellation)
    {
        // A key written for the interface alone could differ from the one read here
        if (type.GetMembers().OfType<IPropertySymbol>()
            .Any(member => member.ExplicitInterfaceImplementations.Any(contract => contract.Name == "Key")))
        {
            return null;
        }

        var property = type.GetMembers("Key").OfType<IPropertySymbol>().FirstOrDefault(member => member.IsStatic);
        if (property?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellation)
            is not PropertyDeclarationSyntax declaration)
        {
            return null;
        }

        var value = declaration.ExpressionBody?.Expression;
        if (value is null)
        {
            return null;
        }

        var valueModel = value.SyntaxTree == model.SyntaxTree
            ? model
            : model.Compilation.GetSemanticModel(value.SyntaxTree);
        return valueModel.GetConstantValue(value, cancellation) is { HasValue: true, Value: string { Length: > 0 } key }
            ? (key, Place.From(value.GetLocation()))
            : null;
    }

    private static void Emit(SourceProductionContext output, ImmutableArray<StatModel> found, string assemblyName)
    {
        var stats = found
            .GroupBy(stat => stat.FullName)
            .Select(group => group.First())
            .OrderBy(stat => stat.FullName, System.StringComparer.Ordinal)
            .ToList();
        if (stats.Count == 0)
        {
            return;
        }

        var known = stats.ToDictionary(stat => stat.FullName);
        var broken = new HashSet<string>();
        void Report(StatModel stat, DiagnosticDescriptor descriptor, Place place, params object[] arguments)
        {
            broken.Add(stat.FullName);
            output.ReportDiagnostic(Diagnostic.Create(descriptor, place.ToLocation(), arguments));
        }

        foreach (var stat in stats)
        {
            if (!stat.CanComplete)
            {
                Report(stat, StatDiagnostics.CantComplete, stat.Place, stat.Name);
            }

            if (stat.Key is null)
            {
                Report(stat, StatDiagnostics.NoConstantKey, stat.Place, stat.Name);
            }

            if (stat.Key == NoSave)
            {
                Report(stat, StatDiagnostics.ReservedKey, stat.KeyPlace!, stat.Name, stat.Key);
            }

            var ways = stat.Ways().ToList();
            if (ways.Count != 1)
            {
                Report(stat, StatDiagnostics.NotOneWay, stat.Place, stat.Name,
                    ways.Count == 0 ? "no way to get its value" : string.Join(" and ", ways));
            }

            if (stat.WritesResolve)
            {
                Report(stat, StatDiagnostics.WrittenResolve, stat.Place, stat.Name);
            }

            if (stat.Calculated && !stat.CalculateValid)
            {
                Report(stat, StatDiagnostics.CalculateShape, stat.Place, stat.Name);
            }

            foreach (var input in stat.Inputs)
            {
                if (input.Kind == InputKind.Missing)
                {
                    Report(stat, StatDiagnostics.MissingDependency, input.Place, stat.Name, input.TypeName, input.Name);
                }
                else if (input.Kind == InputKind.Unsupported)
                {
                    Report(stat, StatDiagnostics.UnsupportedParameter, input.Place, stat.Name, input.Name, input.Type);
                }
            }

            if (PathBack(stat, known) is { } cycle)
            {
                Report(stat, StatDiagnostics.Cycle, stat.Place, stat.Name, string.Join(" -> ", cycle));
            }
        }

        foreach (var group in stats.Where(stat => stat.Key is not null).GroupBy(stat => stat.Key))
        {
            var first = group.First();
            foreach (var duplicate in group.Skip(1))
            {
                Report(duplicate, StatDiagnostics.DuplicateKey, duplicate.Place, first.Name, duplicate.Name, group.Key!);
            }
        }

        foreach (var stat in stats.Where(stat => stat.CanComplete))
        {
            output.AddSource($"{stat.FullName.Replace("global::", "")}.g.cs",
                CompleteStat(stat, broken.Contains(stat.FullName)));
        }

        output.AddSource("StatCatalog.g.cs", Catalog(stats.Where(stat => stat.Key is not null), assemblyName));
    }

    /// <summary>The stat's Resolve: how its effective value is read, from what it declares.</summary>
    private static string CompleteStat(StatModel stat, bool broken)
    {
        string body;
        if (broken)
        {
            body = $"throw new global::System.InvalidOperationException(\"{stat.Name} has build errors\");";
        }
        else if (stat.Calculated)
        {
            body = stat.Inputs.Any()
                ? "Calculate(\n" + string.Join(",\n",
                    stat.Inputs.Select(input => $"            stats.Read<{input.Type}>(combatant)")) + ");"
                : "Calculate();";
        }
        else if (stat.Modifiable)
        {
            body = $"stats.Modified<{stat.FullName}>(combatant);";
        }
        else
        {
            body = $"stats.Adapted<{stat.FullName}>(combatant);";
        }

        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n\n");
        if (stat.Namespace is not null)
        {
            source.Append($"namespace {stat.Namespace};\n\n");
        }

        source.Append($"partial {stat.Keyword} {stat.Name}\n{{\n");
        source.Append("    /// <summary>The stat's effective value, generated from what it declares.</summary>\n");
        source.Append($"    public static int Resolve({Reader} stats, {Combatant} combatant) =>\n        {body}\n");
        source.Append("}\n");
        return source.ToString();
    }

    private static string Catalog(IEnumerable<StatModel> stats, string assemblyName)
    {
        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n\n");
        source.Append($"namespace {Namespace(assemblyName)};\n\n");
        source.Append("/// <summary>Every stat in this assembly: its key, its type and whether it can be modified.</summary>\n");
        source.Append("public static class StatCatalog\n{\n");
        source.Append($"    public static global::System.Collections.Generic.IReadOnlyList<{Info}> All {{ get; }} =\n    [\n");
        foreach (var stat in stats.OrderBy(stat => stat.Key, System.StringComparer.Ordinal))
        {
            var key = SymbolDisplay.FormatLiteral(stat.Key!, quote: true);
            source.Append(stat.Modifiable
                ? $"        new {(stat.SavingThrow ? SavingThrowInfo : ModifiableInfo)}<{stat.FullName}>({key}),\n"
                : $"        new {Info}({key}, typeof({stat.FullName})),\n");
        }

        source.Append("    ];\n\n");
        source.Append("    /// <summary>The stat with that key; null when no stat has it.</summary>\n");
        source.Append($"    public static {Info}? Find(string key)\n    {{\n");
        source.Append("        foreach (var stat in All)\n        {\n");
        source.Append("            if (stat.Key == key)\n            {\n                return stat;\n            }\n        }\n\n");
        source.Append("        return null;\n    }\n}\n");
        return source.ToString();
    }

    /// <summary>The stats from <paramref name="start"/> through its calculation back to itself, or null.</summary>
    private static List<string>? PathBack(StatModel start, Dictionary<string, StatModel> known)
    {
        var seen = new HashSet<string>();
        var pending = new Stack<(StatModel Stat, List<string> Path)>();
        pending.Push((start, new List<string> { start.Name }));
        while (pending.Count > 0)
        {
            var (stat, path) = pending.Pop();
            foreach (var input in stat.Inputs.Where(input => input.Kind == InputKind.Stat))
            {
                if (input.Type == start.FullName)
                {
                    return new List<string>(path) { start.Name };
                }

                if (known.TryGetValue(input.Type, out var next) && seen.Add(next.FullName))
                {
                    pending.Push((next, new List<string>(path) { next.Name }));
                }
            }
        }

        return null;
    }

    private static string Keyword(INamedTypeSymbol type) => (type.IsRecord, type.TypeKind) switch
    {
        (true, TypeKind.Struct) => "record struct",
        (true, _) => "record",
        (false, TypeKind.Struct) => "struct",
        _ => "class"
    };

    private static string Namespace(string assemblyName) => string.Join(".",
        assemblyName.Split('.').Select(part =>
        {
            var identifier = new string(part.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray());
            return identifier.Length == 0 || char.IsDigit(identifier[0]) ? "_" + identifier : identifier;
        }));

    private static bool Is(ISymbol symbol, string name) => symbol.ToDisplayString() == name;
}
