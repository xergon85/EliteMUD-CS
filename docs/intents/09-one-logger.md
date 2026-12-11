# The server logs through one logger, to the console and to a file

## Why

> "kind of want the logger to be its own class ... writes both to the console on the server and in a file later, probably with
> some flashy library like serilog"

The server wrote about 100 lines straight to `Console.WriteLine`, in Server and in Application. They had no time and no
level, nothing was kept after the server stopped, and errors printed only `ex.Message`, so the stack trace was lost.
`SavedJson.Warn` took a `TextWriter` and said it was "the one place to swap for a real logger".

Legacy wrote its log with `log()` (utility.c:167): "time :: message" to stderr, which the `autorun` script kept as `syslog` and
rotated.

## Shape

Classes ask for `ILogger<T>` (Microsoft.Extensions.Logging), in Application and Server alike. Serilog sits behind it, set up in
one place in Server.

```csharp
class CharacterSaveQueue(ILogger<CharacterSaveQueue> log, …)
log.LogError(ex, "Saving character {CharacterId} failed", id);   // the exception itself, so the stack trace is kept

static class ServerLogging   // Serilog: console + log/elitemud-YYYYMMDD.log, one file per day, the last 14 kept
```

- Every `Console.WriteLine` in Server and Application goes to the logger with a level: errors with the exception, warnings,
  information, and the every-tick lines (`[Regen] Tick #…`, `[AutoSave] …`) as Debug.
