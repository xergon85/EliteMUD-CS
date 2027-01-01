using System.Text.RegularExpressions;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Server;

/// <summary>Quitting leads back to the main menu, in the same window (docs/intents/48-back-to-the-main-menu.md).</summary>
public sealed partial class OneSessionTests
{
    private const int Sword = 51;

    /// <summary>The one item of this world.</summary>
    private static void WriteSword(string contentRoot)
    {
        var folder = Directory.CreateDirectory(Path.Combine(contentRoot, "objects")).FullName;
        File.WriteAllText(Path.Combine(folder, "objects.json"), $$"""
            { "objects": [ {
                "id": {{Sword}}, "name": "sword", "shortDescription": "a sword",
                "longDescription": "A sword is here.", "type": "Other", "wearSlots": [ "Take" ]
            } ] }
            """);
    }

    [Fact]
    public async Task Quitting_ShowsTheMainMenu_AndOneLeadsBackToTheSameRoom()
    {
        var freya = await EnterAsync("watcher", "Freya");
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() => _world.Population.Move(thor, 2));

        await QuitToMenuAsync(a);
        await InGameAsync(() =>
        {
            Assert.Equal("Freya", Assert.Single(_world.Population.Players).Name);
            Assert.Null(_connections.FindOnline(_thor));
            Assert.Equal(1, _connections.Count);
        });

