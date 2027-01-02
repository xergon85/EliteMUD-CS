using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Skills;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Reflection;

namespace EliteMud.Server.Adapters.Commands.Shared;

internal static class CommandServiceCollectionExtensions
{
    public static IServiceCollection AddCommandHandlers(this IServiceCollection services)
    {
        return services
            // Skills infrastructure
            .AddSingleton<CombatCalculator>(provider =>
            {
                var skillRegistry = provider.GetRequiredService<SkillRegistry>();
                skillRegistry.TryGetPassiveSkill(new SkillId(318), out var dodgeSkill);
                skillRegistry.TryGetPassiveSkill(new SkillId(328), out var parrySkill);
                return new CombatCalculator(dodgeSkill, parrySkill);
            })
            .AddSkillExecutors()
            .AddSingleton(provider => AttackRules.Standard(provider.GetRequiredService<IWorldState>()))
            .AddSingleton(Sight.Standard)
            .AddSingleton<Visible>()
            .AddSingleton<Things>()
            .AddSingleton<CarryLimits>()
            .AddSingleton<MeleeHit>()
            .AddAttackSkills()
            .AddSingleton<TriggerOrBlow>()
            .AddSingleton<Helpers>()
            .AddSingleton<CombatRound>()
            .AddSingleton<MagicWords>()
            .AddSingleton<SpellCasting>()

            // What administrators find and set
            .AddSingleton(provider => new AbilityLookup(
                provider.GetRequiredService<SkillMetadataRegistry>().Catalog,
                provider.GetRequiredService<SpellMetadataRegistry>().Catalog))
            .AddSingleton<ProficiencyGrants>()

            // Infrastructure
            .AddSingleton<CommandCatalog>()
            .AddSingleton<PromptCatalog>()
            .AddSingleton<ConnectionRegistry>()
            .AddSingleton<ICharacterOutput, SessionCharacterOutput>()
            .AddSingleton<SkillMessageSender>()
            .AddSingleton<TargetFinder>()
            .AddSingleton<AttackStarter>()
            
            // Auto-discover all command handlers with [Command] attribute
            .AddCommandHandlersViaReflection()

            // Commands that live in one file in Application
            .AddCommands()

            // Command routing
            .AddSingleton<CommandRouter>(provider =>
            {
                var handlers = provider.GetServices<ICommandHandler>().Concat(SkillCommands(provider));
                return new CommandRouter(handlers, provider.GetRequiredService<AdminPolicy>());
            })
            .AddSingleton<InputPulse>()

            // Leaving the game, also by dying or being idle
            .AddSingleton<Departures>()
            .AddSingleton<IWayOut>(provider => provider.GetRequiredService<Departures>())
            .AddSingleton<IdleCharacters>();
    }

    /// <summary>
    /// Auto-discover and register all ISkillExecutor implementations.
    /// This makes skill executors automatically available as commands.
    /// </summary>
    private static IServiceCollection AddSkillExecutors(this IServiceCollection services)
    {
        var executorTypes = typeof(ISkillExecutor).Assembly
            .GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(ISkillExecutor).IsAssignableFrom(t));

        foreach (var type in executorTypes)
        {
            // Register the executor itself
            services.AddSingleton(type);

            // Wrap in SkillCommandHandler and register as ICommandHandler
            services.AddSingleton<ICommandHandler>(provider =>
            {
                var executor = (ISkillExecutor)provider.GetRequiredService(type);
                var visible = provider.GetRequiredService<Visible>();
                var messageSender = provider.GetRequiredService<SkillMessageSender>();
                var skills = provider.GetRequiredService<SkillRegistry>();

                return new SkillCommandHandler(executor, visible, messageSender, skills);
            });
        }

        return services;
    }

    /// <summary>
    /// Every skill that is made by its file, so adding one is adding that file, and every <see cref="IAttackSkill"/> among
    /// the services.
    /// </summary>
    private static IServiceCollection AddAttackSkills(this IServiceCollection services) =>
        services.AddSingleton(provider => new AttackSkills(
        [
            .. provider.GetServices<IAttackSkill>(),
            .. provider.GetRequiredService<SkillRegistry>().ContentSkills.Select(skill => new ContentSkillAttack(
                skill,
                provider.GetRequiredService<CombatDamage>(),
                provider.GetRequiredService<IWorldState>(),
                provider.GetRequiredService<Things>(),
                provider.GetService<Random>() ?? Random.Shared,
                provider.GetRequiredService<ILogger<ContentSkillAttack>>()))
        ], provider.GetRequiredService<SkillMetadataRegistry>().Catalog));

    /// <summary>
    /// A command for each skill whose file gives it a word, also one that is turned off or planned, which then says that
    /// it isn't available.
    /// </summary>
    private static IEnumerable<ICommandHandler> SkillCommands(IServiceProvider provider) =>
        provider.GetRequiredService<SkillRegistry>().Commands
            .Select(skill => ActivatorUtilities.CreateInstance<CommandRunner>(
                provider,
                ActivatorUtilities.CreateInstance<AttackSkillCommand>(provider, skill),
                new CommandAttribute(skill.Command!.Word)));

    /// <summary>
    /// Auto-discover all command handlers decorated with [Command] attribute.
    /// This eliminates the need for manual registration or CommandModule factories.
    /// </summary>
    private static IServiceCollection AddCommandHandlersViaReflection(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        var handlerTypes = assembly.GetTypes()
            .Where(t =>
                t is { IsAbstract: false, IsInterface: false, IsClass: true } &&
                typeof(ICommandHandler).IsAssignableFrom(t) &&
                t.GetCustomAttribute<CommandAttribute>() != null);

        foreach (var type in handlerTypes)
        {
            // Register as concrete type (for dependencies like MoveCommandHandler -> LookCommandHandler)
            services.AddSingleton(type);
            
            // Also register as ICommandHandler (for CommandRouter)
            services.AddSingleton<ICommandHandler>(provider => (ICommandHandler)provider.GetRequiredService(type));
        }

        return services;
    }

    /// <summary>Finds every <see cref="ICommand"/> with [Command], so adding a command is adding its file.</summary>
    private static IServiceCollection AddCommands(this IServiceCollection services)
    {
        var commandTypes = typeof(ICommand).Assembly
            .GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(ICommand).IsAssignableFrom(t)
                        && t.GetCustomAttribute<CommandAttribute>() != null);

        foreach (var type in commandTypes)
        {
            // Also under its own type, for game code that shares its behaviour (Wimpy -> FleeCommand)
            services.AddSingleton(type);
            services.AddSingleton<ICommandHandler>(provider => ActivatorUtilities.CreateInstance<CommandRunner>(
                provider, (ICommand)provider.GetRequiredService(type)));
        }

        return services;
    }
}
