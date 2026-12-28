using EliteMud.Application.Effects;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.CodeAnalysis;

namespace EliteMud.Tests.Stats;

/// <summary>
/// A stat declaration the generator can't wire fails the build at that declaration, with an ID that stays and the
/// names to fix. Each case is built on its own, as a test-only assembly.
/// </summary>
public sealed class StatGeneratorTests
{
    private const string Usings = """
        using EliteMud.Application.Stats;
        using EliteMud.Application.World;
        using EliteMud.Game;

        namespace Fixture;

        """;

    /// <summary>A modifiable stat declared on line 6, with its base.</summary>
    private static string Modifiable(string name, string key, int value) => Usings + $$"""
        public sealed partial class {{name}} : IModifiableStat
        {
            public static string Key => "{{key}}";
            public static int Base(PlayerState player) => {{value}};
            public static int Base(MobInstance mob) => {{value}};
            public static int Limit(int value, ICombatant combatant, RulesContent rules) => value;
        }
        """;

    /// <summary>A calculated stat declared on line 6, with Calculate's parameters on line 9.</summary>
    private static string Calculated(string name, string key, string parameters, string formula) => Usings + $$"""
        public sealed partial class {{name}} : IStat
        {
            public static string Key => "{{key}}";
            private static int Calculate({{parameters}}) => {{formula}};
        }
        """;

    private static readonly string Luck = Modifiable("Luck", "luck", 4);

    [Fact]
    public void TwoStatsWithOneKey_FailTheBuild_NamingBoth()
    {
        var error = SingleGeneratorError(("Luck.cs", Luck), ("Fortune.cs", Modifiable("Fortune", "luck", 5)));

        Assert.Equal("ESTAT001", error.Id);
        Assert.Equal("Stats 'Fortune' and 'Luck' both have the key 'luck'; give one of them another key",
            error.GetMessage());
        AssertAt(error, "Luck.cs", line: 6);
    }

    [Fact]
    public void ACalculation_NeedingAStatThatDoesntExist_FailsTheBuild_AtItsParameter()
    {
        var error = SingleGeneratorError(("Fortune.cs", Calculated("Fortune", "fortune", "Effective<Charm> charm", "charm.Value")));

        Assert.Equal("ESTAT002", error.Id);
        Assert.Equal("Fortune.Calculate needs 'Charm' (parameter 'charm'), which is not a stat; declare 'Charm' as a "
                     + "partial type implementing IStat, or remove the parameter", error.GetMessage());
        AssertAt(error, "Fortune.cs", line: 9);
    }

    [Fact]
    public void ACalculation_TakingSomethingElse_FailsTheBuild_AtThatParameter()
    {
        var error = SingleGeneratorError(
            ("Luck.cs", Luck),
            ("Fortune.cs", Calculated("Fortune", "fortune", "Effective<Luck> luck, int bonus", "luck.Value + bonus")));

        Assert.Equal("ESTAT003", error.Id);
        Assert.Equal("Fortune.Calculate's parameter 'bonus' is a 'int'; a calculation takes only Effective<TStat> parameters",
            error.GetMessage());
        AssertAt(error, "Fortune.cs", line: 9);
    }

    [Fact]
    public void StatsDependingOnEachOther_FailTheBuild_WithTheCycle()
    {
        var build = StatCompilation.Of(
            ("Fate.cs", Calculated("Fate", "fate", "Effective<Fortune> fortune", "fortune.Value")),
            ("Fortune.cs", Calculated("Fortune", "fortune", "Effective<Fate> fate", "fate.Value")));

        Assert.Equal(
            ["Fate.cs: ESTAT004 Stat 'Fate' depends on itself: Fate -> Fortune -> Fate",
             "Fortune.cs: ESTAT004 Stat 'Fortune' depends on itself: Fortune -> Fate -> Fortune"],
            build.GeneratorDiagnostics.Select(error =>
                $"{error.Location.GetLineSpan().Path}: {error.Id} {error.GetMessage()}"));
        Assert.All(build.GeneratorDiagnostics, error => AssertAt(error, error.Location.GetLineSpan().Path, line: 6));
    }

