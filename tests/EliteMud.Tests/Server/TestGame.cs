using EliteMud.Application.Affects;
using EliteMud.Application.Ai;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Effects;
using EliteMud.Application.Progression;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Server;

/// <summary>
/// A game where players type lines and read what they see. Lines go through the real router, aliases and all, with the
/// server's own command registration, so a test doesn't depend on how a command is built.
/// </summary>
internal sealed class TestGame : IDisposable
{
    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");

    private readonly ServiceProvider _services;
    private readonly WorldState _world;

    /// <param name="random">Dice for skill rolls, melee and the commands' own (default: real ones)</param>
    /// <param name="attackRules">What every attack must pass (default: the server's own rules)</param>
    /// <param name="spells">The spells there are, by id (default: the content's)</param>
    /// <param name="admin">Whether players may use admin commands such as skillset</param>
    /// <param name="effects">Kinds of effect to add to the game's own, for the test</param>
    /// <param name="renewals">The renewal policies content can name (default: the game's own)</param>
    /// <param name="content">The content folder skills, rules and spells come from (default: the repository's)</param>
    /// <param name="configure">Adds services, such as a database to save to; the last registration wins</param>
    public TestGame(
        WorldState world, Random? random = null, AttackRules? attackRules = null,
        IReadOnlyDictionary<int, SpellMetadata>? spells = null, bool admin = false,
        Action<EffectCatalog>? effects = null, RenewalPolicies? renewals = null,
        ICombatListener? listener = null, string? content = null, Action<IServiceCollection>? configure = null)
    {
        _world = world;
        content ??= Content;
        _services = BuildServices(
            world, random ?? Random.Shared, attackRules, spells, admin,
            effects ?? (_ => { }), renewals, listener, content, configure);
    }

    /// <summary>One of the game's services, such as <see cref="SpellCasting"/>.</summary>
    public T Service<T>() where T : notnull => _services.GetRequiredService<T>();

    public void Dispose() => _services.Dispose();

    /// <summary>Puts the player in the game, in their room. The caller disposes the connection.</summary>
    /// <param name="number">The connection's number (default: the same as the player's ID)</param>
    public TestConnection Connect(PlayerState player, int? number = null)
    {
        var connection = new TestConnection(number ?? player.Id, player);
        _services.GetRequiredService<ConnectionRegistry>().Add(connection.Context);
        _world.Population.Enter(player, player.RoomId);
        return connection;
    }

    /// <summary>
    /// The player types a line and it runs, as at the next pulse: at once, unless the player has to wait and the
    /// command waits too. Then it runs at a later <see cref="Pulse"/>.
    /// </summary>
    public async ValueTask<CommandOutcome> Type(TestConnection player, string line)
    {
        Queue(player, line);
        return await _services.GetRequiredService<InputPulse>().RunInputAsync(player.Context, CancellationToken.None)
            ?? CommandOutcome.Continue;
    }

    /// <summary>The player types a line, which waits for the next <see cref="Pulse"/>.</summary>
    public void Queue(TestConnection player, string line) => player.Context.Typed(line);

    /// <summary>What the server does ten times a second: runs what is due of every player's typed lines.</summary>
    public Task Pulse() => _services.GetRequiredService<InputPulse>().PulseAsync(CancellationToken.None);

    /// <summary>The player loses the connection, and the character stays in the world.</summary>
    public void LoseLink(TestConnection player)
    {
        player.Context.End();
        _services.GetRequiredService<ConnectionRegistry>().LoseLink(player.Context);
    }

    /// <summary>A linkless player is back, on that connection. The caller disposes it.</summary>
    public void Reconnect(TestConnection player) => _services.GetRequiredService<ConnectionRegistry>().Add(player.Context);

    /// <summary>The player leaves the game, as when they quit.</summary>
    public void Leave(TestConnection player)
    {
        player.Context.End();
        _world.Population.Leave(player.Context.Player);
        _services.GetRequiredService<ConnectionRegistry>().GoOffline(player.Context.Player);
    }

    /// <summary>That many game hours pass for the idle count, and for nothing else.</summary>
    public void PassIdleHours(int hours)
    {
        for (var hour = 0; hour < hours; hour++)
        {
            _services.GetRequiredService<GameTickService>().ProcessIdle();
        }
    }

    /// <summary>What the game tick does to fights: a round of each, then the mobs decide whom to attack.</summary>
    public async Task Tick()
    {
        var tick = _services.GetRequiredService<GameTickService>();
        await tick.ProcessCombatRoundAsync(CancellationToken.None);
        await tick.ProcessMobAiAsync(CancellationToken.None);
    }

    /// <summary>What the game tick does every game hour: affects wearing off, and regeneration.</summary>
    public void Regenerate()
    {
        var tick = _services.GetRequiredService<GameTickService>();
        tick.ProcessAffects();
        tick.ProcessRegeneration();
    }