        await a.SendAsync("1");
        await a.WaitForAsync("The Training Yard");
        Assert.Equal(2, (await PlayerAsync("Thor")).RoomId);
        await a.SendAsync("tell freya back again");
        await freya.WaitForAsync("Thor tells you 'back again");
        Assert.False(freya.Closed.IsCompleted);
    }

    [Fact]
    public async Task EachTimeFromTheMenu_HeHasWhatWasSavedLast()
    {
        using (var database = Database())
        {
            var saved = database.Characters.Single(character => character.CharacterId == _thor);
            saved.Gold = 100;
            saved.InventoryJson = $$"""[{"ObjectDefinitionId":{{Sword}}}]""";
            database.SaveChanges();
        }

        var a = await EnterAsync("owner", "Thor");
        var first = await PlayerAsync("Thor");
        Assert.Equal(100, first.Purse.Coins);
        Assert.Single(first.Inventory);
        await a.SendAsync("drop sword");
        await a.WaitForAsync("drop a sword");

        var before = first;
        foreach (var gold in new[] { 150, 200 })
        {
            await InGameAsync(() => before.Purse.Add(50));
            await QuitToMenuAsync(a);
            await a.SendAsync("1");
            await a.WaitForAsync(EntryHall);

            var now = await PlayerAsync("Thor");
            Assert.NotSame(before, now);
            Assert.Equal(gold, now.Purse.Coins);
            Assert.Empty(now.Inventory);
            await InGameAsync(() => Assert.Equal(Sword, Assert.Single(_world.GetObjectsInRoom(1)).Definition.Id));
            before = now;
        }
    }

    [Fact]
    public async Task ChoosingAnotherCharacter_ReadsTheListAnew_AndPlaysThemInTheSameWindow()
    {
        Create("Freja");
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() => thor.Level = 2);
        await QuitToMenuAsync(a);

        var list = await ListCharactersAsync(a);
        Assert.Contains("Thor (Level 2 ", list);
        await PickAsync(a, Number(list, "Freja"));
        await a.SendAsync("1");
        await a.WaitForAsync(EntryHall);

        await InGameAsync(() =>
        {
            Assert.Equal("Freja", Assert.Single(_world.Population.Players).Name);
            Assert.Null(_connections.FindOnline(_thor));
        });
    }

    [Fact]
    public async Task FromTheList_OneCanBeDeleted_AndAnotherCreatedAndPlayed()
    {
        var a = await EnterAsync("owner", "Thor");
        await QuitToMenuAsync(a);
        await ListCharactersAsync(a);

        Assert.Contains("'Thor' deleted", await DeleteAsync(a, "Thor"));
        await a.WaitForAsync(Menu);
        Assert.NotNull(Stored(_thor).DeletedAt);

        foreach (var (line, reply) in new[]
                 {
                     ("n", "Character name:"), ("Loki", "correct?"), ("y", "your sex?"), ("m", "Race:"), ("a", "Class:")
                 })
        {
            await a.SendAsync(line);
            await a.WaitForAsync(reply);
        }

        await PickAsync(a, "l"); // the last question, the class, is followed by the same as a choice from the list
        await a.SendAsync("1");
        await a.WaitForAsync(EntryHall);
        await InGameAsync(() => Assert.Equal("Loki", Assert.Single(_world.Population.Players).Name));
    }

    [Fact]
    public async Task TheRestOfTheMenu_AnswersAndComesBack_AndZeroDisconnects()
    {
        var a = await EnterAsync("owner", "Thor");
        await QuitToMenuAsync(a);

        await a.SendAsync("3");
        var story = await a.WaitForAsync("*** PRESS RETURN:");
        Assert.Contains("\tKill everything you see and report bugs", story);
        Assert.DoesNotContain(MainMenu, story);
        await a.SendAsync("");
        await a.WaitForAsync(MainMenu);

        foreach (var (choice, answer) in new[]
                 {
                     ("2", "That isn't ready yet."), ("p", "That isn't ready yet."), ("4", "That's not a menu choice!"),
                     ("5", "That's not a menu choice!"), ("x", "That's not a menu choice!")
                 })
        {
            await a.SendAsync(choice);
            Assert.Contains(answer, await a.WaitForAsync(MainMenu));
        }

        await a.SendAsync("0");
        await a.WaitForAsync("Farewell");
        await a.Closed.WaitAsync(Timeout);
        Assert.DoesNotContain(MainMenu, a.Unread);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterAQuitThatCouldntBeSaved_OneGivesTheLiveThor_UnlessTheTickHasSavedHim(bool savedByTheTick)
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await QuitWhileSavingFailsAsync(a);
        await InGameAsync(() =>
        {
            Assert.Empty(_world.Population.Players);
            Assert.Same(thor, _connections.FindOnline(_thor));
        });

        if (savedByTheTick)
        {
            _storage.SavingFails = false;
            await InGameAsync(_tick.ProcessLeaving);
            await EventuallyAsync(() => _connections.FindOnline(_thor) is null);
        }

        await a.SendAsync("1");
        var seen = await a.WaitForAsync(EntryHall);
        Assert.Equal(!savedByTheTick, seen.Contains(Reconnecting));
        var back = await PlayerAsync("Thor");
        Assert.Equal(!savedByTheTick, ReferenceEquals(thor, back));
        Assert.Equal(500, back.Purse.Coins);
        _storage.SavingFails = false; // so that the shutdown after the test needn't try again
    }

    [Fact]
    public async Task AShutdown_ClosesEveryWindow_AlsoOneInTheMenu_WithoutAnError()
    {
        var inTheMenu = await EnterAsync("owner", "Thor");
        await QuitToMenuAsync(inTheMenu);
        var inTheGame = await EnterAsync("watcher", "Freya");
        var loggingIn = await LogInAsync("owner");

        _shutdown.Cancel();
        await _running.WaitAsync(Timeout);

        foreach (var window in new[] { inTheMenu, inTheGame, loggingIn })
        {
            await window.Closed.WaitAsync(Timeout);
            Assert.DoesNotContain(MainMenu, window.Unread);
        }

        // Nor the warning that it ran out of its 5 seconds
        Assert.DoesNotContain(_log.Collector.GetSnapshot(), entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task LosingTheLinkInTheMenu_EndsTheConnection_AndThorHasLeftAlready()
    {
        var freya = await EnterAsync("watcher", "Freya");
        var a = await EnterAsync("owner", "Thor");
        await QuitToMenuAsync(a);

        a.LoseConnection();
        await a.Closed.WaitAsync(Timeout);

        await InGameAsync(() =>
        {
            Assert.Null(_connections.FindOnline(_thor));
            Assert.Equal("Freya", Assert.Single(_world.Population.Players).Name);
        });
        Assert.Single(_storage.Saved);
        await freya.SendAsync("say hello");
        Assert.DoesNotContain(LostLink, await freya.WaitForAsync("You say, 'hello'"));
    }

    /// <summary>
    /// Everything sent at once: what comes after a quit is for the menu, also while the save is held up and pulses go
    /// by, and what comes after the choice is for the game. No line is lost or read twice.
    /// </summary>
    [Fact]
    public async Task LinesTypedAfterAQuit_GoToTheMenu_AndThenToTheGame()
    {
        var freya = await EnterAsync("watcher", "Freya");
        var a = await EnterAsync("owner", "Thor");
        var held = _storage.Saving.Hold();

        await a.SendAsync("quit\r\n1\r\nsay first\r\nquit\r\n1\r\nsay second\r\nsay third");
        await held.Reached.WaitAsync(Timeout);

        // Freya's line needs a pulse, which passes Thor's window too
        await freya.SendAsync("say waiting");
        await freya.WaitForAsync("You say, 'waiting'");
        held.Release();

        var heard = await freya.WaitForAsync("Thor says, 'third'");
        Assert.Equal(["first", "second", "third"],
            Regex.Matches(heard, "Thor says, '(\\w+)'").Select(match => match.Groups[1].Value));
        var seen = await a.WaitForAsync("You say, 'third'");
        Assert.Equal(2, Regex.Matches(seen, MainMenu).Count);
        Assert.DoesNotContain("not a menu choice", seen);
        await InGameAsync(() => Assert.Equal(2, _connections.Count));
    }

    /// <summary>From the main menu. Returns the list of characters.</summary>
    private static async Task<string> ListCharactersAsync(Window window)
    {
        await window.SendAsync("c");
        return await window.WaitForAsync(Menu);
    }
}