    /// <summary>The other ways a declaration can't be wired, each with its own ID.</summary>
    [Theory]
    [InlineData("ESTAT005", "public sealed partial class Odd : IStat { public static string Key => \"odd\"; }",
        "Stat 'Odd' has no way to get its value; give it exactly one: a static Calculate method, IModifiableStat or IAdaptedStat")]
    [InlineData("ESTAT006", "public sealed partial class Odd : IStat { public static string Key => System.Guid.NewGuid().ToString(); static int Calculate() => 1; }",
        "Stat 'Odd' needs a constant, non-empty key as an expression body, which nothing can change while the game runs: public static string Key => \"some_key\";")]
    [InlineData("ESTAT007", "public sealed class Odd : IStat { public static string Key => \"odd\"; static int Calculate() => 1; }",
        "Stat 'Odd' must be a top-level, non-generic, non-file-local partial type that derives from no other stat, so its Resolve can be generated")]
    [InlineData("ESTAT007", "public sealed partial class Odd : Even { public static new string Key => \"odd\"; static int Calculate() => 20; } public partial class Even : IStat { public static string Key => \"even\"; static int Calculate() => 5; }",
        "Stat 'Odd' must be a top-level, non-generic, non-file-local partial type that derives from no other stat, so its Resolve can be generated")]
    [InlineData("ESTAT006", "public sealed partial class Odd : IStat { public static string Key => \"odd\"; static string IStat.Key => \"even\"; static int Calculate() => 1; }",
        "Stat 'Odd' needs a constant, non-empty key as an expression body, which nothing can change while the game runs: public static string Key => \"some_key\";")]
    [InlineData("ESTAT009", "public sealed partial class Odd : IStat { public static string Key => \"odd\"; static int Calculate() => 1; static int IStat.Resolve(StatReader s, ICombatant c) => 1; }",
        "Stat 'Odd' writes Resolve, which the build generates from what the stat declares; remove it")]
    [InlineData("ESTAT006", "public sealed partial class Odd : IStat { public static string Key { get; set; } = \"odd\"; static int Calculate() => 1; }",
        "Stat 'Odd' needs a constant, non-empty key as an expression body, which nothing can change while the game runs: public static string Key => \"some_key\";")]
    [InlineData("ESTAT008", "public sealed partial class Odd : IStat { public static string Key => \"odd\"; int Calculate() => 1; }",
        "Odd.Calculate must be one static, non-generic method that returns int")]
    [InlineData("ESTAT008", "public sealed partial class Odd : IStat { public static string Key => \"odd\"; static int Calculate<T>() => 1; }",
        "Odd.Calculate must be one static, non-generic method that returns int")]
    [InlineData("ESTAT006", "public sealed partial class Odd : IStat { public static string Key { get => field.ToLowerInvariant(); } = \"ODD\"; static int Calculate() => 1; }",
        "Stat 'Odd' needs a constant, non-empty key as an expression body, which nothing can change while the game runs: public static string Key => \"some_key\";")]
    public void OtherDeclarationsThatCantBeWired_FailTheBuild(string id, string declaration, string message)
    {
        var error = SingleGeneratorError(("Odd.cs", Usings + declaration));

        Assert.Equal(id, error.Id);
        Assert.Equal(message, error.GetMessage());
        AssertAt(error, "Odd.cs", line: 6);
    }

    /// <summary>
    /// "none" is what content writes for no saving throw, so a save with that key would never be rolled: no stat can
    /// have it. The word is the one the field reads, so the two can't drift apart.
    /// </summary>
    [Fact]
    public void AStatCalledNone_FailsTheBuild_AtItsKey()
    {
        var error = SingleGeneratorError(
            ("Nothing.cs", Modifiable("Nothing", SavingThrowField.NoSave, 100).Replace("IModifiableStat", "ISavingThrow")));

        Assert.Equal("ESTAT010", error.Id);
        Assert.Equal("Stat 'Nothing' has the key 'none', which content writes for no saving throw; give it another key",
            error.GetMessage());
        AssertAt(error, "Nothing.cs", line: 8);
    }

