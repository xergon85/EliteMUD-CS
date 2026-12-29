using System.Net;
using EliteMud.Application.Affects;
using EliteMud.Application.Ai;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Effects;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.Session.Authentication;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Application.World.Validation;
using EliteMud.Data;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server.Adapters;
using EliteMud.Server.Adapters.Commands.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MobInstance = EliteMud.Application.World.MobInstance;

namespace EliteMud.Server;

internal static class ServerBootstrap
{
    public const int DefaultPort = 7500;

    private static ILogger Log => ServerLogging.Factory.CreateLogger(typeof(ServerBootstrap));

    /// <summary>The log folder, next to the database.</summary>
    public static string LogFolder => Path.GetFullPath(Path.Combine(ResolveContentRoot(), "..", "log"));

    public static (TelnetServer Server, GameTickService TickService, InputPulse InputPulse) CreateServer(int port) =>
        CreateServer(port, ResolveContentRoot());

    /// <param name="configure">Changes the services before the server is built (tests); the last registration wins</param>
    internal static (TelnetServer Server, GameTickService TickService, InputPulse InputPulse) CreateServer(
        int port, string contentRoot, Action<IServiceCollection>? configure = null)
    {
        WorldDefinition? world;
        IReadOnlyList<MobDefinition> mobs;
        IReadOnlyList<ObjectDefinition> objects;
        IReadOnlyList<ZoneDefinition> zones;
        IReadOnlyList<ContentFinding> loadFindings;
        var byLevel = ContentLoader.MobsByLevel(contentRoot);
        var mobSkills = ContentLoader.MobSkills(contentRoot);

        // Try loading from zone-grouped files first
        var zonesDirectory = Path.Combine(contentRoot, "..", "zones");
        if (Directory.Exists(zonesDirectory))
        {
            Log.LogInformation("Found zone-grouped content in {Path}", zonesDirectory);
            (world, mobs, objects, zones, loadFindings) =
                ContentLoader.LoadFromZoneFiles(zonesDirectory, byLevel: byLevel, mobSkills: mobSkills);

            if (world is not null)
            {
                PrintValidationSummary(world, mobs, objects, zones, [.. mobSkills.Findings, .. loadFindings]);
                return CreateServerFromContent(port, world, mobs, objects, zones, contentRoot, configure);
            }
        }

        // Fall back to old monolithic format
        Log.LogInformation("Loading from monolithic content in {Path}", contentRoot);
        world = ContentLoader.LoadWorld(contentRoot);
        if (world is null)
        {
            Log.LogWarning("Content not found under {Path}; using bootstrap world.", contentRoot);
            world = BuildBootstrapWorld();
        }
        else
        {
            Log.LogInformation("Loaded {Count} rooms from {Path}.", world.Rooms.Count, contentRoot);
        }

        (mobs, var mobFindings) = ContentLoader.LoadMobs(contentRoot, byLevel, mobSkills);
        (objects, var objectFindings) = ContentLoader.LoadObjects(contentRoot);
        zones = ContentLoader.LoadZones(contentRoot);
        loadFindings = [.. mobSkills.Findings, .. mobFindings, .. objectFindings];
        foreach (var line in ContentValidationReport.Details(loadFindings))
        {
            Log.LogWarning("Mistake in the content: {Finding}", line);
        }

        Log.LogInformation(
            "Loaded {Mobs} mobs, {Objects} objects, {Zones} zones from {Path}.",
            mobs.Count, objects.Count, zones.Count, contentRoot);

        return CreateServerFromContent(port, world, mobs, objects, zones, contentRoot, configure);
    }

