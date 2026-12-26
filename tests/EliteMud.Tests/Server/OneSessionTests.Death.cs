using EliteMud.Application.Progression;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Server;

/// <summary>
/// Death takes Thor out of the game and leads to the main menu, in the same window
/// (docs/intents/49-death-leads-to-the-main-menu.md).
/// </summary>
public sealed partial class OneSessionTests
{
    private const int Temple = CharacterStart.StartRoom;
    private const string TempleName = "The Temple";
    private const string Dead = "You are dead!  Sorry...";
    private const string PressReturn = "You have died. Press RETURN to go to main menu...";

    /// <summary>The server's own two rooms for a world without content, and a temple for the dead to come back in.</summary>
    private static void WriteRooms(string contentRoot)
    {
        var folder = Directory.CreateDirectory(Path.Combine(contentRoot, "rooms")).FullName;
        File.WriteAllText(Path.Combine(folder, "rooms.json"), $$"""
            { "rooms": [
                { "id": 1, "name": "{{EntryHall}}", "description": "A simple stone hall.",
                  "exits": [ { "direction": "North", "targetId": 2 } ] },
                { "id": 2, "name": "The Training Yard", "description": "An open yard.",
                  "exits": [ { "direction": "South", "targetId": 1 } ] },
                { "id": {{Temple}}, "name": "{{TempleName}}", "description": "Marble.", "exits": [] }
            ] }
            """);
    }

    [Fact]
    public async Task KilledByATroll_HeReadsWhy_AndReturnLeadsToTheMenu_AndOneToTheTemple()
    {
        var freya = await EnterAsync("watcher", "Freya");
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        var troll = Troll();
        await InGameAsync(() =>
        {
            thor.AddToInventory(_world.CreateObjectInstance(Sword)!);
            thor.AddAffect(TestAffects.Armor(hours: 5));
            (thor.Mana, thor.MaxMana, thor.Experience) = (60, 100, 1000);
        });

        await KillAsync(thor, troll);

        // Everything about the death comes before the question, in this order
        await a.WaitForAsync(Dead);
        await a.WaitForAsync("You lose ");
        Assert.DoesNotContain(MainMenu, await a.WaitForAsync(PressReturn));
        await freya.WaitForAsync("Thor is dead!  R.I.P.");
        await InGameAsync(() =>
        {
            Assert.Equal("Freya", Assert.Single(_world.Population.Players).Name);
            Assert.Null(_connections.FindOnline(_thor));
            Assert.Null(troll.Fighting);
            AssertTheSwordIsInTheCorpse();
        });

        Assert.DoesNotContain(MainMenu, a.Unread);
        await a.SendAsync("");
        await a.WaitForAsync(MainMenu);
        await a.SendAsync("1");
        await a.WaitForAsync(TempleName);

        var back = await PlayerAsync("Thor");
        Assert.NotSame(thor, back);
        AssertBackFromTheDead(back);
        Assert.Equal(60, back.Mana);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BleedingToDeath_OrQuittingWhileDying_LeadsThereToo(bool byQuitting)
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() =>
        {
            (thor.HitPoints, thor.Position) = (-10, Position.MortallyWounded);
            if (!byQuitting)
            {
                _tick.ProcessRegeneration();
            }
        });
        if (byQuitting)
        {
            await a.SendAsync("quit");
            await a.WaitForAsync("You die before your time...");
        }

