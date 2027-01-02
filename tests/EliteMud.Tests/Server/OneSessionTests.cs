using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session.Authentication;
using EliteMud.Application.World;
using EliteMud.Data;
using EliteMud.Data.Entities;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Skills;
using EliteMud.Tests.Spells;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Server;

/// <summary>
/// A character is in the game once (#109): a new login takes over the live character, and one who is online can't be
/// deleted. On the real server over sockets, with a database whose saves, loads and deletions a test can hold up.
/// </summary>
public sealed partial class OneSessionTests : IAsyncLifetime
{
    private const string Usurped = "This body has been usurped!";
    private const string MultipleLogin = "Multiple login detected -- disconnecting.";
    private const string OwnBody = "You take over your own body, already in use!";
    private const string WhiteAura = "surrounded by a white aura";
    private const string InTheGame = "Thor is in the game. Quit there first.";
    private const string EntryHall = "The Entry Hall";

    /// <summary>Ends the list of characters.</summary>
    private const string Menu = "Your choice:";

    private const string MainMenu = "The option is yours:";
    private const string LostLink = "Thor has lost his link.";
    private const string Reconnecting = "Reconnecting.";

    /// <summary>Only a failing test waits this long; a slow, busy machine needs the room.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("elitemud-one-session-");
    private readonly ConnectionRegistry _connections = new();
    private readonly GameStateGate _gate = new();
    private readonly CharacterLocks _locks = new();
    private readonly Storage _storage = new();
    private readonly FakeLogger<TelnetServer> _log = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly CancellationTokenSource _stopPulse = new();
    private readonly List<Window> _windows = [];
    private volatile bool _pulsePaused;

    /// <summary>Runs once, when the next connection or save gets its repository.</summary>
    private Action? _onNextScope;

    private IWorldState _world = null!;
    private TelnetServer _server = null!;
    private GameTickService _tick = null!;
    private Task _running = null!;
    private Task _pulsing = null!;
    private int _owner;
    private int _thor;

    public Task InitializeAsync()
    {
        var contentRoot = Directory.CreateDirectory(Path.Combine(_folder.FullName, "content")).FullName;
        foreach (var folder in new[] { "classes", "races", "progression" })
        {
            Directory.CreateSymbolicLink(
                Path.Combine(contentRoot, folder), Path.Combine(RealWorld.RepositoryRoot, "content", folder));
        }

        // Copies: the skill and spell readers don't follow links
        SkillTree.Shipped().WriteTo(contentRoot);
        SpellTree.Shipped().WriteTo(contentRoot);
        WriteSword(contentRoot);
        WriteRooms(contentRoot);

        (_server, _tick, var pulse) = ServerBootstrap.CreateServer(0, contentRoot, services =>
        {
            _world = (IWorldState)services.Last(service => service.ServiceType == typeof(IWorldState))
                .ImplementationInstance!;
            services
                .AddSingleton(_connections)
                .AddSingleton(_gate)
                .AddSingleton(_locks)
                .AddSingleton<ILogger<TelnetServer>>(_log)
                .AddSingleton(new AdminPolicy(["watcher"]))
                .AddSingleton<IPasswordService, PlainPasswords>()
                .AddSingleton<ICommandHandler, CrashingCommand>()
                .AddScoped<ICharacterRepository>(provider =>
                {
                    Interlocked.Exchange(ref _onNextScope, null)?.Invoke();
                    return new HeldUpCharacters(
                        new CharacterRepository(provider.GetRequiredService<EliteMudDbContext>()), _storage);
                });
        });

        using (var database = Database())
        {
            var owner = new Account { Username = "owner", PasswordHash = "secret" };
            var watcher = new Account { Username = "watcher", PasswordHash = "secret" };
            database.Accounts.AddRange(owner, watcher);
            database.SaveChanges();
            _owner = owner.AccountId;
            database.Characters.Add(NewCharacter(watcher.AccountId, "Freya"));
            database.SaveChanges();
        }

        _thor = Create("Thor");
        _running = _server.RunAsync(_shutdown.Token);
        _pulsing = Task.Run(() => PulseAsync(pulse));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _storage.ReleaseAll();
        _shutdown.Cancel();
        await _running;
        _stopPulse.Cancel();
        await _pulsing;
        _windows.ForEach(window => window.Dispose());
        _folder.Delete(recursive: true);
    }

    [Fact]
    public async Task ANewLogin_TakesOverTheLiveCharacter_AsHeIs()
    {
        var a = await EnterAsync("owner", "Thor");
        var freya = await EnterAsync("watcher", "Freya");
        var thor = await PlayerAsync("Thor");
        var mob = Rat();
        var affect = new Affect
        {
            Source = new AffectSource("spell", 1), Name = "Armor", DurationHours = 7, InvocationLevel = 10
        };
        await InGameAsync(() =>
        {
            // Another room than the one he was saved in
            _world.Population.Move(thor, 2);
            _world.Population.Move(_world.Population.Players.Single(player => player.Name == "Freya"), 2);
            _world.Population.Enter(mob, 2);
            thor.Fighting = mob;
            thor.Position = Position.Fighting;
            mob.Fighting = thor;
            thor.HitPoints = 7;
            thor.AddAffect(affect);
        });

        var b = await LogInAsync("owner", "Thor");
        Assert.False(a.Closed.IsCompleted); // looking at the menu disturbs nobody
        var loading = _storage.Loading.Hold();
        await b.SendAsync("1");
        await b.WaitForAsync(OwnBody);
        Assert.DoesNotContain(WhiteAura, await b.WaitForAsync("The Training Yard"));

        await a.Closed.WaitAsync(Timeout);
        Assert.False(loading.Reached.IsCompleted, "The takeover loaded the character");
        Assert.Contains(Usurped, a.Unread);
        Assert.Contains(MultipleLogin, a.Unread);
        Assert.DoesNotContain(MainMenu, a.Unread);

        await InGameAsync(() =>
        {
            Assert.Same(thor, Assert.Single(_world.Population.Players, player => player.Name == "Thor"));
            Assert.Same(thor, _connections.FindOnline(_thor));
            Assert.Equal(2, _connections.Count);
            Assert.Contains(thor, _world.Population.PlayersIn(2));
            Assert.Same(mob, thor.Fighting);
            Assert.Same(thor, mob.Fighting);
            Assert.Equal(Position.Fighting, thor.Position);
            Assert.Equal(7, thor.HitPoints);
            Assert.Same(affect, Assert.Single(thor.Affects));
        });

        await b.SendAsync("tell freya hello");
        var seen = await freya.WaitForAsync("Thor tells you 'hello");
        Assert.Single(Regex.Matches(seen, WhiteAura));
        Assert.DoesNotContain(LostLink, seen); // the old window has ended by now
    }