    /// <summary>Only the word itself: one that starts with it, or is written in another case, is a key like any other.</summary>
    [Theory]
    [InlineData("none_shall_pass")]
    [InlineData("None")]
    public void AKeyMuchLikeNone_Builds(string key)
    {
        Assert.Empty(StatCompilation.Of(
            ("Nothing.cs", Modifiable("Nothing", key, 100).Replace("IModifiableStat", "ISavingThrow"))).Errors);
    }

    /// <summary>
    /// A key set while the game runs isn't the one the build checked: next to Hitroll, this one would have been a second
    /// "hitroll" in the catalog. Only a constant expression body is a key.
    /// </summary>
    [Fact]
    public void AKeySetWhileTheGameRuns_FailsTheBuild()
    {
        var error = SingleGeneratorError(("Luck.cs", Usings + """
            public sealed partial class Luck : IStat
            {
                public static string Key { get; } = "luck";
                static Luck() => Key = "hitroll";
                static int Calculate() => 4;
            }
            """));

        Assert.Equal("ESTAT006", error.Id);
        AssertAt(error, "Luck.cs", line: 6);
    }

    /// <summary>
    /// A calculated stat reading an adapted one that reads it back is a cycle the generator can't see, so an adapted
    /// stat isn't given anything that reads stats.
    /// </summary>
    [Fact]
    public void AnAdaptedStat_CantReadStatsBehindTheGeneratorsBack()
    {
        var build = StatCompilation.Of(
            ("Fortune.cs", Calculated("Fortune", "fortune", "Effective<Charm> charm", "charm.Value")),
            ("Charm.cs", Usings + """
                public sealed partial class Charm : IAdaptedStat
                {
                    public static string Key => "charm";
                    public static int Read(EffectiveStats stats, ICombatant combatant) =>
                        stats.Read<Fortune>(combatant).Value;
                }
                """));

        Assert.NotEmpty(build.Errors);
    }

    /// <summary>Luck 4 and Grace 5, from a calculation that takes both: 4 × 2 + 5, with nothing wired by hand.</summary>
    [Fact]
    public void ACalculationOfSeveralStats_IsWiredWhenItBuilds()
    {
        var build = StatCompilation.Of(
            ("Luck.cs", Luck),
            ("Grace.cs", Modifiable("Grace", "grace", 5)),
            ("Fortune.cs", Calculated("Fortune", "fortune", "Effective<Luck> luck, Effective<Grace> grace",
                "luck.Value * 2 + grace.Value")),
            ("Probe.cs", Usings + """
                public static class Probe
                {
                    public static int Read(EffectiveStats stats, ICombatant combatant) =>
                        stats.Read<Fortune>(combatant).Value;
                }
                """));

        Assert.Empty(build.Errors);
        Assert.Contains("""
                Calculate(
                            stats.Read<global::Fixture.Luck>(combatant),
                            stats.Read<global::Fixture.Grace>(combatant));
                """, build.Generated("Fixture.Fortune.g.cs"));

        var read = build.Load().GetType("Fixture.Probe")!.GetMethod("Read")!;
        var stats = new EffectiveStats(RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules);
        var player = new PlayerState(1, "Tester", 3001, level: 1, "warrior", "human", sex: Sex.Male);
        Assert.Equal(13, read.Invoke(null, [stats, player]));
    }

    private static Diagnostic SingleGeneratorError(params (string File, string Source)[] files) =>
        Assert.Single(StatCompilation.Of(files).GeneratorDiagnostics);

    /// <summary>At that file and line, counting from 1.</summary>
    private static void AssertAt(Diagnostic error, string file, int line)
    {
        var span = error.Location.GetLineSpan();
        Assert.Equal(file, span.Path);
        Assert.Equal(line, span.StartLinePosition.Line + 1);
    }
}
