using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Freeze;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Commands.Shared;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Server;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// Commands, skills and spells work for any character, player or mob, so the two can't drift apart
/// (docs/intents/03-commands-for-any-character.md).
/// </summary>
public sealed class CharacterRuleTests
{
    /// <summary>
    /// The types that were player-only when the rule was added, or have been added on purpose since (as `who`, which
    /// lists players). A type that stops breaking the rule leaves the file by itself when the tests run: commit that.
    /// The list is per type, so it doesn't notice more player-only code in a type that is already on it.
    /// </summary>
    private static readonly string KnownViolations = Path.Combine(
        RealWorld.RepositoryRoot, "tests", "EliteMud.Tests", "Architecture", "player-only-types.json");

    private static readonly ArchUnitNET.Domain.Architecture Code = new ArchLoader()
        .LoadAssemblies(typeof(ICommand).Assembly, typeof(CommandRouter).Assembly, typeof(PlayerState).Assembly)
        .Build();

    [Fact]
    public void CommandsSkillsAndSpells_WorkForAnyCharacter()
    {
        // ArchUnitNET would start a new list with everything on it, and pass
        Assert.True(File.Exists(KnownViolations), $"The list of known violations is missing: {KnownViolations}");

        // ConnectionContext is a player's connection: a handler can pass its player on without naming PlayerState
        IArchRule rule = Types().That()
            .ResideInNamespaceMatching(
                @"^EliteMud\.(Application\.(Commands|Skills|Spells)|Server\.Adapters\.Commands)(\.|$)")
            .Should().NotDependOnAny(typeof(PlayerState), typeof(ConnectionContext))
            .Because("commands, skills and spells work for any character: take an ICombatant instead");

        FreezingArchRule.Freeze(rule, KnownViolations).Check(Code);
    }
}