    private static (TelnetServer Server, GameTickService TickService, InputPulse InputPulse) CreateServerFromContent(
        int port,
        WorldDefinition world,
        IReadOnlyList<MobDefinition> mobs,
        IReadOnlyList<ObjectDefinition> objects,
        IReadOnlyList<ZoneDefinition> zones,
        string contentRoot,
        Action<IServiceCollection>? configure)
    {
        var scripts = ContentLoader.LoadScripts(contentRoot);
        if (scripts.Count == 0)
        {
            Log.LogInformation("No scripts found; using bootstrap scripts.");
            scripts = BuildBootstrapScriptDefinitions();
        }

        // The spells are checked before there is a world, and hurt someone only once there is
        ServiceProvider? services = null;
        var rules = BuildRules(contentRoot, combat: () => services!.GetRequiredService<CombatDamage>(),
            melee: () => services!.GetRequiredService<MeleeRoll>(),
            skills: () => services!.GetRequiredService<Application.Skills.AttackSkills>(),
            world: () => services!.GetRequiredService<IWorldState>());
        var (skillMetadataRegistry, spellMetadataRegistry, formulaEvaluator, skillRegistry, spellRegistry,
            rulesContent, loadErrors, stats, _, _) = rules;
        ReportAffects(rules, Log);
        ReportSpells(rules, Log);
        ReportSkills(rules, Log);
        StopOnBrokenRules(rules);

        var worldState = BuildWorldState(world, mobs, objects, zones);
        var scriptEngine = BuildScriptEngine(scripts);

        // Get database path
        var dbPath = Path.Combine(contentRoot, "..", "elitemud.db");
        var connectionString = $"Data Source={dbPath}";

        // Before anything can change the file: also the older migrations would
        if (OldCharacters.AreIn(dbPath))
        {
            throw new OldDatabaseException(Path.GetFullPath(dbPath));
        }

        var adminPolicy = AdminPolicy.Load(Path.Combine(contentRoot, "..", AdminPolicy.ConfigFileName));

        var registrations = new ServiceCollection()
            // Logging: Serilog, set up in ServerLogging
            .AddSingleton(ServerLogging.Factory)
            .AddLogging()

            // Who may use admin commands
            .AddSingleton(adminPolicy)

            // World and scripting
            .AddSingleton<IWorldState>(worldState)
            .AddSingleton(scriptEngine)
            .AddSingleton(skillMetadataRegistry)
            .AddSingleton(spellMetadataRegistry)
            .AddSingleton(skillRegistry)
            .AddSingleton(spellRegistry)
            .AddSingleton(AffectDefinitions.Of(spellRegistry, rules.Affects))
            .AddSingleton(formulaEvaluator)
            .AddSingleton(rulesContent)
            .AddSingleton<ExperienceService>()
            .AddSingleton<PlayerProgression>()
            .AddSingleton<CombatExperience>()
            .AddSingleton<CombatDamage>()
            .AddSingleton<ICombatListener, MobMemory>()
            .AddSingleton<MeleeRoll>()
            .AddSingleton(stats)

            // Database
            .AddDbContext<EliteMudDbContext>(options =>
                options.UseSqlite(connectionString))

            // Repositories, and the clock that decides how long a deleted character's name is held
            .AddSingleton(TimeProvider.System)
            .AddScoped<IAccountRepository, AccountRepository>()
            .AddScoped<ICharacterRepository, CharacterRepository>()

            // Services
            .AddSingleton<IPasswordService, PasswordServiceAdapter>()
            .AddSingleton<IpBanService>(new IpBanService(banDurationMinutes: 15, maxFailedAttempts: 3))
            .AddScoped<AuthenticationHandler>() // one per connection, as the database context it uses
            .AddScoped<ICharacterDeletion, CharacterDeletion>()
            .AddSingleton<CharacterLocks>()
            .AddSingleton<ActMessageService>()
            .AddSingleton<ActMessenger>()
            .AddSingleton<PathfindingService>()
            .AddSingleton<MobAiService>()
            .AddSingleton<GameTickService>()
            .AddSingleton<GameStateGate>()
            .AddSingleton<CharacterSaveQueue>()

            // Commands and other services
            .AddCommandHandlers();
        configure?.Invoke(registrations);

        // Refuses a singleton that holds a scoped service, such as a database context every connection would share
        services = registrations.BuildServiceProvider(validateScopes: true);

        // Ensure database is created and migrated
        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EliteMudDbContext>();
            db.Database.Migrate();
            Log.LogInformation("Database initialized at {Path}", dbPath);
        }

