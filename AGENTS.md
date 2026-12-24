# EliteMUD-CS Agent Guide

This file guides agentic coding assistants working in this repository.

## Repository Overview
- Targets Linux; content data lives in versioned JSON under `content/`.

## Architecture
- Before designing, building or reviewing a feature, read [How we design EliteMUD](docs/architecture.md).
  Check the relevant decisions in `docs/intents/`, the system notes in `docs/vision/` and the code on the
  job's base branch. Keep open questions and future ideas out of the current scope.
- For design changes, briefly name who owns the rule, which callers should stay unchanged and what adding
  the next example would take. Use the existing intent, plan or progress update.
- For a new extension point, prove it with a second example through the same interface. For a dependency
  that must stay out, extend the relevant test in `tests/EliteMud.Tests/Architecture/` where practical.
- For state changes, test a failure after the first check succeeds. Follow it through to what the player
  sees and what survives a save when applicable.
- In the handoff, flag any change of ownership or departure from legacy, explain why and point to the
  test that demonstrates the decision. Record agreed, lasting design changes in `docs/architecture.md`.

## Run
- `dotnet run --project src/EliteMud.Server`
- Optional port override: `dotnet run --project src/EliteMud.Server -- 7600`
- Logs go to the console and to `log/elitemud-YYYYMMDD.log` at the repo root (gitignored). Classes take an
  `ILogger<T>`; Serilog is set up only in `ServerLogging`. Debug is off.
- Admin commands (`zreset`, `goto`, `load`, `setlevel`, `skillset`) only work for accounts listed in
  `elitemud.config.json` at the repo root (gitignored; copy `elitemud.config.example.json`). No file = no admins.
  `skillset <online-player|me> <ability> <proficiency>` sets a skill or a spell, by full name, slug or number:
  `skillset me "second attack" 75`.

## Code Style Guidelines
### General
- Avoid unrelated changes during feature work.
- Keep `Program.cs` minimal (entry point only).
- Prefer records for immutable data models.

### Error Handling
- Fail fast for configuration errors; log a clear message to console.
- For content parsing, prefer graceful fallback with a warning.

### Async / Concurrency
- Avoid blocking calls in the Telnet session loop.
- Game state changes one thing at a time: commands, tick passes, joins/leaves and save reads hold `GameStateGate`.
  Sending output inside it is fine (sessions queue it); database work is not, and the gate isn't re-entrant.

### Networking / Telnet
- Keep Telnet parsing minimal and robust.
- Avoid per-byte allocations in hot paths.
- Treat input as untrusted; sanitize and trim.

### Content Loading
- Keep content schemas forward-compatible (versioned).
- Prefer adapters instead of in-place format changes.

### Scripting
- Lua via MoonSharp in `EliteMud.Scripting`.
- Restrict scripts to safe APIs via exposed bindings.
- Scripts may be filtered by room ID when present.

### Persistence
- Use SQLite for runtime/player data only.
- Keep world content in versioned files, not the DB.
- **Never drop tables/columns that hold data without a migration** — follow `docs/database-migrations.md` for any
  EF Core schema change.

## Project Conventions
- Commands, skills and spells take an `ICombatant`, so they work for players and mobs alike. `CharacterRuleTests`
  fails when a new one depends on `PlayerState` or `ConnectionContext`. Known exceptions are in
  `tests/EliteMud.Tests/Architecture/player-only-types.json`; it shrinks by itself, so commit it when it does, and ask
  before adding to it.
- Anything hostile takes an `Attack`, from `Attack.Start`: damage, which starts a fight, and a harmful affect, which
  doesn't. What every attack must pass is the list in `AttackRules`; what only one skill asks for stays with the skill.
  `CombatDamage` takes nothing else, except `HurtSelf` for damage someone does to themselves.
- Commands like `zreset` reset zone mobs; update content if behavior changes.
- Keep bootstrap content as fallback if `content/` is missing.
- When adding new content types, update `docs/content-schema.md`.

## Legacy Source Lookup
- Original C source: `~/Dev/elitemud/src` (frozen; several files are ISO-8859-1, so plain `grep` misses matches).
- Indexed UTF-8 copy: `~/Dev/elitemud-index` (read-only, same line numbers as the original, cscope index prebuilt).
- Prefer cscope over grep (`cd ~/Dev/elitemud-index` first):
  - Definition: `cscope -d -L -1 advance_level`
  - Callers: `cscope -d -L -3 gain_exp`
  - Functions called by: `cscope -d -L -2 group_gain`
  - All uses of a symbol: `cscope -d -L -0 titles`
  - Text search: `cscope -d -L -4 "You receive"`
- Commands defined with `ACMD(do_x)` / `SPECIAL(x)` show the macro name as the enclosing function; use the line number.
- The index never needs rebuilding unless the legacy source changes.

## Documentation
- Retire a plan when its work is complete. Move lasting design decisions to `docs/architecture.md`
  and content contracts to `docs/content-schema.md`. Link outstanding work to GitHub Issues.
  Keep the reasoning in `docs/intents/` and history in Git. Before removing the plan, preserve
  unique findings, check that remaining work is tracked and update links to point to its new home.
- For spell architecture discussions, read `docs/vision/content-driven-spells.md` first and update its decisions and next question as the discussion moves on.
- Keep roadmap in `docs/roadmap.md`.
- Keep content schema in `docs/content-schema.md`.
- EF Core migration procedure: `docs/database-migrations.md`.
