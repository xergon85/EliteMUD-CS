using EliteMud.Application.Commands;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// A player's own aliases (docs/intents/07-personal-aliases.md; legacy do_alias, modify.c:792, and alias_interpreter,
/// interpreter.c:795). Every die shows 1, so magic missile does 24 at level 10. Saving them is in
/// <see cref="EliteMud.Tests.Session.CharacterMapperPersistenceTests"/>.
/// </summary>
public sealed class AliasCommandTests : IDisposable
{
    private const int Yard = 1;
    private const string Usage = "alias [SHORT] [REPLACE]  or  alias clear";

    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _player;
    private int _ids;

    public AliasCommandTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Yard] = new(Yard, "Yard", "Gravel.", [new ExitDefinition(Direction.North, Yard, Keywords: ["door"])])
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Yard] = [] },
            new Dictionary<int, List<ObjectInstance>> { [Yard] = [] },
            new List<ZoneDefinition>());
        _game = new TestGame(_world, new FixedRandom(1));
        var player = new PlayerState(++_ids, "Caster", Yard, level: 10, "magic-user", "human", sex: 1)
        {
            MaxHitPoints = 100, HitPoints = 100
        };
        foreach (var spell in new[] { SpellType.MagicMissile, SpellType.Armor })
        {
            player.SetSpell(spell, 100);
        }

        _player = _game.Connect(player);
    }

    public void Dispose()
    {
        _player.Dispose();
        _game.Dispose();
    }

    // ===== 1. An alias stands for what you often type =====

    [Theory]
    [InlineData("mm guard")]
    [InlineData("  MM   guard ")]
    public async Task AnAlias_StandsForItsText_AndWhatFollowsGoesAtTheEnd(string line)
    {
        var guard = Mob("guard");

        Assert.Equal(["Ok - mm = cast 'magic missile'"], await Type("alias mm cast 'magic missile'"));
        Assert.Equal(["Your magic missile hits a guard! [24]"], await Type(line));
        Assert.Equal(guard.MaxHitPoints - 24, guard.HitPoints);
    }

    [Fact]
    public async Task AnAlias_Alone_InAFight_HitsTheOpponent()
    {
        var guard = Mob("guard");
        _player.Context.Player.Fighting = guard;
        _player.Context.Player.Position = Position.Fighting;
        await Type("alias mm cast 'magic missile'");

        Assert.Equal(["Your magic missile hits a guard! [24]"], await Type("mm"));
    }

    [Theory]
    [InlineData("mmm guard")]
    [InlineData("m guard")]
    public async Task AnAlias_IsAWholeWord(string line)
    {
        Mob("guard");
        await Type("alias mm cast 'magic missile'");

        Assert.Equal(CommandOutcome.Unknown, await _game.Type(_player, line));
    }

    [Fact]
    public async Task AnAlias_CountsOnlyAsTheFirstWord()
    {
        await Type("alias mm cast 'magic missile'");

        Assert.Equal(["You say, 'mm'."], await Type("say mm"));
    }

    // ===== 2. % is where the rest goes =====

    [Theory]
    [InlineData("Hi %!", "greet Bob", "Hi Bob!")]
    [InlineData("Hi %!", "greet Bob and Ann", "Hi Bob and Ann!")]
    [InlineData("Hi %!", "greet", "Hi !")]
    [InlineData("%, oh %", "greet Bob", "Bob, oh Bob")]
    [InlineData("%, oh %", "greet 100%", "100%, oh 100%")]
    [InlineData("Hi", "greet Bob", "Hi Bob")]
    public async Task APercentSign_IsWhereTheRestGoes(string text, string line, string said)
    {
        await Type($"alias greet say {text}");

        Assert.Equal([$"You say, '{said}'."], await Type(line));
    }

    // ===== 3. You can see, change and remove them =====

    [Fact]
    public async Task Aliases_AreListedInTheOrderTheyWereMade_AndAChangedOneKeepsItsPlace()
    {
        await Type("alias mm cast 'magic missile'");
        await Type("alias befriend shake %");
        await Type("alias a cast 'armor'");

        Assert.Equal(["Ok - MM = cast 32"], await Type("alias MM cast 32"));

        Assert.Equal(
            ["        MM = [cast 32]", "  befriend = [shake %]", "         a = [cast 'armor']"], await Type("alias"));
    }

    [Fact]
    public async Task AnAlias_IsRemovedByItsNameAlone()
    {
        await Type("alias mm cast 'magic missile'");

        Assert.Equal(["Alias removed."], await Type("alias MM"));
        Assert.Equal(["No such alias to remove."], await Type("alias mm"));
        Assert.Equal(CommandOutcome.Unknown, await _game.Type(_player, "mm guard"));
    }

    [Fact]
    public async Task Clear_RemovesThemAll()
    {
        await Type("alias mm cast 'magic missile'");
        await Type("alias a cast 'armor'");

        Assert.Equal(["Removing all aliases."], await Type("alias clear"));
        Assert.Equal([Usage], await Type("alias"));
    }

    [Fact]
    public async Task Alias_WithoutAny_ShowsHowToUseIt()
    {
        Assert.Equal([Usage], await Type("alias"));
    }

    // ===== 4. There are limits, as in legacy =====

    [Fact]
    public async Task TheName_HasAtMost8Characters_AndTheText60()
    {
        var text = "say " + new string('a', 56);

        Assert.Equal([$"Ok - 12345678 = {text}"], await Type($"alias 12345678 {text}"));
        Assert.Equal(["Alias too long."], await Type("alias 123456789 say hi"));
        Assert.Equal(["Alias too long."], await Type($"alias mm {text}a"));
    }

    [Fact]
    public async Task Only32Aliases_ArePossible_ButOneOfThemCanStillBeChangedAndRemoved()
    {
        for (var i = 1; i <= 32; i++)
        {
            Assert.Equal([$"Ok - a{i} = say {i}"], await Type($"alias a{i} say {i}"));
        }

        Assert.Equal(["Only 32 aliases possible."], await Type("alias a33 say 33"));
        Assert.Equal(["Ok - a32 = say changed"], await Type("alias a32 say changed"));
        Assert.Equal(["Alias removed."], await Type("alias a1"));
        Assert.Equal(["Ok - a33 = say 33"], await Type("alias a33 say 33"));
    }

    [Fact]
    public async Task ALineThatGetsTooLong_IsTakenAsItWasTyped()
    {
        await Type("alias say say %");

        // "say " and 251 characters are 255
        Assert.Equal([$"You say, '{new string('a', 251)}'."], await Type("say " + new string('a', 251)));

        await Type("alias say say x%");
        Assert.Equal(
            ["***Command line too long - alias not replaced.", $"You say, '{new string('a', 251)}'."],
            await Type("say " + new string('a', 251)));
    }

    // ===== 5. A name can be an alias =====

    [Theory]
    [InlineData("kill z")]
    [InlineData("kick Z")]
    [InlineData("backstab z")]
    [InlineData("bash z")]
    [InlineData("cast 32 z")]
    public async Task ATargetsName_CanBeAnAlias(string line)
    {
        var zugerunerweisen = Mob("zugerunerweisen");
        foreach (var skill in new[] { SkillType.Kick, SkillType.Backstab, SkillType.Bash })
        {
            _player.Context.Player.SetSkill(skill, 100);
        }

        _player.Context.Player.Equip(Item("shield"), EquipmentSlot.Shield);
        _player.Context.Player.Equip(Item("dagger"), EquipmentSlot.Wield);
        await Type("alias z zugerunerweisen");

        await _game.Type(_player, line);

        Assert.Same(zugerunerweisen, _player.Context.Player.Fighting);
    }

    [Fact]
    public async Task AHelpfulSpellsTarget_CanBeAnAlias()
    {
        var zugerunerweisen = Mob("zugerunerweisen");
        await Type("alias z zugerunerweisen");

        await _game.Type(_player, "cast 'armor' z");

        Assert.Equal(AffectType.Armor, Assert.Single(zugerunerweisen.Affects).Type);
    }

    [Fact]
    public async Task AnExitsName_IsNoAlias()
    {
        _player.Context.Player.SetSkill(SkillType.Bash, 100);
        _player.Context.Player.Equip(Item("shield"), EquipmentSlot.Shield);
        await Type("alias z door");

        Assert.Equal(["I see no z here."], await Type("bash z"));
    }

    // ===== 7. An alias is only shorter typing =====

    [Fact]
    public async Task AnAlias_IsTranslatedOnce_AndCanHideACommand()
    {
        await Type("alias look look self");
        await Type("alias score say sneaky");
        await Type("alias twice greet");
        await Type("alias greet say hi");

        Assert.NotEmpty(await Type("look"));
        Assert.Equal(["You say, 'sneaky'."], await Type("score"));
        Assert.Equal(CommandOutcome.Unknown, await _game.Type(_player, "twice"));
    }

    [Fact]
    public async Task AnAlias_GivesNoRights()
    {
        Assert.Equal(["Ok - g = goto"], await Type("alias g goto"));

        Assert.Equal(CommandOutcome.Unknown, await _game.Type(_player, "g 1"));
    }

    [Fact]
    public async Task AnAlias_WaitsAsTheCommandDoes()
    {
        var guard = Mob("guard");
        await Type("alias mm cast 'magic missile'");
        _player.Context.Player.Wait(1);

        Assert.Empty(await Type("mm guard"));
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);

        _player.Context.Player.DecrementWaitState();
        await _game.Pulse();
        Assert.Equal(["Your magic missile hits a guard! [24]"], _player.Lines());
    }

    // ===== 8. What we can't do yet is refused =====

    [Theory]
    [InlineData("alias ge get bread bag & eat bread", "An alias can only hold one command for now.")]
    [InlineData("alias ge get bread bag;eat bread", "An alias can only hold one command for now.")]
    [InlineData("alias save", "Your aliases are saved with your character.")]
    [InlineData("alias LOAD", "Your aliases are saved with your character.")]
    [InlineData("alias alias say hi", "You can't use that name.")]
    [InlineData("alias Alias say hi", "You can't use that name.")]
    public async Task WhatWeCantDo_IsRefused(string line, string why)
    {
        Assert.Equal([why], await Type(line));
        Assert.Equal([Usage], await Type("alias"));
    }

    [Fact]
    public void AMob_HasNoAliases()
    {
        var rat = Mob("rat");

        Assert.Empty(_game.Run<AliasCommand>(rat, "mm cast 'magic missile'"));
        Assert.Empty(_game.Run<AliasCommand>(rat));
    }

    private async Task<IReadOnlyList<string>> Type(string line)
    {
        await _game.Type(_player, line);
        return _player.Lines();
    }

    /// <summary>Level 1, so it never saves against a spell (legacy level / 2).</summary>
    private MobInstance Mob(string name)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, $"a {name}", "Someone is here.", "Desc", 1, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), new List<string>(), 10, 1000, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, Yard);
        return mob;
    }

    private static ObjectInstance Item(string name) => new(1, new ObjectDefinition(
        1, name, $"a {name}", "It is here.", "Desc", "Weapon",
        new List<string> { "Take" }, new List<string>(),
        new ObjectDetails { Weapon = new ObjectWeapon(5, 1, 11, 10) },
        new List<int>(), 1, 10, new List<ObjectAffect>()));
}
