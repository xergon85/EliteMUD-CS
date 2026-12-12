# The game builds and runs on .NET 11 and C# 15, with the same behaviour

## Why

> ".NET 11 went GA on 2026-11-10 and ships C# 15 as its default language version. Move every project from `net10.0` to
> `net11.0` and pick up C# 15." "… .NET 9, and with it the EF Core 9 we still use, went out of support on 2026-11-10."
> (#152)

## Shape

Issue #152 holds the steps and the breaking changes, checked against the code. Follow it, with what has changed on
main since it was written:

1. `global.json` pins SDK `11.0.100` with `rollForward: latestFeature`.
2. A root `Directory.Build.props` sets `TargetFramework=net11.0` and `Nullable=enable`; each csproj loses those two. No
   `LangVersion`: `net11.0` defaults to C# 15.
3. Packages:
   - EF Core Sqlite and Design 9.0.0 -> 11.0.x (two projects). This should clear NU1903 (#151).
   - Remove `Microsoft.Extensions.Hosting.Abstractions` (Server), now in the shared framework (NU1510). The
     `DependencyInjection.Abstractions` references the issue names are already gone. Remove any other reference that gives
     NU1510 (check `Logging.Abstractions`); keep `Microsoft.Extensions.DependencyInjection`.
   - Test SDK, xunit runner and coverlet to their current versions. Other packages (Serilog, BCrypt, MoonSharp, ArchUnitNET,
     `Diagnostics.Testing`) only if they warn or break on .NET 11.
   - `dotnet-ef` 11.x in a local tool manifest, `.config/dotnet-tools.json`, so `dotnet tool restore` gives everyone the
     same version.
4. `dotnet ef migrations has-pending-model-changes` (see `docs/database-migrations.md`). A diff gets a new migration; old
   migrations are not edited.
5. README.md (lines 4, 15) and docs/roadmap.md (lines 5, 16) say .NET 11.

What has gone since the issue: the API project, so the OpenApi update and the Kestrel check drop out.

## Choices

- **`dotnet-ef` in a local tool manifest, not the global tool.** Options were: A, a manifest in the repo, so everyone and
  CI (#107) get the same version and the agent changes nothing outside its worktree; B, update the global tool as #152
  says, which changes the owner's machine for every project. The owner chose A.

## Scenarios

1. **It builds on .NET 11.** Every project targets `net11.0` through `Directory.Build.props`, and no csproj sets
   `TargetFramework` or `Nullable` itself. `global.json` pins `11.0.100`. `dotnet build` shows no NU1510 and no NU1903, and
   no warning that wasn't there before (compare the warning list before and after).
   - `dotnet build EliteMUD.sln --no-incremental` on 355fd87 (SDK 10.0.100) and after the change (SDK 11.0.100, from
     `global.json`). Every project builds to `bin/Debug/net11.0/`. The unique warnings, by file and line:

     | Warning | Before | After |
     |---|---|---|
     | NU1903 `SQLitePCLRaw.lib.e_sqlite3` 2.1.10 (Application, Data, Server, Tests) | 4 | 0 |
     | NU1510 | 0 | 0 |
     | xUnit2029 / xUnit2030 in `MobAiServiceTests.cs` (320, 321, 339, 357) | 4 | 4 |
     | CS8604 in `CombatTickTests.cs` (294, 295) and `EffectiveStatsTests.cs` (206) | 3 | 3 |
     | CS8602 in `CharacterMapperPersistenceTests.cs` (581, 582) | 2 | 2 |
     | Total | 13 | 9 |

     Nothing new; the nine left are in the tests and were there before.
   - `dotnet list package --vulnerable --include-transitive`: no vulnerable packages in any project. SQLite now comes in as
     `SQLitePCLRaw.*` 3.0.5, through EF Core 11.
2. **The tool comes with the repo.** In a clean clone, `dotnet tool restore` gives dotnet-ef 11.x, and
   `dotnet ef migrations has-pending-model-changes` reports no changes, or the new migration that makes it so is in the
   pull request.
   - `dotnet tool restore` → "Restore was successful."; `dotnet tool list` shows `dotnet-ef 11.0.1` from
     `.config/dotnet-tools.json`; `dotnet ef --version` → `11.0.1` (the local tool is used before the global one).
   - `dotnet ef migrations has-pending-model-changes --project src/EliteMud.Data --startup-project src/EliteMud.Server`
     → "No changes have been made to the model since the last migration." No new migration.
   - The same in a clean export of the branch (`git archive`): `dotnet tool restore`, then `dotnet build`, then the check.
     Run before any restore, `dotnet ef` stops with "Unable to retrieve project metadata. Restore the project …", as it
     always has.
3. **Same behaviour.** The whole test suite passes as before: only `LegacyImporterTests.ImportAsync_WritesObjectData` fails.
   - Before (net10.0): `Failed: 1, Passed: 1234, Skipped: 0, Total: 1235`.
   - After (net11.0): `Failed: 1, Passed: 1234, Skipped: 0, Total: 1235`. The failure is the known one, with the same
     message (`Assert.True() Failure`).
4. **An existing database still works.** With a copy of the owner's `elitemud.db` in the worktree, the server starts, an
   existing character logs in, moves, saves and logs in again. Its `CreatedAt`, `LastLogin` and `LastPlayed` are the same
   as read with .NET 10 before the change, apart from the new login itself (EF 10's SQLite date change).
   - The owner's `elitemud.db`, `-wal`, `-shm` and `elitemud.config.json` were copied into the worktree before any change.
   - Still on .NET 10 (EF 9.0.0), the server was started against the copy on port 7618. It applied the one migration the
     copy lacked (`AddAliases`). A new account `probeten` and character `Probeten` were made, so their password is known;
     the character went up to The Temple Of Midgaard (3001), saved and quit.
   - On .NET 11 (EF 11.0.1), the server started against the same copy ("No migrations were applied. The database is
     already up to date."). `Probeten` logged in at the temple, went north to By the Temple Altar (3054), saved, quit, and
     logged in again by the altar.
   - The timestamps were read twice each time: raw, with `sqlite3 … quote(CreatedAt)`, and through EF, with a small
     console program that loads `Accounts` and `Characters` through `EliteMudDbContext` and prints value, `Kind` and
     `Ticks`. Raw, before (.NET 10) and after (.NET 11):

     | Row | CreatedAt | LastLogin / LastPlayed before | after |
     |---|---|---|---|
     | Account 10 probeten | `'2026-12-12 18:59:53.443056'` (same) | `'2026-12-12 19:00:32.679571'` | `'2026-12-12 19:02:11.697004'` |
     | Character 10 Probeten | `'2026-12-12 19:00:13.254107'` (same) | `'2026-12-12 19:00:36.566596'` | `'2026-12-12 19:02:14.134184'` |

   - The other twelve rows (the owner's six accounts and six characters) are the same, raw and through EF, as in the
     owner's file before anything ran. They are not copied here, since the repository is public. Only `probeten`'s
     `LastLogin` and `Probeten`'s `LastPlayed` moved, to the time of the new login, in UTC, stored in the same format as
     before (no offset, six decimals).
   - Through EF, every value reads the same `Ticks` before and after, with `Kind=Unspecified` on both EF 9 and EF 11. For
     example `Character 10 Probeten: CreatedAt=2026-12-12 19:00:13.254107 Kind=Unspecified Ticks=639326988132541070` on
     both. The EF 10 change to `Microsoft.Data.Sqlite` (text without an offset read as UTC) does not reach us: EF reads these
     columns as `DateTime` itself, and the values never held an offset.
   - The server's startup log, apart from migrations and sessions, is the same line for line: content loads as before
     (6389 rooms, 2430 mobs, 2828 objects, 105 zones).
5. **A new database still works.** Without `elitemud.db`, the server creates one and starts. The error it logged before
   (`AddContainerPersistence` running `PRAGMA foreign_keys = 0` inside a transaction) is reported as it is after the
   change: still there, gone, or worse.
   - Before (355fd87, .NET 10, EF 9): all 13 migrations applied, the server listened, and it logged `[ERR] The migration
     operation 'PRAGMA foreign_keys = 0;' from migration 'AddContainerPersistence' cannot be executed in a transaction. …`
   - After (.NET 11, EF 11): all 13 migrations applied, the server listened and showed the login screen. The same message is
     there, now as `[WRN]`. EF 11 logs it at warning level; it does not stop the server or the tests.
   - The fresh database's schema (`sqlite3 .schema`) is the same before and after, and the same as the owner's migrated
     copy. `__EFMigrationsHistory` records `ProductVersion` 11.0.1 for migrations applied by EF 11.
6. **The docs say .NET 11.** README and roadmap. The pull request refers to #152 and #151 with closing words if NU1903 is
   gone, else #151 without.
   - README lines 4 and 15 (with the download link for 11.0) and roadmap lines 5 and 16 say .NET 11. NU1903 is gone, so
     the pull request closes both.

What must stay the same: everything a player sees; the save format; content loading.

What players notice: nothing.

## Not this time

- Using C# 15 features (unions, closed hierarchies, extension indexers): separate jobs (parked).
- CI and containers (#107), including the VSTest artifacts directory and the NuGet locks directory the issue mentions.
- The `AddContainerPersistence` migration error (parked), unless EF 11 makes it stop the server.
- Updating packages that build cleanly on .NET 11 beyond those named in the Shape.

## What changed

- `global.json` pins SDK `11.0.100`, `rollForward: latestFeature`.
- `Directory.Build.props` at the root sets `TargetFramework` `net11.0` and `Nullable` `enable`. All eight projects lose
  both; `ImplicitUsings`, `OutputType` and the rest stay in each csproj.
- `.config/dotnet-tools.json` holds `dotnet-ef` 11.0.1. Run `dotnet tool restore` once after cloning.
- Packages:

  | Package | Project | From | To |
  |---|---|---|---|
  | `Microsoft.EntityFrameworkCore.Sqlite` | Data, Tests | 9.0.0 | 11.0.1 |
  | `Microsoft.EntityFrameworkCore.Design` | Data, Server | 9.0.0 | 11.0.1 |
  | `Microsoft.Extensions.DependencyInjection` | Server | 10.0.2 | 11.0.1 |
  | `Microsoft.Extensions.Hosting.Abstractions` | Server | 10.0.2 | removed |
  | `Microsoft.Extensions.Logging.Abstractions` | Application | 10.0.2 | removed |
  | `Microsoft.NET.Test.Sdk` | Tests | 17.14.1 | 18.13.0 |
  | `xunit.runner.visualstudio` | Tests | 3.1.4 | 4.0.2 |
  | `coverlet.collector` | Tests | 6.0.4 | 10.1.1 |
  | `dotnet-ef` (local tool) | repo | - | 11.0.1 |

  Unchanged, since they build without warnings on .NET 11: `xunit` 2.9.3, `TngTech.ArchUnitNET.xUnit` 0.13.5,
  `Microsoft.Extensions.Diagnostics.Testing` 10.2.0, `Serilog.Extensions.Logging` 10.0.0, `Serilog.Sinks.Console` 6.1.2,
  `Serilog.Sinks.File` 8.0.0, `BCrypt.Net-Next` 4.0.3, `MoonSharp` 2.0.0.
- The native SQLite library now comes from the `SQLite` 3.53.4 package (through `SQLitePCLRaw` 3.0.5) instead of
  `SQLitePCLRaw.lib.e_sqlite3` 2.1.10. Its Linux x64 and arm64 builds need glibc 2.34 or later; the old one needed 2.28.
  So a Linux host now needs glibc 2.34 (Debian 12, Ubuntu 22.04, RHEL 9 or later) to open the database. Found by the
  Codex review, from the libraries' ELF version needs; not run on Linux here.
- `Microsoft.Extensions.DependencyInjection` had to move with EF: EF Core Design 11.0.1 needs it at 11.0.1 or later, and
  keeping 10.0.2 is a package downgrade, which fails the build (NU1605).
- `Logging.Abstractions` in Application gave NU1510 on .NET 11, as `Hosting.Abstractions` did; both now come from the
  shared framework.
- EF Core is used in three projects, not two: Sqlite in Data and Tests, Design in Data and Server. All four references
  moved to 11.0.1.
- No code and no migration changed.
- README and roadmap say .NET 11.

## Different on purpose

- The tool manifest is in `.config/`, as the shape says. `dotnet new tool-manifest` on SDK 11 writes `dotnet-tools.json`
  at the root instead; the SDK finds it in either place.

## Left for later

- The glibc 2.34 minimum on Linux, from the new SQLite library, belongs in the deployment notes and the container base
  image when those are made (#107).
- `AddContainerPersistence` still logs that `PRAGMA foreign_keys = 0` cannot run in a transaction, now as a warning
  (parked).
- The nine test warnings (xUnit2029/2030, CS8602, CS8604) were there before and are left as they were.
- `xunit` itself is still v2 (2.9.3); moving to xunit v3 is a separate change.
- `Microsoft.Extensions.Diagnostics.Testing` (10.2.0) and the Serilog packages stay on their 10.x versions; they build
  and pass on .NET 11.
