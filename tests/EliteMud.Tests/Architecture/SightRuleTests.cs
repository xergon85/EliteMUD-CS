using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Type = System.Type;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// Two helpers ask who sees whom, so that nobody else has to remember to
/// (docs/intents/71-who-a-blind-character-can-see.md).
/// </summary>
public sealed class SightRuleTests
{
    private static readonly Type[] MayUseSight =
    [
        typeof(Sight),

        // The two helpers
        typeof(ActMessenger), typeof(Visible),

        // An attack remembers whether the victim saw the attacker when it began, and these start one. They go with a later job
        typeof(Attack), typeof(AttackStarter), typeof(CombatRound),

        // Puts it among the services
        typeof(CommandServiceCollectionExtensions)
    ];

    private static readonly ArchUnitNET.Domain.Architecture Code = new ArchLoader()
        .LoadAssemblies(
            typeof(Sight).Assembly, typeof(CommandServiceCollectionExtensions).Assembly, typeof(PlayerState).Assembly,
            typeof(TakesASight).Assembly)
        .Build();

    [Fact]
    public void OnlyTheTwoHelpers_AskSight()
    {
        IArchRule rule = Types().That().ResideInNamespaceMatching(@"^EliteMud\.(Application|Server|Game)(\.|$)")
            .And().AreNot(MayUseSight)
            .Should().NotDependOnAny(typeof(Sight))
            .Because("two helpers ask who sees whom: send a line through ActMessenger, and look for someone with Visible");

        rule.Check(Code);
    }

    /// <summary>The rule can see a class that takes one.</summary>
    [Fact]
    public void AClassThatTakesASight_IsFound()
    {
        IArchRule rule = Types().That().Are(typeof(TakesASight)).Should().NotDependOnAny(typeof(Sight));

        Assert.False(rule.HasNoViolations(Code));
    }

    private sealed class TakesASight(Sight sight)
    {
        public bool Sees(ICombatant one, ICombatant other) => sight.Of(one).See(other);
    }
}