    /// <summary>A game hour passes for the portals that are open, and for nothing else.</summary>
    public void PassPortalHour() => _services.GetRequiredService<GameTickService>().ProcessPortalTimeouts();

    /// <summary>What the game's act messages go through.</summary>
    public ActMessenger Act => _services.GetRequiredService<ActMessenger>();

    /// <summary>What the game has logged.</summary>
    public FakeLogCollector Log => _services.GetFakeLogCollector();

    /// <summary>
    /// A character without a connection, such as a mob, carries out a command. Returns what it would have been told;
    /// players in the room see the rest on their own connections.
    /// </summary>
    public string Run<TCommand>(ICombatant actor, string? argument = null) where TCommand : ICommand =>
        TestCommand.Run(
            _services.GetRequiredService<TCommand>(), actor, argument, _services.GetRequiredService<ActMessenger>());

    // What ServerBootstrap registers, without the database and the network
    private static ServiceProvider BuildServices(
        WorldState world, Random random, AttackRules? attackRules, IReadOnlyDictionary<int, SpellMetadata>? spellsById,
        bool admin, Action<EffectCatalog> effects, RenewalPolicies? renewals, ICombatListener? listener, string content,
        Action<IServiceCollection>? configure)
    {
        var skillFile = ContentLoader.ReadSkills(content);
        var skills = new SkillMetadataRegistry(skillFile.Skills, skillFile.Catalog);
        var spellFile = spellsById is null ? ContentLoader.ReadSpells(content) : null;
        // Spells a test makes have no slug, so they get one by their number
        var spells = new SpellMetadataRegistry(spellsById ?? spellFile!.Spells, spellFile?.Catalog
            ?? new AbilityCatalog<SpellId>(spellsById!.Select(spell => new AbilityIdentity<SpellId>(
                new SpellId(spell.Key), $"spell-{spell.Key}", spell.Value.Name, spell.Value.Status))));
        var formulas = new FormulaEvaluator(random);
        var rules = RulesContentLoader.Load(content).Rules;
        var stats = new EffectiveStats(rules, random);
        ServiceProvider? provider = null;
        var affectFiles = ContentLoader.ReadAffects(content);
        var affects = new AffectCatalog(affectFiles.Affects, affectFiles.Written, formulas);
        var catalog = GameEffects.Catalog(
            formulas, stats, () => provider!.GetRequiredService<CombatDamage>(), renewals, Melee,
            () => provider!.GetRequiredService<Application.Skills.AttackSkills>(), () => world, affects);
        effects(catalog);
        var services = new ServiceCollection()
            .AddFakeLogging()
            .AddSingleton(random)
            .AddSingleton(new AdminPolicy(admin ? [TestConnection.Account] : []))
            .AddSingleton<IWorldState>(world)
            .AddSingleton<IScriptEngine>(new MockScriptEngine())
            .AddSingleton(skills)
            .AddSingleton(spells)
            .AddSingleton(formulas)
            .AddSingleton(new Application.Skills.SkillRegistry(skills, formulas, catalog, Melee))
            .AddSingleton(_ => new SpellRegistry(spells, catalog))
            .AddSingleton(game => AffectDefinitions.Of(game.GetRequiredService<SpellRegistry>(), affects))
            .AddSingleton(rules)
            .AddSingleton<ExperienceService>()
            .AddSingleton<PlayerProgression>()
            .AddSingleton<CombatExperience>()
            .AddSingleton<CombatDamage>()
            .AddSingleton<ICombatListener, MobMemory>()
            .AddSingleton<MeleeRoll>()
            .AddSingleton(stats)
            .AddSingleton<ActMessageService>()
            .AddSingleton<ActMessenger>()
            .AddSingleton<PathfindingService>()
            .AddSingleton<MobAiService>()
            .AddSingleton<GameTickService>()
            .AddSingleton<GameStateGate>()
            .AddSingleton<CharacterSaveQueue>()
            .AddCommandHandlers()
            // The server's own rolls melee hits with real dice; the last registration wins
            .AddSingleton(game =>
            {
                var registry = game.GetRequiredService<Application.Skills.SkillRegistry>();
                registry.TryGetPassiveSkill(new SkillId(318), out var dodge);
                registry.TryGetPassiveSkill(new SkillId(328), out var parry);
                return new CombatCalculator(
                    dodge, parry, random);
            });
        if (attackRules != null)
        {
            services.AddSingleton(attackRules); // the last registration wins
        }

        if (listener != null)
        {
            services.AddSingleton(listener);
        }

        configure?.Invoke(services);
        provider = services.BuildServiceProvider();
        return provider;

        MeleeRoll Melee() => provider!.GetRequiredService<MeleeRoll>();
    }
}
