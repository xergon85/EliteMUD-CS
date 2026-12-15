using EliteMud.Application;
using EliteMud.Application.Stats;
using EliteMud.Game;
using Microsoft.CodeAnalysis;

namespace EliteMud.Tests.Stats;

/// <summary>
/// A modifier can only name a stat that takes one (docs/intents/22-equipment-modifiers.md): the stat is the type
/// argument of <see cref="StatModifier{T}"/>, constrained to <see cref="IModifiableStat"/>, so in typed C# a modifier of
/// an unrelated type or of a read-only stat doesn't compile. Content gets its modifiers from the catalog by key, and
/// nothing takes a stat as a Type to make one.
/// </summary>
public sealed class StatModifierCompilationTests
{
    [Fact]
    public void AModifierOfAModifiableStat_Compiles()
    {
        var build = Build("""
            IStatModifier ring = new StatModifier<Hitroll>(3);
            IStatModifier spell = new StatModifier<SavingMagic>(-5);
            """);

        Assert.Empty(build.Errors);
    }

    /// <summary>The error is the broken constraint, at the type argument, so another mistake can't pass for it.</summary>
    [Theory]
    [InlineData("string", "CS0311")]  // a reference type with no conversion to IModifiableStat
    [InlineData("ToHit", "CS0311")]   // a read-only (calculated) stat
    [InlineData("StrengthAdd", "CS0311")] // a read-only (adapted) stat
    [InlineData("int", "CS0315")]     // a value type: no boxing conversion to IModifiableStat
    public void AModifierOfAnythingElse_DoesntCompile(string target, string error)
    {
        var build = Build($"IStatModifier modifier = new StatModifier<{target}>(3);");

        var diagnostic = Assert.Single(build.Errors);
        Assert.Equal(error, diagnostic.Id);
        Assert.Contains("IModifiableStat", diagnostic.GetMessage());
        Assert.Equal(target, diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan));
    }

    /// <summary>The catalog's entry for a stat is typed the same way: no entry makes modifiers of a read-only stat.</summary>
    [Fact]
    public void ACatalogEntryForAReadOnlyStat_DoesntCompile()
    {
        var build = Build("""StatInfo info = new ModifiableStatInfo<ToHit>("to_hit");""");

        var diagnostic = Assert.Single(build.Errors);
        Assert.Equal("CS0311", diagnostic.Id);
        Assert.Contains("IModifiableStat", diagnostic.GetMessage());
    }

    /// <summary>A read-only stat's catalog entry makes no modifier, and a modifiable one's makes its own.</summary>
    [Fact]
    public void TheCatalog_MakesModifiersOnlyOfModifiableStats()
    {
        Assert.Equal(new StatModifier<Hitroll>(3), StatCatalog.Find("hitroll")!.Modifier(3));
        Assert.Null(StatCatalog.Find("to_hit")!.Modifier(3));
        Assert.All(StatCatalog.All, stat => Assert.Equal(stat.Modifiable, stat.Modifier(1) is not null));
    }

    /// <summary>
    /// Scenario 7 of docs/intents/23-active-affects.md: what a spell's damage is saved against is a saving throw, so
    /// the same line with hitroll in it fails at the type argument, for not being one.
    /// </summary>
    [Fact]
    public void ASaveAgainstASavingThrow_Compiles_AndAgainstHitroll_DoesntCompile()
    {
        Assert.Empty(Build("SavingThrow save = new SavingThrow<SavingMagic>();").Errors);

        var diagnostic = Assert.Single(Build("SavingThrow save = new SavingThrow<Hitroll>();").Errors);

        Assert.Equal("CS0311", diagnostic.Id);
        Assert.Contains("ISavingThrow", diagnostic.GetMessage());
        Assert.Equal("Hitroll", diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan));
    }

    private static StatCompilation Build(string statements) => StatCompilation.Of(("Use.cs", $$"""
        using EliteMud.Application.Stats;
        using EliteMud.Game;

        namespace Fixture;

        public static class Use
        {
            public static void Run()
            {
                {{statements}}
            }
        }
        """));
}