- `SavedJson` and `CharacterMapper` take an `ILogger` in place of the `TextWriter`.
- The `log/` folder is gitignored.
- These stay on the console: the `--validate` report (it is the command's output, and its exit code counts the errors),
  `EliteMud.Cli` and the legacy importer (separate tools; what they print is what was asked for).

## Choices

- **What the game code depends on.** A: `ILogger<T>`, Serilog only in `ServerLogging`. B: our own `IGameLog` with a Serilog
  adapter. C: Serilog's static `Log` everywhere. The owner chose A. B would be one more thing to keep, and EF Core and the host
  can't log through it; C ties Application to Serilog and tests can't see what was logged. "Its own class" is `ServerLogging`,
  the one place the logger is set up.

## Scenarios

1. **Starting the server.** The startup lines ("Database initialized…", "Loaded 12 skill definitions…", "listening on 4000")
   show on the console with a time and a level, and the same lines are in `log/elitemud-<date>.log`.
   - Tests: `ServerLoggingTests.ALine_ShowsOnTheConsole_AndIsInTheDaysFile_WithTimeAndLevel`, and
     `LoggingRuleTests.TheServer_WritesToTheConsoleOnlyThroughTheLogger` for the startup lines going through the logger.
     Checked by hand too (below).
2. **A tick fails.** An exception in a combat round, mob AI or a save is logged as an Error with its stack trace, on the console
   and in the file. The game keeps running, as today.
   - Tests: `CombatTickTests.ATurnThatFails_IsLoggedAsAnError_AndTheRoundGoesOn`,
     `CharacterSaveQueueTests.ASaveThatFails_IsLoggedAsAnError_AndTheNextIsStillSaved`,
     `ServerLoggingTests.AnError_KeepsItsStackTrace`. Mob AI logs the same way, with no test of its own.
3. **A saved character can't be read.** A player with a broken `Aliases` field still logs in, loaded as none, as today. A Warning
   names the character and the field. `CharacterMapperPersistenceTests` still prove it, with a test logger in place of the
   `StringWriter`.
   - Tests: `CharacterMapperPersistenceTests.Load_AFieldThatCantBeRead_IsReported_AndLoadsAsNone` and the other `Load_` tests,
     with `FakeLogger` (Microsoft.Extensions.Diagnostics.Testing); every line they see must be a Warning.
4. **Quiet console.** On a normal run the every-tick lines (`[Regen] Tick #…`, `[AutoSave] Queueing…`) no longer show: they are
   Debug, and Debug is off by default.
   - Tests: `CombatTickTests.TheRegenerationTickLine_IsDebug`, `ServerLoggingTests.Debug_IsOff`
5. **Days and restarts.** A restart appends to the same day's file; a new day starts a new file; only the last 14 are kept.
   - Tests: `ServerLoggingTests.ARestart_AppendsToTheSameDaysFile`,
     `ServerLoggingTests.EachDayHasItsOwnFile_AndOnlyTheLast14AreKept` (twenty older day files are there before the server
     starts; afterwards today's and the 13 before it are left)
6. **Content errors.** A broken config (a bad formula) still stops the server with "Server not started: …", now logged as Fatal.
   `--validate` prints exactly what it does today, with the same exit code.
   - Checked by hand: a broken `elitemud.config.json` gives
     `[FTL] Server not started: elitemud.config.json: 'b' is an invalid start of a property name…` and exit code 1; the output
     of `--validate` is the same as on main, line for line, exit code 0.
7. **Nothing left behind.** No `Console.Write` remains in `EliteMud.Server` or `EliteMud.Application`, apart from the
   `--validate` report. A test guards this, as `CharacterRuleTests` guards the architecture rules.
   - Tests: `LoggingRuleTests.TheServer_WritesToTheConsoleOnlyThroughTheLogger`: no method in those namespaces but
     `ServerBootstrap.ValidateContent` calls `Console.Write`, `Console.WriteLine`, `Console.Out` or `Console.Error`.

What changes for someone running it: every console line has a time and a level, a `log/` folder survives restarts, and the
console is quieter.

## Not this time

- Legacy's `mudlog`: sending log lines to immortals in the game (the in-game `syslog` command). Parked.
- The `EliteMud.Cli` tool and the legacy importer's output.
- Log levels set from `elitemud.config.json`; the defaults are fixed in `ServerLogging` for now.
- The duplicate `[LOOT]` line (in `GetHandler` and `GetCommandHandler`): both move to the logger; the duplication goes to Left
  for later.

## What changed

- `ServerLogging` (Server) is the one place logging is set up: Serilog with a console sink and a rolling file sink,
  `log/elitemud-.log` by day, 14 files kept, Information and up. A line reads
  `2026-12-11 21:36:20.603 [INF] EliteMUD Telnet server listening on 7611.`, the same on the console and in the file.
  `Program` starts it before anything else and stops it (flushing the file) in a `finally`. The log folder is next to the
  database: the repository root when run with `dotnet run`.
- The service container gets `AddLogging()` with `ServerLogging`'s Serilog factory, so classes built by it ask for
  `ILogger<T>`: `CombatRound`, `CombatDamage` (for `IgnoreCorpse`), `PlayerProgression`, `AuthenticationHandler`,
  `GameTickService`, `CharacterSaveQueue`, `TelnetServer`, `TelnetSession`, `GetCommandHandler` (for itself and `GetHandler`).
  What is static or built before the container (`ContentLoader`, `ServerBootstrap`, `AdminPolicy.Load`, `Program`) takes its
  logger from `ServerLogging.Factory`.
- Every line got a level, and keeps its text (and its `[Tag]` prefix) as a message template with named properties. Errors
  pass the exception, so the stack trace is in the log: a failed combat turn, mob AI step, tick, save, regeneration or gain,
  a session that fails, a content file that can't be read. Debug: `[Regen] Tick #…`, `[AutoSave] …`, and
  `[SaveQueue] Skipping save…`. Warning: a character that can't be played or whose saved data can't be read, a corpse being
  damaged (a SYSERR in legacy), a save to retry, a missing or empty content file, a client disconnected for not reading,
  the shutdown timeout. The rest is Information.
- `CharacterMapper.ToPlayerState` takes an `ILogger` (required now, as there is no console to fall back to); `SavedJson` logs
  its warnings to it. `TelnetServer` passes its own.
- `ContentLoader.LoadSpells` takes an optional `ILogger`, so `SpellMetadataLoaderTests` can read its warnings with a
  `FakeLogger` instead of replacing the console.
- Packages: Microsoft.Extensions.Logging.Abstractions in Application; Serilog.Extensions.Logging, Serilog.Sinks.Console and
  Serilog.Sinks.File in Server (the 10.x line, as the other Microsoft.Extensions packages); Microsoft.Extensions.Diagnostics.Testing
  in the tests. No .NET host is needed.
- README and AGENTS.md say where the log is.

## Different on purpose

- `--validate` sets the logger up differently (`ServerLogging.StartForValidate`): the lines of loading the content go to the
  console as bare messages, without time, level or file, so the command prints exactly what it did. Without that, the zone
  loading lines among its report would have changed.
- "Server not started: …" is logged as Fatal with the message only, not the exception: it is a configuration error, and the
  message says what to fix. It goes to standard output now, as all log lines do; it used to go to standard error.
- EF Core logs through the same logger now. Its SQL statements (`Microsoft.EntityFrameworkCore.Database.Command`) are kept to
  Warning and up, or every query would be on the console; its migration lines ("Applying migration …", "No migrations were
  applied …") show.
- Some messages are worded a little differently where the exception now carries the detail, e.g.
  `[SaveQueue] Saving character 7 failed` with the exception below it, instead of `Error saving character 7: <message>`.
  Content files that can't be read keep the message in the line too, so `--validate` shows it.

## Left for later

- The `[LOOT]` line is written in two places, `GetHandler` and `GetCommandHandler`; both now go to the logger.
- Stopping the server ends in an unhandled `TaskCanceledException`: `Program` awaits the tick task, whose `Task.Delay` is
  cancelled. It is the same on main. A session's last error can then miss the log file, as the logger is closed while the
  session is still writing.
- A client still connected at shutdown logs `[Session N] Error` with an `OperationCanceledException` and its stack trace:
  cancelling the read is treated as a failure, as before (it printed `ERROR: OperationCanceledException` then).
- Mob AI failing has no test: `MobAiService` can't easily be made to throw.
