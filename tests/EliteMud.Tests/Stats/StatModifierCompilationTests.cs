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

    /// <summary>An affect's bonus of a modifiable stat, made the one way there is, compiles.</summary>
    [Fact]
    public void AnAffectBonusOfAModifiableStat_Compiles()
    {
        Assert.Empty(Build("AffectBonus bonus = AffectBonus.Of<Hitroll>(_ => 3);").Errors);
    }

    /// <summary>
    /// An affect's bonus is made only by <c>AffectBonus.Of&lt;T&gt;</c>, whose stat must take modifiers: the stat can't be
    /// given as a <see cref="StatInfo"/> through a constructor, an initializer or <c>with</c>, and a read-only stat or
    /// an unrelated type is the broken constraint, at the type argument.
    /// </summary>
    [Theory]
    [InlineData("""new AffectBonus(new StatInfo("to_hit", typeof(ToHit)), _ => 3)""",
        "CS1729 AffectBonus: 'AffectBonus' does not contain a constructor that takes 2 arguments")]
    [InlineData("""AffectBonus.Of<Hitroll>(_ => 3) with { Stat = new StatInfo("to_hit", typeof(ToHit)) }""",
        "CS8858 AffectBonus.Of<Hitroll>(_ => 3): The receiver type 'AffectBonus' is not a valid record type and is not a struct type.",
        "CS0200 Stat: Property or indexer 'AffectBonus.Stat' cannot be assigned to -- it is read only")]
    [InlineData("""new AffectBonus { Stat = new StatInfo("to_hit", typeof(ToHit)) }""",
        "CS1729 AffectBonus: 'AffectBonus' does not contain a constructor that takes 0 arguments",
        "CS0200 Stat: Property or indexer 'AffectBonus.Stat' cannot be assigned to -- it is read only")]
    [InlineData("AffectBonus.Of<ToHit>(_ => 3)",
        "CS0311 Of<ToHit>: The type 'EliteMud.Application.Stats.ToHit' cannot be used as type parameter 'T' in the generic type or method 'AffectBonus.Of<T>(Func<int?, int?>)'. There is no implicit reference conversion from 'EliteMud.Application.Stats.ToHit' to 'EliteMud.Application.Stats.IModifiableStat'.")]
    [InlineData("AffectBonus.Of<string>(_ => 3)",
        "CS0311 Of<string>: The type 'string' cannot be used as type parameter 'T' in the generic type or method 'AffectBonus.Of<T>(Func<int?, int?>)'. There is no implicit reference conversion from 'string' to 'EliteMud.Application.Stats.IModifiableStat'.")]
    public void AnAffectBonusOfAnythingElse_DoesntCompile(string expression, params string[] errors)
    {
        var build = Build($"AffectBonus bonus = {expression};");

        Assert.Equal(errors, build.Errors.Select(diagnostic =>
            $"{diagnostic.Id} {diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan)}: " +
            diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static StatCompilation Build(string statements) => StatCompilation.Of(("Use.cs", $$"""
        using EliteMud.Application.Affects;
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