    [Fact]
    public async Task TheOldWindow_CantInterfere_HoweverOftenHeIsTakenOver()
    {
        var freya = await EnterAsync("watcher", "Freya");
        var current = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");

        for (var round = 1; round <= 2; round++)
        {
            await PausePulseAsync();
            await InGameAsync(() =>
            {
                var old = _connections.Find(thor)!;
                old.Typed("say from the old window");
                old.Typed("quit");
                old.Chain.Continue("say the rest of the old line");
            });

            var next = await EnterAsync("owner", "Thor", OwnBody);
            await current.Closed.WaitAsync(Timeout); // it leaves before it closes
            _pulsePaused = false;

            await next.SendAsync($"say round {round}");
            var heard = await freya.WaitForAsync($"Thor says, 'round {round}'");
            Assert.DoesNotContain("old window", heard);
            Assert.DoesNotContain("old line", heard);

            await freya.SendAsync($"tell thor psst {round}");
            await next.WaitForAsync($"tells you 'psst {round}");

            await InGameAsync(() =>
            {
                Assert.Same(thor, Assert.Single(_world.Population.Players, player => player.Name == "Thor"));
                thor.Purse.Hold(round * 100);
            });
            await InGameAsync(() => _tick.ProcessAutoSaveAsync(CancellationToken.None));
            await EventuallyAsync(() => Stored(_thor).Gold == round * 100);
            current = next;
        }
    }

    [Fact]
    public async Task SeveralWindowsAtTheSameMoment_LeaveOneThor_AndOneWindow()
    {
        var windows = new List<Window>();
        for (var i = 0; i < 6; i++)
        {
            windows.Add(await LogInAsync("owner", "Thor"));
        }

        await Task.WhenAll(windows.Select(window => window.SendAsync("1")));
        await EventuallyAsync(() => windows.Count(window => window.Closed.IsCompleted) == windows.Count - 1);

        var winner = Assert.Single(windows, window => !window.Closed.IsCompleted);
        Assert.All(windows.Where(window => window != winner), window => Assert.Contains(Usurped, window.Unread));
        await InGameAsync(() =>
        {
            Assert.Single(_world.Population.Players);
            Assert.Equal(1, _connections.Count);
        });
        await winner.SendAsync("say still here");
        await winner.WaitForAsync("You say, 'still here'");
    }

    [Fact]
    public async Task AnOnlineCharacter_CantBeDeleted_ButAnotherCan()
    {
        var loki = Create("Loki");
        var a = await EnterAsync("owner", "Thor");
        var b = await LogInAsync("owner");

        Assert.Contains(InTheGame, await DeleteAsync(b, "Thor"));
        await b.WaitForAsync(Menu);
        Assert.Null(Stored(_thor).DeletedAt);

        Assert.Contains("'Loki' deleted", await DeleteAsync(b, "Loki"));
        await b.WaitForAsync(Menu);
        Assert.NotNull(Stored(loki).DeletedAt);

        await QuitToMenuAsync(a);
        Assert.Contains("'Thor' deleted", await DeleteAsync(b, "Thor"));
        Assert.NotNull(Stored(_thor).DeletedAt);
    }

    [Fact]
    public async Task EnteringAndDeletingAtOnce_EndsInOneOfTheTwo()
    {
        for (var round = 0; round < 15; round++)
        {
            var enters = await LogInAsync("owner", "Thor");
            var deletes = await LogInAsync("owner");
            var number = await ChooseDeletionAsync(deletes, "Thor");

            await Task.WhenAll(enters.SendAsync("1"), deletes.SendAsync(number));
            var deletion = await deletes.WaitForAsync(Menu);

            if (deletion.Contains("'Thor' deleted"))
            {
                await enters.WaitForAsync("Character not found");
                await enters.Closed.WaitAsync(Timeout);
                Assert.NotNull(Stored(_thor).DeletedAt);
                await InGameAsync(() => Assert.Null(_connections.FindOnline(_thor)));
                _thor = Create("Thor");
            }
            else
            {
                Assert.Contains(InTheGame, deletion);
                await enters.WaitForAsync(EntryHall);
                Assert.Null(Stored(_thor).DeletedAt);
                await QuitToMenuAsync(enters);
                await enters.SendAsync("0");
                await enters.Closed.WaitAsync(Timeout);
            }

            await deletes.SendAsync("q");
            await deletes.Closed.WaitAsync(Timeout);
        }
    }

    [Fact]
    public async Task Entering_WaitsForADeletionThatHasBegun()
    {
        var enters = await LogInAsync("owner", "Thor");
        var deletes = await LogInAsync("owner");
        var number = await ChooseDeletionAsync(deletes, "Thor");
        var held = _storage.Deleting.Hold();

        await deletes.SendAsync(number);
        await held.Reached.WaitAsync(Timeout);
        await enters.SendAsync("1");
        await EventuallyAsync(() => _locks.Waiting(_thor) == 1);
        await InGameAsync(() => Assert.Null(_connections.FindOnline(_thor)));
        held.Release();

        await deletes.WaitForAsync("'Thor' deleted");
        await enters.WaitForAsync("Character not found");
        await enters.Closed.WaitAsync(Timeout);
        await InGameAsync(() => Assert.Empty(_world.Population.Players));
    }