        await a.WaitForAsync(Dead);
        Assert.DoesNotContain(MainMenu, await a.WaitForAsync(PressReturn));
        await a.SendAsync("");
        await a.WaitForAsync(MainMenu);
    }

    /// <summary>An empty line among those from the fight is no answer either: he hasn't seen the question yet.</summary>
    [Fact]
    public async Task WhatHeTypedInTheFight_DoesNothing_AndNorDoesAnythingButReturn()
    {
        var freya = await EnterAsync("watcher", "Freya");
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await PausePulseAsync();
        await InGameAsync(() =>
        {
            var connection = _connections.Find(thor)!;
            foreach (var line in new[] { "say from the dead", "", "1" })
            {
                connection.Typed(line);
            }

            connection.Chain.Continue("say the rest");
        });
        await KillAsync(thor, Troll());
        _pulsePaused = false;
        await a.WaitForAsync(PressReturn);

        await freya.SendAsync("say waiting");
        var heard = await freya.WaitForAsync("You say, 'waiting'");
        Assert.DoesNotContain("Thor says", heard);
        Assert.DoesNotContain(MainMenu, a.Unread);

        // A line of one space is an empty one, and can't be read as the end of the line before it
        await a.SendAsync("kill troll\r\n1\r\n0\r\n ");
        var seen = await a.WaitForAsync(MainMenu);
        Assert.DoesNotContain("not a menu choice", seen);
        Assert.DoesNotContain(TempleName, seen);
        Assert.DoesNotContain("Farewell", seen);
        await a.SendAsync("1");
        await a.WaitForAsync(TempleName);
    }

    /// <summary>He can type on while he is saved, before there is a question to answer.</summary>
    [Fact]
    public async Task WhatHeTypesWhileHeIsSaved_IsNoAnswerEither()
    {
        var a = await EnterAsync("owner", "Thor");
        var held = _storage.Saving.Hold();
        await KillAsync(await PlayerAsync("Thor"), Troll());
        await held.Reached.WaitAsync(Timeout);

        // Longer than the session reads at once, so some of it still waits in the socket
        await a.SendAsync(string.Concat(Enumerable.Repeat("kill troll\r\n", 100)) + " \r\n1");
        held.Release();
        await a.WaitForAsync(PressReturn);

        // The answer to the first line after the question is the menu, and nothing came before it
        await a.SendAsync("not return\r\n ");
        var seen = await a.WaitForAsync(MainMenu);
        Assert.DoesNotContain(TempleName, seen);
        await a.SendAsync("3");
        var story = await a.WaitForAsync("\n");
        Assert.DoesNotContain(TempleName, story + a.Unread);
        Assert.False(_world.Population.Players.Any(), "He is back in the game without having pressed RETURN");
    }

    [Fact]
    public async Task KilledWithoutAConnection_HeLeavesTheGame_AndTheNextLoginIsInTheTemple()
    {
        var thor = await LoseThorsLinkAsync();

        await KillAsync(thor, Troll());
        await EventuallyAsync(() => _connections.FindOnline(_thor) is null);

        await EnterAsync("owner", "Thor", TempleName);
        var back = await PlayerAsync("Thor");
        Assert.NotSame(thor, back);
        AssertBackFromTheDead(back);
    }

    [Fact]
    public async Task IfTheSaveAfterADeathFails_OneGivesTheLiveThor_AsTheDeathLeftHim()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        await InGameAsync(() =>
        {
            thor.AddToInventory(_world.CreateObjectInstance(Sword)!);
            thor.AddAffect(TestAffects.Armor(hours: 5));
        });
        _storage.SavingFails = true;

        await KillAsync(thor, Troll());
        await a.WaitForAsync(PressReturn);
        await InGameAsync(() => Assert.Same(thor, _connections.FindOnline(_thor)));
        await a.SendAsync("");
        await a.WaitForAsync(MainMenu);
        await a.SendAsync("1");
        await a.WaitForAsync(Reconnecting);
        await a.WaitForAsync(TempleName);

        Assert.Same(thor, await PlayerAsync("Thor"));
        AssertBackFromTheDead(thor);
        _storage.SavingFails = false;
        await InGameAsync(() =>
        {
            AssertTheSwordIsInTheCorpse();
            _tick.ProcessRequestedSaves(CancellationToken.None);
        });
        await EventuallyAsync(() => Stored(_thor).RoomId == Temple);
        Assert.DoesNotContain(Sword.ToString(), Stored(_thor).InventoryJson ?? "");
    }

    [Fact]
    public async Task ANewLoginWhileHeIsSavedAfterADeath_GetsHimInTheTemple_AndTheOldWindowCloses()
    {
        var a = await EnterAsync("owner", "Thor");
        var thor = await PlayerAsync("Thor");
        var held = _storage.Saving.Hold();
        await KillAsync(thor, Troll());
        await held.Reached.WaitAsync(Timeout);

        var b = await EnterAsync("owner", "Thor", OwnBody);
        await b.WaitForAsync(TempleName);
        await a.Closed.WaitAsync(Timeout);

        Assert.Contains(Dead, a.Unread);
        Assert.Contains(Usurped, a.Unread);
        Assert.DoesNotContain(PressReturn, a.Unread);
        Assert.Same(thor, await PlayerAsync("Thor"));
        AssertBackFromTheDead(thor);

        held.Release();
        await EventuallyAsync(() => _storage.Saved.Count == 1);
        await b.SendAsync("say still here");
        await b.WaitForAsync("You say, 'still here'");
    }

    [Fact]
    public async Task AShutdown_ClosesAWindowThatWaitsForReturn_WithoutAnError()
    {
        var a = await EnterAsync("owner", "Thor");
        await KillAsync(await PlayerAsync("Thor"), Troll());
        await a.WaitForAsync(PressReturn);

        _shutdown.Cancel();
        await _running.WaitAsync(Timeout);
        await a.Closed.WaitAsync(Timeout);

        // Nor the warning that it ran out of its 5 seconds
        Assert.DoesNotContain(MainMenu, a.Unread);
        Assert.DoesNotContain(_log.Collector.GetSnapshot(), entry => entry.Level >= LogLevel.Warning);
    }

    /// <summary>The troll fights him in room 1 until he is dead. It can miss, but one blow is enough.</summary>
    private Task KillAsync(PlayerState thor, MobInstance troll) => InGameAsync(async () =>
    {
        _world.Population.Enter(troll, 1);
        Fight(thor, troll);
        for (var round = 0; round < 500 && _world.Population.IsInGame(thor); round++)
        {
            await _tick.ProcessCombatRoundAsync(CancellationToken.None);
        }

        Assert.False(_world.Population.IsInGame(thor), "The troll never hit him");
    });

    private static MobInstance Troll() => new(2, new MobDefinition(
        101, "troll", "a troll", "A troll is here.", "Desc", 20, "Troll", "None",
        new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
        new List<string>(), 10, 30000, 0, [new MobAttack.Blow(100, DamageType.Bite, new Dice(1, 4, 200))], null));

    private void AssertTheSwordIsInTheCorpse()
    {
        var corpse = Assert.Single(_world.GetObjectsInRoom(1));
        Assert.Equal("the corpse of Thor", corpse.Definition.ShortDescription);
        Assert.Equal(Sword, Assert.Single(corpse.Contents).Definition.Id);
    }

    private static void AssertBackFromTheDead(PlayerState player)
    {
        Assert.Equal((Temple, 1, Position.Standing), (player.RoomId, player.HitPoints, player.Position));
        Assert.Empty(player.Affects);
        Assert.Empty(player.Inventory);
        Assert.Empty(player.Equipment);
    }
}
