# EliteMUD-CS

EliteMUD-CS is an in-progress C# rewrite of the original EliteMUD codebase. The
project aims to preserve legacy gameplay while moving the server to .NET 11,
versioned JSON world content, SQLite persistence, and sandboxed Lua scripting.

The server supports multiple Telnet sessions, account and character creation,
character persistence, world exploration, inventory and equipment, combat,
skills and spells, zone resets, and several NPC behaviors. Legacy parity is
still under development; see the [roadmap](docs/roadmap.md) for current status
and known gaps.

## Requirements

- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- A Telnet-compatible MUD client or command-line Telnet client
- Linux, macOS, or Windows for development; Linux is the deployment target

## Quick Start

Clone the repository, then run these commands from its root:

```bash
dotnet restore EliteMUD.sln
dotnet run --project src/EliteMud.Server
```

The server listens on all interfaces on port `7500` by default. Connect with a
MUD client or Telnet:

```bash
telnet localhost 7500
```

If Telnet is unavailable, a basic connection can also be made with Netcat:

```bash
nc localhost 7500
```

Follow the prompts to create an account and character. Stop the server with
`Ctrl+C`.

The server logs to the console and to `log/elitemud-YYYYMMDD.log` next to the
database (one file a day, the last 14 kept).

To use a different port, pass it as the first argument:

```bash
dotnet run --project src/EliteMud.Server -- 7600
```

## Development

Build the solution:

```bash
dotnet build EliteMUD.sln
```

Run all tests:

```bash
dotnet test EliteMUD.sln
```

Run a specific test class or test by name:

```bash
dotnet test tests/EliteMud.Tests --filter "FullyQualifiedName~Namespace.ClassName"
dotnet test tests/EliteMud.Tests --filter "FullyQualifiedName~Namespace.ClassName.TestName"
```

## Content and Persistence

World definitions are stored as versioned JSON. The server searches upward
from its working directory for `content/`, so running it from the repository
root is recommended.

- `content/` contains the monolithic room, mob, object, zone, script, skill,
  and spell definitions.
- `zones/` contains grouped legacy world files, one file per zone. When this
  directory exists beside `content/`, the server loads it before the
  monolithic world files.
- `elitemud.db` is the local SQLite database for accounts, characters, and
  runtime state. It is created beside `content/` and migrations are applied
  automatically at startup.

The SQLite database is intentionally ignored by Git. World content belongs in
versioned files rather than the runtime database. See the
[content schema](docs/content-schema.md) before changing content formats.

## Legacy Content Importer

`EliteMud.Cli` converts legacy EliteMUD world data to JSON and can group an
imported world into per-zone files.

Show the available commands:

```bash
dotnet run --project src/EliteMud.Cli -- --help
```

Import legacy world files:

```bash
dotnet run --project src/EliteMud.Cli -- import ../EliteMUD ./output
```

Group imported content by zone:

```bash
dotnet run --project src/EliteMud.Cli -- group ./output ./zones
```

The importer accepts `--no-rooms`, `--no-zones`, `--no-mobs`, and
`--no-objects` when only part of a legacy world should be converted.

## Solution Layout

[EliteMUD.sln](EliteMUD.sln) has two entry points. Run **Server** to play or
**Cli** to import legacy content. Gameplay currently spans **Game** and
**Application**.

| Project | What lives here today |
| --- | --- |
| [EliteMud.Server](src/EliteMud.Server) | Loads content, accepts Telnet connections, queues input and output, schedules game ticks and coordinates saves. |
| [EliteMud.Application](src/EliteMud.Application) | Runs commands, combat, skills, spells and mob AI. Tracks the live world and handles login and character mapping. |
| [EliteMud.Game](src/EliteMud.Game) | Defines characters, items, rooms and game rules. Implements shared calculations such as regeneration and combat rolls. |
| [EliteMud.Data](src/EliteMud.Data) | Stores accounts and characters in SQLite through EF Core. Owns repositories and database migrations. |
| [EliteMud.Scripting](src/EliteMud.Scripting) | Checks and evaluates Lua formulas and runs script hooks through MoonSharp. |
| [EliteMud.Generators](src/EliteMud.Generators) | Checks stat definitions and generates their registration code when Application builds. |
| [EliteMud.Cli](src/EliteMud.Cli) | Provides the `import` and `group` commands for legacy world content. |
| [EliteMud.Legacy](src/EliteMud.Legacy) | Parses the original world files and converts them into content the C# game understands. |
| [EliteMud.Tests](tests/EliteMud.Tests) | Exercises gameplay, content loading and persistence. Architecture tests guard dependencies between systems. |

World and rule definitions live in `content/`. Grouped legacy zone files live in `zones/`.

### Following a command

When a player types `bash guard`, Server queues the line. Application's
[BashCommand](src/EliteMud.Application/Commands/BashCommand.cs) decides whether
the player means a character or a door. The attack uses Game's
[ICombatant](src/EliteMud.Game/ICombatant.cs) contract for both players and mobs.
Server delivers the resulting messages to connected players.

### Where we want to take this

The [game architecture discussion](docs/vision/game-architecture.md) starts with
a goal of running a complete encounter in **Game** without starting a Telnet
server or opening a database. Server would decide when a combat round starts.
Game would decide who acts, what happens and what each character sees.

The [planned content editor](docs/vision/content-tooling-and-export.md) should
use the same content checks as the server and CI. A builder previewing a mob
should also get the same effective stats the game uses in combat. A shared
content library is one option. Whether Application still needs a separate
project depends on which workflows the server and website end up sharing.

## Documentation

- [Development roadmap and feature status](docs/roadmap.md)
- [World content schema](docs/content-schema.md)
- [Legacy character creation reference](docs/LEGACY_CHARACTER_CREATION.md)
- [How we design EliteMUD](docs/architecture.md)
- [Content-driven spells, effects and affects](docs/vision/content-driven-spells.md)
- [Legacy skills and spells source index](docs/reference/legacy-skills-and-spells.md)

## Project Status

EliteMUD-CS is under active development and is not yet a production-ready
replacement for the legacy server. Compatibility with original EliteMUD
behavior is preferred when implementing or changing gameplay systems.
