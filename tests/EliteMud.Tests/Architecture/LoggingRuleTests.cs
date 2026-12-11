using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using EliteMud.Application.Commands.Shared;
using EliteMud.Server.Adapters.Commands.Shared;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// The server logs through the logger, so every line has a time and a level and is kept in the log file
/// (docs/intents/09-one-logger.md). Only the report of "--validate" is printed: it is that command's output.
/// </summary>
public sealed class LoggingRuleTests
{
    private static readonly ArchUnitNET.Domain.Architecture Code = new ArchLoader()
        .LoadAssemblies(typeof(ICommand).Assembly, typeof(CommandRouter).Assembly, typeof(Console).Assembly)
        .Build();

    [Fact]
    public void TheServer_WritesToTheConsoleOnlyThroughTheLogger()
    {
        IArchRule rule = MethodMembers().That()
            .AreDeclaredIn(Types().That().ResideInNamespaceMatching(@"^EliteMud\.(Server|Application)(\.|$)"))
            .And().DoNotHaveFullNameContaining("EliteMud.Server.ServerBootstrap::ValidateContent(")
            .Should().NotCallAny(MethodMembers().That()
                .HaveFullNameMatching(@"System\.Console::(Write|WriteLine|get_Out|get_Error)\("))
            .Because("lines go to the logger (ILogger<T>), which writes them to the console and the log file");

        rule.Check(Code);
    }
}