        var commandRouter = services.GetRequiredService<CommandRouter>();
        var promptCatalog = services.GetRequiredService<PromptCatalog>();
        var connectionRegistry = services.GetRequiredService<ConnectionRegistry>();
        var ipBanService = services.GetRequiredService<IpBanService>();
        var tickService = services.GetRequiredService<GameTickService>();
        var saveQueue = services.GetRequiredService<CharacterSaveQueue>();

        var server = new TelnetServer(IPAddress.Any, port, promptCatalog, commandRouter, connectionRegistry,
            services, ipBanService, worldState, services.GetRequiredService<AffectDefinitions>(), saveQueue,
            services.GetRequiredService<GameStateGate>(), services.GetRequiredService<CharacterLocks>(),
            services.GetRequiredService<ActMessenger>(), services.GetRequiredService<Departures>(),
            services.GetRequiredService<ILogger<TelnetServer>>(), services.GetRequiredService<ILogger<TelnetSession>>());
        return (server, tickService, services.GetRequiredService<InputPulse>());
    }

    public static int? TryParsePort(string[] args)
    {
        if (args.Length == 0)
        {
            return null;
        }

        return int.TryParse(args[0], out var port) ? port : null;
    }

    private static WorldDefinition BuildBootstrapWorld()
    {
        var rooms = new Dictionary<int, RoomDefinition>
        {
            [1] = new RoomDefinition(
                1,
                "The Entry Hall",
                "A simple stone hall with torchlight flickering along the walls.",
                new List<ExitDefinition>
                {
                    new(Direction.North, 2)
                }),
            [2] = new RoomDefinition(
                2,
                "The Training Yard",
                "An open yard with worn practice dummies and sand underfoot.",
                new List<ExitDefinition>
                {
                    new(Direction.South, 1)
                })
        };

        return new WorldDefinition(rooms);
    }

    private static string ResolveContentRoot()
    {
        var directory = new DirectoryInfo(Environment.CurrentDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "content");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return Path.Combine(Environment.CurrentDirectory, "content");
    }

    private static IScriptEngine BuildScriptEngine(IReadOnlyList<ScriptDefinition> scripts)
    {
        var engine = new LuaScriptEngine();
        foreach (var script in scripts)
        {
            engine.RegisterAsync(script, CancellationToken.None);
        }

        return engine;
    }

    private static IReadOnlyList<ScriptDefinition> BuildBootstrapScriptDefinitions()
    {
        return new List<ScriptDefinition>
        {
            new(
                "entry-hall-look",
                "OnLook",
                "emit('Dust motes drift lazily in the torchlight.')",
                1),
            new(
                "training-yard-enter",
                "OnEnterRoom",
                "emit('You hear distant clangs of steel.')",
                2),
            new(
                "entry-hall-say",
                "OnSay",
                "if text:find('hello') then emit('An unseen voice whispers back.') end",
                1)
        };
    }

    /// <summary>
    /// What startup refuses to start with: abilities that clash, so that nobody could say which is meant, and a broken
    /// class/race file or formula, which would otherwise only show up in the middle of play.
    /// </summary>
    /// <exception cref="ContentConfigurationException">If there is any</exception>
    internal static void StopOnBrokenRules(LoadedRules rules)
    {
        if (rules.AbilityClashes.Count > 0)
        {
            throw new ContentConfigurationException(
                "Skills and spells share a number, name or slug:\n  " + string.Join("\n  ",
                    rules.AbilityClashes.Select(clash => $"{clash.Location}: {clash.Message}")));
        }

        if (rules.LoadErrors.Count > 0)
        {
            throw new ContentConfigurationException(
                $"{rules.LoadErrors.Count} problem(s) in class/race/progression content:\n  " +
                string.Join("\n  ", rules.LoadErrors));
        }

        Log.LogInformation(
            "Rules content: {Classes} classes, {Races} races, {XpCurves} XP curves, {LevelUpProfiles} level-up profiles.",
            rules.Rules.Classes.Count, rules.Rules.Races.Count, rules.Rules.XpCurves.Count,
            rules.Rules.LevelUpProfiles.Count);

        var formulaErrors = CheckFormulas(
            rules.Formulas, rules.SkillRegistry, rules.SpellRegistry, rules.Rules, rules.Affects);
        if (formulaErrors.Count > 0)
        {
            throw new ContentConfigurationException(
                $"{formulaErrors.Count} content formula(s) are broken:\n  " + string.Join("\n  ", formulaErrors));
        }
    }

    /// <summary>
    /// Load the zone files and the rules and check them, printing every finding. Returns the number of errors.
    /// Used by "--validate".
    /// </summary>
    public static int ValidateContent() => ValidateContent(ResolveContentRoot(), Console.Out);

    /// <summary>The same, for that content folder (its zones beside it), printed to that writer.</summary>
    internal static int ValidateContent(string contentRoot, TextWriter output)
    {
        var zonesDirectory = Path.Combine(contentRoot, "..", "zones");
        var mobSkills = ContentLoader.MobSkills(contentRoot);
        var (world, mobs, objects, zones, loadFindings) = ContentLoader.LoadFromZoneFiles(
            zonesDirectory, byLevel: ContentLoader.MobsByLevel(contentRoot), mobSkills: mobSkills);
        var findings = world is null
            ?
            [
                new ContentFinding(ContentSeverity.Error, "No world content", zonesDirectory, "no grouped zone files"),
                .. mobSkills.Findings
            ]
            : Validate(world, mobs, objects, zones, [.. mobSkills.Findings, .. loadFindings], contentRoot).ToList();

        // A bad skill document doesn't hide other skill or spell findings.
        var rules = BuildRules(contentRoot);
        findings.AddRange(rules.AffectFindings);
        findings.AddRange(rules.SpellFindings.Select(finding => finding.ToContentFinding()));
        findings.AddRange(rules.SkillFindings.Select(finding => finding.ToContentFinding()));
        findings.AddRange(rules.AbilityClashes);
        output.WriteLine();
        foreach (var line in ContentValidationReport.Details(findings))
        {
            output.WriteLine(line);
        }

        foreach (var error in rules.LoadErrors)
        {
            output.WriteLine($"Error\tBroken rules content\t{error}");
        }

        var formulaErrors = CheckFormulas(
            rules.Formulas, rules.SkillRegistry, rules.SpellRegistry, rules.Rules, rules.Affects);
        foreach (var error in formulaErrors)
        {
            output.WriteLine($"Error\tBroken formula\t{error.ReplaceLineEndings(" ")}");
        }

        output.WriteLine();
        output.WriteLine("Summary:");
        foreach (var line in ContentValidationReport.Summarize(findings))
        {
            output.WriteLine($"  {line}");
        }

        if (rules.LoadErrors.Count > 0)
        {
            output.WriteLine($"  Error    {rules.LoadErrors.Count,5}  Broken rules content");
        }

        if (formulaErrors.Count > 0)
        {
            output.WriteLine($"  Error    {formulaErrors.Count,5}  Broken formula");
        }

        return ContentValidationReport.CountErrors(findings) + rules.LoadErrors.Count + formulaErrors.Count;
    }

    /// <summary>
    /// What startup tells of the affects with files of their own: each mistake. The game starts without those affects, and
    /// without the skills that give them.
    /// </summary>
    internal static void ReportAffects(LoadedRules rules, ILogger log)
    {
        foreach (var finding in rules.AffectFindings)
        {
            log.LogError("Affect content: {Location}: {Message}", finding.Location, finding.Message);
        }

        log.LogInformation("Affect content: {Count} affects with files of their own.", rules.Affects.Definitions.Count);
    }

    /// <summary>
    /// What startup tells of the spell content: each finding, the file's and the registry's, at its severity and
    /// place, then how many errors, warnings and disabled spells there are, and how to see them all. The game starts
    /// with the spells it can use.
    /// </summary>
    internal static void ReportSpells(LoadedRules rules, ILogger log)
    {
        foreach (var finding in rules.SpellFindings)
        {
            log.Log(finding.Severity == ContentSeverity.Error ? LogLevel.Error : LogLevel.Warning,
                "Spell content: {Finding}", finding.Detail);
        }

        var errors = rules.SpellFindings.Count(finding => finding.Severity == ContentSeverity.Error);
        var warnings = rules.SpellFindings.Count(finding => finding.Severity == ContentSeverity.Warning);
        if (errors + warnings == 0)
        {
            log.LogInformation("Spell content: {Count} spells, no problems found.", rules.SpellRegistry.GetAllSpells().Count);
            return;
        }

        log.Log(errors > 0 ? LogLevel.Error : LogLevel.Warning,
            "*** Spell content: {Errors} error(s), {Warnings} warning(s), {Disabled} spell(s) disabled. The game " +
            "starts with the {Playable} it can use. For every detail run: {Command} ***",
            errors, warnings, rules.DisabledSpells, rules.SpellRegistry.GetAllSpells().Count, ValidateCommand);
    }

    /// <summary>Report skill-file findings once and summarize which definitions loaded.</summary>
    internal static void ReportSkills(LoadedRules rules, ILogger log)
    {
        foreach (var finding in rules.SkillFindings)
        {
            log.Log(finding.Severity == ContentSeverity.Error ? LogLevel.Error : LogLevel.Warning,
                "Skill content: {Finding}", finding.Detail);
        }

        var errors = rules.SkillFindings.Count(finding => finding.Severity == ContentSeverity.Error);
        var warnings = rules.SkillFindings.Count(finding => finding.Severity == ContentSeverity.Warning);
        if (errors + warnings == 0)
        {
            log.LogInformation("Skill content: {Count} skills, no problems found.", rules.SkillRegistry.AvailableCount);
            return;
        }

        log.Log(errors > 0 ? LogLevel.Error : LogLevel.Warning,
            "*** Skill content: {Errors} error(s), {Warnings} warning(s), {Disabled} skill(s) disabled. The game " +
            "starts with the {Playable} it can use. For every detail run: {Command} ***",
            errors, warnings, rules.DisabledSkills, rules.SkillRegistry.AvailableCount, ValidateCommand);
    }

    private const string ValidateCommand = "dotnet run --project src/EliteMud.Server -- --validate";

    /// <summary>
    /// Load the class, race and progression rules and the skill and spell metadata, and create the skills and spells,
    /// with the effects' handlers. Used by startup and by "--validate".
    /// </summary>
    /// <param name="combat">Where the effects' damage is dealt; without it, as for --validate, none can be</param>
    /// <param name="melee">What a skill's blow is rolled with; without it, as for --validate, none can be</param>
    /// <param name="skills">The skills that a skill can use; without it, as for --validate, none can be</param>
    /// <param name="world">Where the effects' things fall; without it, as for --validate, nothing can</param>
    internal static LoadedRules BuildRules(
        string contentRoot, Func<CombatDamage>? combat = null, Func<MeleeRoll>? melee = null,
        Func<Application.Skills.AttackSkills>? skills = null, Func<IWorldState>? world = null)
    {
        // The skills and spells first: the classes name what they teach
        var skillFile = ContentLoader.ReadSkills(contentRoot);
        var spellFile = ContentLoader.ReadSpells(contentRoot);
        var (rulesContent, loadErrors) = RulesContentLoader.Load(
            contentRoot, new ClassTraining(skillFile.Claims, spellFile.Claims));
        var stats = new EffectiveStats(rulesContent);
        var skillMetadataRegistry = new SkillMetadataRegistry(skillFile.Skills, skillFile.Catalog);
        var spellMetadataRegistry = new SpellMetadataRegistry(spellFile.Spells, spellFile.Catalog, spellFile.Names);
        var formulaEvaluator = new FormulaEvaluator();
        // The affects before the effects that name them
        var affectFiles = ContentLoader.ReadAffects(contentRoot);
        var affects = new AffectCatalog(affectFiles.Affects, affectFiles.Written, formulaEvaluator);
        var effects = GameEffects.Catalog(formulaEvaluator, stats,
            combat ?? (() => throw new InvalidOperationException("Content that is only checked hurts nobody.")),
            melee: melee, skills: skills, world: world, affects: affects);

        return new LoadedRules(
            skillMetadataRegistry,
            spellMetadataRegistry,
            formulaEvaluator,
            new Application.Skills.SkillRegistry(skillMetadataRegistry, formulaEvaluator, effects, melee,
                skillFile.Claims.Select(claim => claim.Slug).OfType<string>().ToHashSet()),
            new SpellRegistry(spellMetadataRegistry, effects),
            rulesContent,
            loadErrors,
            stats,
            skillFile,
            spellFile)
        {
            Affects = affects,
            AffectFindings = [.. affectFiles.Findings, .. affects.Findings]
        };
    }

    /// <param name="SpellFile">The spell file as read, with what reading it found</param>
    internal sealed record LoadedRules(
        SkillMetadataRegistry Skills,
        SpellMetadataRegistry Spells,
        FormulaEvaluator Formulas,
        Application.Skills.SkillRegistry SkillRegistry,
        SpellRegistry SpellRegistry,
        RulesContent Rules,
        IReadOnlyList<string> LoadErrors,
        EffectiveStats Stats,
        SkillFile SkillFile,
        SpellFile SpellFile)
    {
        /// <summary>The affects with a file of their own.</summary>
        public required AffectCatalog Affects { get; init; }

        /// <summary>Every mistake in the affects' files, from reading and from binding them.</summary>
        public required IReadOnlyList<ContentFinding> AffectFindings { get; init; }

        /// <summary>Every skill and spell file that shares a number, slug or name with another, of either kind.</summary>
        public IReadOnlyList<ContentFinding> AbilityClashes { get; } =
            ContentLoader.AbilityClashes(SkillFile.Claims.Concat(SpellFile.Claims));

        /// <summary>Every skill finding, from file discovery and reading.</summary>
        public IReadOnlyList<SkillFinding> SkillFindings { get; } = [.. SkillFile.Findings, .. SkillRegistry.Findings];

        public int DisabledSkills => SkillFile.LeftOut + SkillRegistry.Findings
            .Select(finding => finding.Id).Distinct().Count();

        /// <summary>Every spell finding, the file's and the registry's, once each: what startup and --validate tell.</summary>
        public IReadOnlyList<SpellFinding> SpellFindings { get; } = [.. SpellFile.Findings, .. SpellRegistry.Findings];

        /// <summary>The entries of the spell file that can't be cast: left out when read, or refused when bound.</summary>
        public int DisabledSpells => SpellFile.LeftOut + SpellRegistry.Refused;
    }

    /// <summary>
    /// Run every skill, spell, affect and level-up formula once with sample inputs (syntax, unknown variables, result type).
    /// </summary>
    /// <param name="affects">The affects with a file of their own: none unless given</param>
    internal static IReadOnlyList<string> CheckFormulas(
        FormulaEvaluator formulaEvaluator,
        Application.Skills.SkillRegistry skillRegistry,
        SpellRegistry spellRegistry,
        RulesContent rulesContent,
        AffectCatalog? affects = null) =>
        FormulaChecker.Check(formulaEvaluator, FormulaSlots(skillRegistry, spellRegistry, rulesContent, affects));

    /// <summary>Every skill, spell, affect and progression formula of the content, by where it is written.</summary>
    internal static IEnumerable<FormulaSlot> FormulaSlots(
        Application.Skills.SkillRegistry skillRegistry, SpellRegistry spellRegistry, RulesContent rulesContent,
        AffectCatalog? affects = null)
    {
        var spells = spellRegistry.ValidationSpells.SelectMany(spell => spell is IFormulaSource source
            ? source.FormulaSlots.Select(slot => slot with { Name = SpellFormulaAt(spell, slot.Name) })
            : []);

        return skillRegistry.ValidationFormulas
            .Concat(spells)
            .Concat(affects?.FormulaSlots ?? [])
            .Concat(rulesContent.LevelUpProfiles.Values.SelectMany(LevelUpFormulaSlots))
            .Append(new FormulaSlot(
                "progression/rules.maxGainFormula",
                rulesContent.Progression.MaxGainFormula,
                typeof(Application.Formulas.GainCapInputs),
                FormulaResult.Number));
    }

    /// <summary>
    /// Where a spell's formula is written, told as a spell finding is: "rules/spells/wards/favor.json,
    /// effects[0].amount (spell 32 'magic missile')". A spell names its formulas "name.field", the field as
    /// written in its file.
    /// </summary>
    private static string SpellFormulaAt(ISpellHandler spell, string slot)
    {
        var field = slot.StartsWith($"{spell.Name}.", StringComparison.Ordinal) ? slot[(spell.Name.Length + 1)..] : slot;
        return new SpellFinding(ContentSeverity.Error, "", spell.Metadata.Source?.File, field, spell.Id.Value, spell.Name, "")
            .Location;
    }

    private static IEnumerable<FormulaSlot> LevelUpFormulaSlots(LevelUpProfileDefinition profile)
    {
        var inputs = typeof(Application.Formulas.LevelUpInputs);
        yield return new FormulaSlot($"level-up/{profile.Id}.hpGain", profile.HpGainFormula, inputs, FormulaResult.Number);
        yield return new FormulaSlot($"level-up/{profile.Id}.manaGain", profile.ManaGainFormula, inputs, FormulaResult.Number);
        yield return new FormulaSlot($"level-up/{profile.Id}.moveGain", profile.MoveGainFormula, inputs, FormulaResult.Number);
    }

    // Warning mode: problems are reported, but the server still starts.
    private static void PrintValidationSummary(
        WorldDefinition world,
        IReadOnlyList<MobDefinition> mobs,
        IReadOnlyList<ObjectDefinition> objects,
        IReadOnlyList<ZoneDefinition> zones,
        IReadOnlyList<ContentFinding> loadFindings)
    {
        var findings = Validate(world, mobs, objects, zones, loadFindings, ResolveContentRoot());
        if (findings.Count == 0)
        {
            Log.LogInformation("Content check: no problems found.");
            return;
        }

        Log.LogInformation("Content check (run with --validate for details):");
        foreach (var line in ContentValidationReport.Summarize(findings))
        {
            Log.LogInformation("  {Line}", line);
        }
    }

    private static IReadOnlyList<ContentFinding> Validate(
        WorldDefinition world,
        IReadOnlyList<MobDefinition> mobs,
        IReadOnlyList<ObjectDefinition> objects,
        IReadOnlyList<ZoneDefinition> zones,
        IReadOnlyList<ContentFinding> loadFindings,
        string contentRoot) =>
        ContentValidator.Validate(
            world,
            mobs.GroupBy(mob => mob.Id).ToDictionary(group => group.Key, group => group.First()),
            objects.GroupBy(obj => obj.Id).ToDictionary(group => group.Key, group => group.First()),
            zones,
            ContentLoader.LoadAcceptedFindings(contentRoot),
            loadFindings);

    private static WorldState BuildWorldState(
        WorldDefinition world,
        IReadOnlyList<MobDefinition> mobs,
        IReadOnlyList<ObjectDefinition> objects,
        IReadOnlyList<ZoneDefinition> zones)
    {
        var mobDefinitions = new Dictionary<int, MobDefinition>();
        foreach (var mob in mobs)
        {
            mobDefinitions[mob.Id] = mob;
        }

        var objectDefinitions = new Dictionary<int, ObjectDefinition>();
        foreach (var obj in objects)
        {
            objectDefinitions[obj.Id] = obj;
        }

        var roomMobs = new Dictionary<int, List<MobInstance>>();
        var roomObjects = new Dictionary<int, List<ObjectInstance>>();
        foreach (var roomId in world.Rooms.Keys)
        {
            roomMobs[roomId] = new List<MobInstance>();
            roomObjects[roomId] = new List<ObjectInstance>();
        }

        var worldState = new WorldState(world, mobDefinitions, objectDefinitions, roomMobs, roomObjects, zones);
        worldState.ResetAllZones();
        return worldState;
    }
}