    [Fact]
    public async Task Deleting_WaitsForSomeoneWhoIsLoading_AndIsRefused()
    {
        var enters = await LogInAsync("owner", "Thor");
        var deletes = await LogInAsync("owner");
        var number = await ChooseDeletionAsync(deletes, "Thor");
        var held = _storage.Loading.Hold();

        await enters.SendAsync("1");
        await held.Reached.WaitAsync(Timeout);
        await deletes.SendAsync(number);
        await EventuallyAsync(() => _locks.Waiting(_thor) == 1);
        Assert.Null(Stored(_thor).DeletedAt);
        held.Release();

        await enters.WaitForAsync(EntryHall);
        await deletes.WaitForAsync(InTheGame);
        Assert.Null(Stored(_thor).DeletedAt);
    }

    [Fact]
    public async Task StraightBackIn_WhileHeIsSaved_GetsTheSameLiveCharacter()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() => thor.Purse.Hold(500));
        var held = _storage.Saving.Hold();

        await a.SendAsync("quit");
        await held.Reached.WaitAsync(Timeout);
        await InGameAsync(() =>
        {
            Assert.Empty(_world.Population.Players);
            Assert.Empty(_world.Population.PlayersIn(1));
            Assert.Same(thor, _connections.FindOnline(_thor));
        });
        var other = await LogInAsync("owner");
        Assert.Contains(InTheGame, await DeleteAsync(other, "Thor"));
        Assert.Equal(0, Stored(_thor).Gold);

        // The save is still held up, and the new window doesn't wait for it
        var b = await EnterAsync("owner", "Thor", OwnBody);
        await InGameAsync(() =>
        {
            Assert.Same(thor, Assert.Single(_world.Population.PlayersIn(1)));
            Assert.Equal(500, thor.Purse.Coins);
        });

        // Nor does the old window, which leaves before it closes
        await a.Closed.WaitAsync(Timeout);
        Assert.Empty(_storage.Saved);
        Assert.DoesNotContain(Usurped, a.Unread);
        Assert.DoesNotContain(MainMenu, a.Unread);

        held.Release();
        await EventuallyAsync(() => _storage.Saved.Count == 1);
        await InGameAsync(() =>
        {
            Assert.Same(thor, Assert.Single(_world.Population.Players));
            Assert.Same(thor, _connections.FindOnline(_thor));
        });
        await b.SendAsync("say still here");
        await b.WaitForAsync("You say, 'still here'");
    }

    [Fact]
    public async Task WithoutANewLogin_HeIsOfflineOnceSaved_AndTheNextLoginLoadsWhatWasSaved()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() => thor.Purse.Hold(500));
        var held = _storage.Saving.Hold();

        await a.SendAsync("quit");
        await held.Reached.WaitAsync(Timeout);
        Assert.DoesNotContain(MainMenu, a.Unread);
        held.Release();
        await a.WaitForAsync(MainMenu);

        await InGameAsync(() => Assert.Null(_connections.FindOnline(_thor)));
        Assert.Equal(500, Stored(_thor).Gold);
        await EnterAsync("owner", "Thor");
        var loaded = await PlayerAsync("Thor");
        Assert.NotSame(thor, loaded);
        Assert.Equal(500, loaded.Purse.Coins);
    }

    [Fact]
    public async Task IfTheLeavingSaveFails_HeStaysOnlineOutOfTheWorld_UntilTheTickHasSavedHim()
    {
        var thor = await QuitWhileSavingFailsAsync();
        await InGameAsync(() =>
        {
            Assert.Empty(_world.Population.Players);
            Assert.Empty(_world.Population.PlayersIn(1));
            Assert.Null(_connections.Find(thor));
            Assert.Same(thor, _connections.FindOnline(_thor));
        });
        var other = await LogInAsync("owner");
        Assert.Contains(InTheGame, await DeleteAsync(other, "Thor"));
        Assert.Equal(0, Stored(_thor).Gold);

        _storage.SavingFails = false;
        await InGameAsync(_tick.ProcessLeaving);
        await EventuallyAsync(() => _connections.FindOnline(_thor) is null);
        Assert.Equal(500, Stored(_thor).Gold);

        await EnterAsync("owner", "Thor");
        Assert.NotSame(thor, await PlayerAsync("Thor"));
    }

    [Fact]
    public async Task BackWhileTheLeavingSaveFails_HeGetsTheLiveCharacter()
    {
        var thor = await QuitWhileSavingFailsAsync();

        var b = await EnterAsync("owner", "Thor", Reconnecting);
        await b.WaitForAsync(EntryHall);
        await InGameAsync(() =>
        {
            Assert.Same(thor, Assert.Single(_world.Population.Players));
            Assert.Same(thor, Assert.Single(_world.Population.PlayersIn(1)));
            Assert.Equal(500, thor.Purse.Coins);

            // Nobody is leaving any more, and he is saved as anyone in the game
            _storage.SavingFails = false;
            _tick.ProcessLeaving();
            _tick.ProcessRequestedSaves(CancellationToken.None);
        });
        await EventuallyAsync(() => Stored(_thor).Gold == 500);
        await InGameAsync(() => Assert.Same(thor, _connections.FindOnline(_thor)));
    }

    [Fact]
    public async Task ALeavingSaveThatWorksOnceHeIsBack_DoesntTakeHimOffline()
    {
        var thor = await QuitWhileSavingFailsAsync();
        _storage.SavingFails = false;
        var held = _storage.Saving.Hold();
        await InGameAsync(_tick.ProcessLeaving);
        await held.Reached.WaitAsync(Timeout);

        var b = await EnterAsync("owner", "Thor", Reconnecting);
        held.Release();
        await EventuallyAsync(() => _storage.Saved.Count == 1);
        await b.SendAsync("say still here");
        await b.WaitForAsync("You say, 'still here'");
        await InGameAsync(() =>
        {
            Assert.Same(thor, Assert.Single(_world.Population.Players));
            Assert.Same(thor, _connections.FindOnline(_thor));
        });
    }

    [Fact]
    public async Task BackWhileHeIsSaved_IfThatSaveThenFails_TheNextTickSavesHim()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() => thor.Purse.Hold(500));
        var held = _storage.Saving.Hold();
        await a.SendAsync("quit");
        await held.Reached.WaitAsync(Timeout);

        await EnterAsync("owner", "Thor", OwnBody);
        _storage.SavingFails = true;
        held.Release();
        await EventuallyAsync(() => _storage.FailedSaves == 1);
        Assert.Equal(0, Stored(_thor).Gold);

        _storage.SavingFails = false;
        await InGameAsync(() => _tick.ProcessRequestedSaves(CancellationToken.None));
        await EventuallyAsync(() => Stored(_thor).Gold == 500);
        await InGameAsync(() =>
        {
            Assert.Same(thor, Assert.Single(_world.Population.Players));
            Assert.Same(thor, _connections.FindOnline(_thor));
        });
    }

    /// <summary>Thor, with 500 gold, quits while no save works. His window shows the main menu. Returns him.</summary>
    private async Task<PlayerState> QuitWhileSavingFailsAsync() =>
        await QuitWhileSavingFailsAsync(await EnterAsync("owner", "Thor"));

    private async Task<PlayerState> QuitWhileSavingFailsAsync(Window window)
    {
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() => thor.Purse.Hold(500));
        _storage.SavingFails = true;
        await QuitToMenuAsync(window);
        return thor;
    }

    // ===== The idle count (docs/intents/45-idle-and-leaving.md). This world's room 1 stands in for Limbo =====

    [Fact]
    public async Task AnIdlePlayer_ComesBackByTyping_AndIsDisconnectedAndSavedInTheEnd()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() =>
        {
            _world.Population.Move(thor, 2);
            thor.Purse.Hold(500);
            PassIdleHours(9);
            Assert.Equal(1, thor.RoomId);
        });
        await a.WaitForAsync("You have been idle, and are pulled into a void.");
        await a.SendAsync("look");
        await a.WaitForAsync("The Training Yard");

        await InGameAsync(() =>
        {
            Assert.Equal(2, thor.RoomId);
            PassIdleHours(25);
            Assert.Empty(_world.Population.Players);
        });
        await a.Closed.WaitAsync(Timeout);
        Assert.DoesNotContain(MainMenu, a.Unread);
        await InGameAsync(() =>
        {
            Assert.Null(_connections.FindOnline(_thor));
            Assert.Equal(0, _connections.Count);
        });
        Assert.Equal((500, 1), (Stored(_thor).Gold, Stored(_thor).RoomId));
    }

    private void PassIdleHours(int hours)
    {
        for (var hour = 0; hour < hours; hour++)
        {
            _tick.ProcessIdle();
        }
    }

    /// <summary>
    /// Requests and snapshots count in the order they happen: what was asked for before a snapshot is covered by it, and
    /// what was asked for after it is always written, here the gold earned while an autosave was being stored.
    /// </summary>
    [Fact]
    public async Task ASaveAskedForAfterASnapshot_IsAlwaysWritten_AndOneFromBeforeItIsNot()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() => thor.Purse.Hold(100));
        var first = _storage.Saving.Hold();
        await InGameAsync(() => _tick.ProcessAutoSaveAsync(CancellationToken.None));
        await first.Reached.WaitAsync(Timeout); // the snapshot is taken

        // Both asked for before the next snapshot, which covers them
        var second = _storage.Saving.Hold();
        await InGameAsync(async () =>
        {
            await _tick.ProcessAutoSaveAsync(CancellationToken.None);
            await _tick.ProcessAutoSaveAsync(CancellationToken.None);
        });
        first.Release();
        await second.Reached.WaitAsync(Timeout);
        Assert.Equal(100, Stored(_thor).Gold);

        // Earned and asked for after that snapshot, before it is stored
        await InGameAsync(() => thor.Purse.Hold(150));
        await a.SendAsync("quit");
        await EventuallyAsync(() => !_world.Population.IsInGame(thor));
        second.Release();
        await a.WaitForAsync(MainMenu);

        Assert.Equal(150, Stored(_thor).Gold);
        Assert.Equal(3, _storage.Saved.Count); // two autosaves and the quit; the third autosave was covered
    }

    /// <summary>His last save is queued already; another could still run after he is offline.</summary>
    [Fact]
    public async Task ATickWhileHeIsSaved_DoesntSaveHimAgain()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        var held = _storage.Saving.Hold();
        await a.SendAsync("quit");
        await held.Reached.WaitAsync(Timeout);

        await InGameAsync(async () =>
        {
            thor.SaveRequested = true;
            _tick.ProcessRequestedSaves(CancellationToken.None);
            await _tick.ProcessAutoSaveAsync(CancellationToken.None);
        });
        held.Release();
        await a.WaitForAsync(MainMenu);

        // Saves run in order, so another of Thor's would come before Freya's
        var freya = await EnterAsync("watcher", "Freya");
        await QuitToMenuAsync(freya);
        Assert.Equal(2, _storage.Saved.Count);
        Assert.Single(_storage.Saved, id => id == _thor);
    }

    /// <summary>The shutdown comes while the server handles a connection it just accepted, not while it waits for one.</summary>
    [Fact]
    public async Task ShuttingDownRightAfterAConnectionArrives_StillWaitsForTheSave()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() => thor.Purse.Hold(500));
        var held = _storage.Saving.Hold();
        await a.SendAsync("quit");
        await held.Reached.WaitAsync(Timeout);

        // A connection gets its repository before the server goes back to accepting
        Interlocked.Exchange(ref _onNextScope, _shutdown.Cancel);
        var last = await Window.ConnectAsync(_server.Port);
        _windows.Add(last);
        await last.Closed.WaitAsync(Timeout);
        Assert.True(_shutdown.IsCancellationRequested);
        await Task.Delay(200); // time enough to stop, if the server didn't wait
        Assert.False(_running.IsCompleted);

        held.Release();
        await _running.WaitAsync(Timeout);
        Assert.Equal(500, Stored(_thor).Gold);
    }

    [Fact]
    public async Task ShuttingDownWhileHeIsSaved_DoesntHang()
    {
        var a = await EnterAsync("owner", "Thor");
        var held = _storage.Saving.Hold();
        await a.SendAsync("quit");
        await held.Reached.WaitAsync(Timeout);

        _shutdown.Cancel();
        await _running.WaitAsync(Timeout);

        held.Release();
        await a.Closed.WaitAsync(Timeout);
        Assert.DoesNotContain(MainMenu, a.Unread);
    }

    [Fact]
    public async Task TwoCharactersOfOneAccount_AreOnlineTogether_AndAShutdownSavesEachOnce()
    {
        var loki = Create("Loki");
        var a = await EnterAsync("owner", "Thor");
        var b = await EnterAsync("owner", "Loki");
        await InGameAsync(() => Assert.Equal(2, _world.Population.Players.Count));

        _shutdown.Cancel();
        await _running.WaitAsync(Timeout);

        Assert.Equal(new[] { _thor, loki }.Order(), _storage.Saved.Order());
        foreach (var window in new[] { a, b })
        {
            await window.WaitForAsync("SERVER SHUTTING DOWN");
            await window.WaitForAsync("Your character has been saved.");
        }
    }

    // ===== A lost connection (docs/intents/44-linkless.md) =====

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LosingTheConnectionInAFight_LeavesHimInIt_AndSavesHim(bool byACrash)
    {
        var freya = await EnterAsync("watcher", "Freya");
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        var mob = Rat();
        await InGameAsync(() =>
        {
            _world.Population.Enter(mob, 1);
            Fight(thor, mob);
            thor.Purse.Hold(500);
        });

        if (byACrash)
        {
            await a.SendAsync("crash");
        }
        else
        {
            a.LoseConnection();
        }

        await freya.WaitForAsync(LostLink);
        await a.Closed.WaitAsync(Timeout);
        Assert.DoesNotContain(MainMenu, a.Unread);
        await InGameAsync(() =>
        {
            Assert.Null(_connections.Find(thor));
            Assert.Same(thor, _connections.FindOnline(_thor));
            Assert.Contains(thor, _world.Population.PlayersIn(1));
            Assert.Same(mob, thor.Fighting);
            Assert.Same(thor, mob.Fighting);
        });
        await EventuallyAsync(() => Stored(_thor).Gold == 500);
    }

    /// <summary>Also while the save from losing the link is still held up: nobody waits for it.</summary>
    [Fact]
    public async Task ANewLogin_ReconnectsTheLinklessCharacter_AsHeIs()
    {
        var freya = await EnterAsync("watcher", "Freya");
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        var mob = Rat();
        await PausePulseAsync();
        await InGameAsync(() =>
        {
            _world.Population.Enter(mob, 1);
            Fight(thor, mob);
            thor.HitPoints = 100;

            // Typed and not run yet
            var old = _connections.Find(thor)!;
            old.Typed("say from the old window");
            old.Typed("quit");
            old.Chain.Continue("say the rest of the old line");
        });
        var held = _storage.Saving.Hold();

        a.LoseConnection();
        await freya.WaitForAsync(LostLink);
        await a.Closed.WaitAsync(Timeout);
        await held.Reached.WaitAsync(Timeout); // past its own loading
        await InGameAsync(() => { thor.HitPoints -= 25; });
        _pulsePaused = false;

        var b = await LogInAsync("owner", "Thor");
        var loading = _storage.Loading.Hold();
        await b.SendAsync("1");
        var read = await b.WaitForAsync(EntryHall);
        Assert.Contains(Reconnecting, read);
        Assert.DoesNotContain(OwnBody, read);
        Assert.False(loading.Reached.IsCompleted, "Reconnecting loaded the character");
        Assert.Empty(_storage.Saved);
        held.Release();

        await InGameAsync(() =>
        {
            Assert.Same(thor, Assert.Single(_world.Population.Players, player => player.Name == "Thor"));
            Assert.Same(thor, _connections.Find(thor)!.Player);
            Assert.Equal(75, thor.HitPoints);
            Assert.Equal(1, thor.RoomId);
            Assert.Same(mob, thor.Fighting);
            Assert.Same(thor, mob.Fighting);
        });

        await b.SendAsync("quit");
        await b.WaitForAsync("No way!  You're fighting for your life!");
        await b.SendAsync("say back again");
        var seen = await freya.WaitForAsync("Thor says, 'back again'");
        Assert.Contains("Thor has reconnected.", seen);
        Assert.DoesNotContain(WhiteAura, seen);
        Assert.DoesNotContain("old window", seen);
        Assert.DoesNotContain("old line", seen);
    }

    [Fact]
    public async Task AfterReconnecting_HeCanQuit_OrLoseTheLinkAgain()
    {
        var freya = await EnterAsync("watcher", "Freya");
        for (var round = 0; round < 2; round++)
        {
            var window = await EnterAsync("owner", "Thor", round == 0 ? EntryHall : Reconnecting);
            window.LoseConnection();
            await freya.WaitForAsync(LostLink);
        }

        var last = await EnterAsync("owner", "Thor", Reconnecting);
        await QuitToMenuAsync(last);

        await InGameAsync(() =>
        {
            Assert.Null(_connections.FindOnline(_thor));
            Assert.Equal("Freya", Assert.Single(_world.Population.Players).Name);
        });
    }

    [Fact]
    public async Task ALinklessCharacter_CantBeDeleted()
    {
        await LoseThorsLinkAsync();

        var b = await LogInAsync("owner");
        Assert.Contains(InTheGame, await DeleteAsync(b, "Thor"));
        Assert.Null(Stored(_thor).DeletedAt);
    }

    [Fact]
    public async Task DroppingBeforeEnteringTheGame_LeavesNothingBehind()
    {
        var a = await LogInAsync("owner", "Thor");

        a.LoseConnection();
        await a.Closed.WaitAsync(Timeout);

        await InGameAsync(() =>
        {
            Assert.Empty(_world.Population.Players);
            Assert.Null(_connections.FindOnline(_thor));
        });
    }

    [Fact]
    public async Task IfTheSaveFailsWhenTheLinkIsLost_TheTickTriesAgain()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() => thor.Purse.Hold(500));
        _storage.SavingFails = true;

        a.LoseConnection();
        await EventuallyAsync(() => thor.SaveRequested);
        Assert.Equal(0, Stored(_thor).Gold);

        _storage.SavingFails = false;
        await InGameAsync(() => _tick.ProcessRequestedSaves(CancellationToken.None));
        await EventuallyAsync(() => Stored(_thor).Gold == 500);
        await InGameAsync(() => Assert.Contains(thor, _world.Population.Players));
    }

    [Fact]
    public async Task AShutdown_AlsoSavesTheLinkless()
    {
        var freya = await EnterAsync("watcher", "Freya");
        var thor = await LoseThorsLinkAsync();
        await InGameAsync(() =>
        {
            // In Limbo at that moment, from the yard
            _world.Population.Move(thor, 2);
            PassIdleHours(9);
            thor.Purse.Hold(500);
        });

        _shutdown.Cancel();
        await _running.WaitAsync(Timeout);

        Assert.Equal((500, 1), (Stored(_thor).Gold, Stored(_thor).RoomId));
        await freya.WaitForAsync("SERVER SHUTTING DOWN");
        await freya.WaitForAsync("Your character has been saved.");
        await InGameAsync(() =>
        {
            Assert.Null(_connections.FindOnline(_thor));
            Assert.Equal(0, _connections.Count);
            Assert.Empty(_world.Population.Players);
        });
    }

    /// <summary>Within the 5 seconds a save that failed is tried again, also of one who had left before.</summary>
    [Fact]
    public async Task AShutdown_TriesAFailedSaveAgain()
    {
        var thor = await QuitWhileSavingFailsAsync();
        var freya = await EnterAsync("watcher", "Freya");

        _shutdown.Cancel();
        await freya.WaitForAsync("SERVER SHUTTING DOWN");
        _storage.SavingFails = false;
        await _running.WaitAsync(Timeout);

        await freya.WaitForAsync("Your character has been saved.");
        Assert.Equal(500, Stored(_thor).Gold);
        await InGameAsync(() => Assert.Null(_connections.FindOnline(thor.Id)));
    }

    [Fact]
    public async Task AShutdown_DoesntWaitForeverForTheSaveOfALinklessCharacter()
    {
        await LoseThorsLinkAsync();
        var held = _storage.Saving.Hold();

        _shutdown.Cancel();
        await held.Reached.WaitAsync(Timeout);
        await _running.WaitAsync(Timeout);

        held.Release();
        await EventuallyAsync(() => _storage.Saved.Count(id => id == _thor) == 2);
    }

    /// <summary>Thor enters, loses his link and is saved. Returns him.</summary>
    private async Task<PlayerState> LoseThorsLinkAsync()
    {
        var window = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        window.LoseConnection();
        await EventuallyAsync(() => _storage.Saved.Contains(_thor));
        return thor;
    }

    private static void Fight(PlayerState player, MobInstance mob)
    {
        (player.Fighting, player.Position) = (mob, Position.Fighting);
        (mob.Fighting, mob.Position) = (player, Position.Fighting);
    }

    /// <summary>
    /// The game's own tick loop saves what skillset set while he plays on (docs/intents/40-skillset.md). Only
    /// ProcessRequestedSaves clears SaveRequested, so neither an autosave nor a quit can stand in for it here.
    /// </summary>
    [Fact]
    public async Task ASkillsetGrant_IsSavedByTheRunningTick_WhileHePlays_AndIsThereAfterReconnecting()
    {
        var freya = await EnterAsync("watcher", "Freya");
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        using var stopTick = new CancellationTokenSource();
        var ticking = Task.Run(() => _tick.RunAsync(stopTick.Token));
        try
        {
            await freya.SendAsync("skillset thor track 70");
            await freya.WaitForAsync("You set Thor's track to 70%");
            await freya.SendAsync("skillset thor \"magic missile\" 60");
            await freya.WaitForAsync("You set Thor's magic missile to 60%");

            await EventuallyAsync(() => !thor.SaveRequested && Stored(_thor).AbilityRows() is var rows
                && rows.Contains("skill 333 70%") && rows.Contains("spell 32 60%"));
            Assert.False(a.Closed.IsCompleted);
            await InGameAsync(() => Assert.Same(thor, _connections.FindOnline(_thor)));
            Assert.Same(thor, await PlayerAsync("Thor"));

            await QuitToMenuAsync(a);
            await EnterAsync("owner", "Thor");
            var back = await PlayerAsync("Thor");
            Assert.NotSame(thor, back);
            Assert.Equal(70, back.GetProficiency(new SkillId(333)));
            Assert.Equal(60, back.GetProficiency(new SpellId(32)));
        }
        finally
        {
            stopTick.Cancel();
            try
            {
                await ticking;
            }
            catch (OperationCanceledException)
            {
                // Stopped while it waited for the next tick
            }
        }
    }

    /// <summary>
    /// A mob with MEMORY goes by the saved character, over real logins (docs/intents/43-character-id.md): not Freya,
    /// whose connection has the number that is Thor's ID, but Thor, whose connection is a new one.
    /// </summary>
    [Fact]
    public async Task AMobHeHurt_LeavesFreyaAlone_AndAttacksHimAfterANewLogin()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        var mob = Rat(MobFlags.Memory | MobFlags.Sentinel);
        await InGameAsync(() => _world.Population.Enter(mob, 1));
        await a.SendAsync("kill rat");
        await EventuallyAsync(() => mob.Memory.Count > 0);
        await InGameAsync(() =>
        {
            // The fight is over, so he may quit
            (thor.Fighting, thor.Position, thor.WaitState) = (null, Position.Standing, 0);
            (mob.Fighting, mob.Position) = (null, Position.Standing);
        });
        await QuitToMenuAsync(a);

        await EnterAsync("watcher", "Freya");
        await InGameAsync(async () =>
        {
            var freya = _world.Population.Players.Single();
            Assert.Equal(_thor, _connections.Find(freya)!.Id);
            await _tick.ProcessMobAiAsync(CancellationToken.None);
            Assert.Null(mob.Fighting);
        });

        await EnterAsync("owner", "Thor");
        var back = await PlayerAsync("Thor");
        Assert.NotSame(thor, back);
        await InGameAsync(async () =>
        {
            Assert.NotEqual(back.Id, _connections.Find(back)!.Id);
            await _tick.ProcessMobAiAsync(CancellationToken.None);
            Assert.Same(back, mob.Fighting);
        });
    }

    /// <summary>Logs in and enters the game with that character, up to that text.</summary>
    private async Task<Window> EnterAsync(string account, string character, string upTo = EntryHall)
    {
        var window = await LogInAsync(account, character);
        await window.SendAsync("1");
        await window.WaitForAsync(upTo);
        return window;
    }

    /// <summary>Logs in and picks that character, up to the main menu.</summary>
    private async Task<Window> LogInAsync(string account, string character)
    {
        var window = await LogInAsync(account);
        await PickAsync(window, Number(window.CharacterMenu, character));
        return window;
    }

    /// <summary>Picks a character from the list by its number, up to the main menu.</summary>
    private static async Task PickAsync(Window window, string number)
    {
        await window.SendAsync(number);
        await window.WaitForAsync("PRESS RETURN");
        await window.SendAsync("");
        await window.WaitForAsync(MainMenu);
    }

    /// <summary>Quits the game, up to the main menu. Returns what was shown until then.</summary>
    private static async Task<string> QuitToMenuAsync(Window window)
    {
        await window.SendAsync("quit");
        var goodbye = await window.WaitForAsync("Goodbye!");
        return goodbye + await window.WaitForAsync(MainMenu);
    }

    /// <summary>Logs in to that account, up to its characters.</summary>
    private async Task<Window> LogInAsync(string account)
    {
        var window = await Window.ConnectAsync(_server.Port);
        _windows.Add(window);
        await window.WaitForAsync("Account name:");
        await window.SendAsync(account);
        await window.WaitForAsync("Password:");
        await window.SendAsync("secret");
        window.CharacterMenu = await window.WaitForAsync(Menu);
        return window;
    }

    /// <summary>Asks to delete that character. Returns the answer, up to the menu that follows it.</summary>
    private static async Task<string> DeleteAsync(Window window, string character)
    {
        await window.SendAsync(await ChooseDeletionAsync(window, character));
        return await window.WaitForAsync("Your Characters");
    }

    /// <summary>Up to the question whom to delete. Returns the character's number.</summary>
    private static async Task<string> ChooseDeletionAsync(Window window, string character)
    {
        // An invalid choice shows this window's list again, numbered as the deletion will read it
        await window.SendAsync("?");
        await window.WaitForAsync("Invalid option");
        var number = Number(await window.WaitForAsync(Menu), character);
        await window.SendAsync("d");
        await window.WaitForAsync("character to delete:");
        return number;
    }

    private static string Number(string menu, string character)
    {
        var entry = Regex.Match(menu, $@"\[(\d+)\] {character} ");
        Assert.True(entry.Success, $"No {character} in: {menu}");
        return entry.Groups[1].Value;
    }

    private async Task<PlayerState> PlayerAsync(string name)
    {
        using (await _gate.EnterAsync(CancellationToken.None))
        {
            return _world.Population.Players.Single(player => player.Name == name);
        }
    }

    /// <summary>Looks at the game, or changes it, as everything does: under the gate.</summary>
    private async Task InGameAsync(Action action)
    {
        using (await _gate.EnterAsync(CancellationToken.None))
        {
            action();
        }
    }

    private async Task InGameAsync(Func<Task> action)
    {
        using (await _gate.EnterAsync(CancellationToken.None))
        {
            await action();
        }
    }

    private Task PausePulseAsync() => InGameAsync(() => { _pulsePaused = true; });

    private async Task PulseAsync(InputPulse pulse)
    {
        while (!_stopPulse.IsCancellationRequested)
        {
            using (await _gate.EnterAsync(CancellationToken.None))
            {
                if (!_pulsePaused)
                {
                    await pulse.PulseAsync(CancellationToken.None);
                }
            }

            await Task.Delay(10);
        }
    }

    private static async Task EventuallyAsync(Func<bool> condition)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(waited.Elapsed < Timeout, "It didn't happen in time");
            await Task.Delay(10);
        }
    }

    private EliteMudDbContext Database() => new(new DbContextOptionsBuilder<EliteMudDbContext>()
        .UseSqlite($"Data Source={Path.Combine(_folder.FullName, "elitemud.db")}").Options);

    private Character Stored(int id)
    {
        using var database = Database();
        return database.Characters.AsNoTracking().Include(character => character.Abilities)
            .Single(character => character.CharacterId == id);
    }

    /// <summary>A new character of the owner's.</summary>
    private int Create(string name)
    {
        using var database = Database();
        var character = NewCharacter(_owner, name);
        database.Characters.Add(character);
        database.SaveChanges();
        return character.CharacterId;
    }

    private static Character NewCharacter(int accountId, string name) => new()
    {
        AccountId = accountId, Name = name, Sex = "Male", Race = "human", CharacterClass = "ranger",
        HitPoints = 20, MaxHitPoints = 20, Movement = 100, MaxMovement = 100, RoomId = 1
    };

    private static MobInstance Rat(MobFlags flags = MobFlags.None) => new(1, new MobDefinition(
        100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
        new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
        new List<string>(), 10, 100, 0, new List<MobAttack>(), null) with { ParsedFlags = flags });

    /// <summary>A telnet window. What the server sends is read as it comes, until the server closes it.</summary>
    private sealed class Window : IDisposable
    {
        private readonly TcpClient _client = new();
        private readonly StringBuilder _received = new();

        /// <summary>Done when the server has closed the connection.</summary>
        public Task Closed { get; private set; } = Task.CompletedTask;

        public string CharacterMenu { get; set; } = "";

        /// <summary>What came since the last text waited for.</summary>
        public string Unread
        {
            get
            {
                lock (_received)
                {
                    return _received.ToString();
                }
            }
        }

        public static async Task<Window> ConnectAsync(int port)
        {
            var window = new Window();
            await window._client.ConnectAsync(IPAddress.Loopback, port);
            window.Closed = Task.Run(window.ReadAsync);
            return window;
        }

        public async Task SendAsync(string line) =>
            await _client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(line + "\r\n"));

        /// <summary>The server reads the end of the connection; what it still sends arrives.</summary>
        public void LoseConnection() => _client.Client.Shutdown(SocketShutdown.Send);

        /// <summary>Everything unread up to and including that text, once it has come.</summary>
        public async Task<string> WaitForAsync(string text)
        {
            var waited = Stopwatch.StartNew();
            while (true)
            {
                var closed = Closed.IsCompleted;
                lock (_received)
                {
                    var all = _received.ToString();
                    var at = all.IndexOf(text, StringComparison.Ordinal);
                    if (at >= 0)
                    {
                        _received.Remove(0, at + text.Length);
                        return all[..(at + text.Length)];
                    }

                    Assert.False(closed, $"Disconnected before '{text}'. Received: {all}");
                    Assert.True(waited.Elapsed < Timeout, $"No '{text}' in time. Received: {all}");
                }

                await Task.Delay(5);
            }
        }

        private async Task ReadAsync()
        {
            var buffer = new byte[4096];
            try
            {
                // Once: after LoseConnection .NET refuses GetStream, though the server can still send until it closes
                var stream = _client.GetStream();
                while (await stream.ReadAsync(buffer) is var read and > 0)
                {
                    lock (_received)
                    {
                        _received.Append(Encoding.Latin1.GetString(buffer, 0, read));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
            {
                // Reset, or the test is over
            }
        }

        public void Dispose() => _client.Dispose();
    }

    /// <summary>What a test holds up or lets fail in the database.</summary>
    private sealed class Storage
    {
        private readonly ConcurrentQueue<int> _saved = new();
        private volatile bool _savingFails;
        private int _failedSaves;

        public HoldPoint Saving { get; } = new();

        public HoldPoint Loading { get; } = new();

        public HoldPoint Deleting { get; } = new();

        public bool SavingFails
        {
            get => _savingFails;
            set => _savingFails = value;
        }

        /// <summary>The id of every character saved, once for each save.</summary>
        public IReadOnlyList<int> Saved => _saved.ToList();

        public void HasSaved(int characterId) => _saved.Enqueue(characterId);

        public int FailedSaves => Volatile.Read(ref _failedSaves);

        public void HasFailed() => Interlocked.Increment(ref _failedSaves);

        public void ReleaseAll()
        {
            Saving.Release();
            Loading.Release();
            Deleting.Release();
        }
    }

    private sealed class HoldPoint
    {
        private volatile Held? _held;

        /// <summary>From now on, whoever gets here waits until it is released.</summary>
        public Held Hold() => _held = new Held();

        public void Release() => _held?.Release();

        public Task PassAsync() => _held?.PassAsync() ?? Task.CompletedTask;
    }

    private sealed class Held
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task;

        public void Release() => _released.TrySetResult();

        public Task PassAsync()
        {
            _reached.TrySetResult();
            return _released.Task;
        }
    }

    private sealed class HeldUpCharacters(ICharacterRepository characters, Storage storage) : ICharacterRepository
    {
        public async Task<Character?> GetByIdAsync(int characterId, CancellationToken cancellationToken = default)
        {
            await storage.Loading.PassAsync();
            return await characters.GetByIdAsync(characterId, cancellationToken);
        }

        public Task<Character?> GetByNameAsync(string name, CancellationToken cancellationToken = default) =>
            characters.GetByNameAsync(name, cancellationToken);

        public Task<IReadOnlyList<Character>> GetByAccountIdAsync(
            int accountId, CancellationToken cancellationToken = default) =>
            characters.GetByAccountIdAsync(accountId, cancellationToken);

        public Task<bool> IsNameFreeAsync(string name, int accountId, CancellationToken cancellationToken = default) =>
            characters.IsNameFreeAsync(name, accountId, cancellationToken);

        public Task<CharacterCreation> CreateAsync(Character character, CancellationToken cancellationToken = default) =>
            characters.CreateAsync(character, cancellationToken);

        public async Task UpdateAsync(Character character, CancellationToken cancellationToken = default)
        {
            await storage.Saving.PassAsync();
            if (storage.SavingFails)
            {
                storage.HasFailed();
                throw new IOException("The disk is full");
            }

            await characters.UpdateAsync(character, cancellationToken);
            storage.HasSaved(character.CharacterId);
        }

        public async Task DeleteAsync(int characterId, CancellationToken cancellationToken = default)
        {
            await storage.Deleting.PassAsync();
            await characters.DeleteAsync(characterId, cancellationToken);
        }

        public Task<int> GetCharacterCountByAccountIdAsync(int accountId, CancellationToken cancellationToken = default) =>
            characters.GetCharacterCountByAccountIdAsync(accountId, cancellationToken);
    }

    /// <summary>A command with a fault of our own.</summary>
    [Command("crash")]
    private sealed class CrashingCommand : ICommandHandler
    {
        public ValueTask<CommandOutcome> HandleAsync(
            CommandRequest command, ConnectionContext context, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("A fault in a command");
    }

    private sealed class PlainPasswords : IPasswordService
    {
        public string HashPassword(string password) => password;

        public bool VerifyPassword(string password, string passwordHash) => password == passwordHash;
    }
}
