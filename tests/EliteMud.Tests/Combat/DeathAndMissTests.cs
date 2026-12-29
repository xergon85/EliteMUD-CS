using EliteMud.Application.Progression;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Combat;

/// <summary>
/// What everyone reads of a blow that kills or misses, and who hears the death cry
/// (docs/intents/63-deaths-and-misses-read-as-legacy.md). The dice show their most unless a test says otherwise, so every
/// blow hits, and nobody dodges.
/// </summary>
public sealed class DeathAndMissTests : IDisposable
{
    private const int Yard = 1;
    private const int Alley = 2;
    private const int Cellar = 3;
    private const int Loft = 4;
    private const int Field = 5;
    private const int Shrine = 6;
    private const int Temple = CharacterStart.StartRoom;

    private const string HalflingsCry = "Your blood freezes as you hear the halfling's death cry.";
    private const string SomeonesCry = "Your bones shiver as you hear someone's death cry.";

    private static readonly SkillId Dodge = new(318);
    private static readonly SkillId DualWield = new(317);

    /// <summary>What Thor, Loki and Runa read when Thor kills Loki, and when he misses him.</summary>
    private static readonly Dictionary<string, (string[] Kill, string[] Miss)> Texts = new()
    {
        ["hit"] = (
            [
                "You hit Loki hard -- too hard it seems.",
                "You get hit with such force that your soul is rendered useless.",
                "Thor kills Loki with his hit."
            ],
            [
                "You miss Loki by miles with your hit.",
                "Thor tries to hit you but misses.",
                "Thor clumsily misses Loki with his hit."
            ]),
        ["pound"] = (
            [
                "You pound the life juices out of Loki!",
                "Thor pounds you until you look like a potato -- mashed and dead.",
                "Thor pounds Loki wickedly, spreading his life juices all over the place."
            ],
            [
                "You miss Loki and almost lose the little balance you have left.",
                "Thor misses you with his slow pound.",
                "Thor misses Loki with his slow pound."
            ]),
        ["stab"] = (
            [
                "You pierce Loki where it hurts most, spilling his blood and life.",
                "Thor pierces you where it hurt most, killing you.",
                "Thor pierces Loki, spilling his blood and life."
            ],
            [
                "Your badly aimed pierce misses Loki.",
                "Thor misses you with his slow pierce.",
                "Thor misses Loki with his badly aimed pierce."
            ]),
        ["pierce"] = (
            [
                "You pierce Loki where it hurts most, spilling his blood and life.",
                "Thor pierces you where it hurt most, killing you.",
                "Thor pierces Loki, spilling his blood and life."
            ],
            [
                "Your badly aimed pierce misses Loki.",
                "Thor misses you with his slow pierce.",
                "Thor misses Loki with his badly aimed pierce."
            ]),
        ["slash"] = (
            [
                "You disembowel Loki with your slash, spreading his guts all over the place.",
                "Thor disembowels you with a cruel slash.  You can't keep your guts in.",
                "Thor disembowels Loki with a powerful slash, sending some guts your way."
            ],
            [
                "Your slash misses Loki and you nearly cut off your own leg.",
                "Thor waves his weapon like a feather duster, missing you entirely.",
                "Thor misses Loki with a slash, nearly hitting you."
            ]),
        ["blast"] = (
            [
                "You destroy Loki with your mighty blast, leaving a charred corpse.",
                "You feel wounded -- too wounded -- you die...",
                "Loki lies suffering on the ground until no blood is left in his body."
            ],
            [
                "You blast at Loki, but miss.",
                "Thor blasts at you, but misses.",
                "Thor's blast flies just wide of Loki."
            ]),
        ["whip"] = (
            [
                "You whip Loki, ripping out his throat.",
                "Thor whips at you, ripping out your throat.",
                "Thor whips Loki, ripping his throat out."
            ],
            [
                "Your whipping is slow and too badly aimed, missing Loki.",
                "Thor tries to whip you but misses.",
                "Thor misses his attempt to whip Loki."
            ]),
        ["claw"] = (
            [
                "You tear away Loki face, body and life.",
                "Thor claws at your face.  Ahhh darkness.",
                "Thor claws at Loki, sending pieces flying."
            ],
            [
                "You try to claw at Loki but misses.",
                "Thor misses you with his sharp claws.",
                "Thor misses Loki with his deadly claws."
            ]),
        ["bite"] = (
            [
                "You snap your teeth at Loki's neck, breaking it.",
                "Thor lunges at you and snaps his teeth into your throat.",
                "Thor bites off Loki's head."
            ],
            [
                "You bite empty air as you miss Loki.",
                "Thor snaps his teeth after you, but misses.",
                "Thor tries to bite Loki hard, but misses."
            ]),
        ["sting"] = (
            [
                "Your sting is too much for Loki.  he is dead.",
                "Thor stings you hard, sending you to death.",
                "Thor stings Loki wickedly, killing him."
            ],
            [
                "Your badly aimed sting misses Loki.",
                "Thor tries to sting you but misses.",
                "Thor misses Loki with a sting."
            ]),
        ["crush"] = (
            [
                "You crush Loki, sending parts everywhere.",
                "Thor crushes your head, brain, and anything else you might have.",
                "Thor crushes Loki into bits and pieces."
            ],
            [
                "You try to crush Loki but miss.",
                "Thor is trying to crush you with a blow, but misses.",
                "Thor misses Loki with a crushing blow."
            ])
    };

    private readonly List<IDisposable> _disposables = [];
    private readonly ScriptedDice _dice = new();
    private readonly WorldState _world;
    private int _ids;

    /// <summary>
    /// Around the yard: the alley, the cellar behind a closed door, the loft by two ways, and a room that doesn't exist.
    /// The field is beyond the alley, and the shrine is next to the temple.
    /// </summary>
    public DeathAndMissTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.",
                [
                    new ExitDefinition(Direction.North, Alley),
                    new ExitDefinition(Direction.East, Cellar, ExitFlags: ["IsDoor", "Closed"]),
                    new ExitDefinition(Direction.West, 99),
                    new ExitDefinition(Direction.Up, Loft),
                    new ExitDefinition(Direction.Down, Loft)
                ],
                RoomFlags.PkOk),
            new RoomDefinition(Alley, "Alley", "Narrow.", [new ExitDefinition(Direction.North, Field)]),
            new RoomDefinition(Cellar, "Cellar", "Damp.", []),
            new RoomDefinition(Loft, "Loft", "Hay.", []),
            new RoomDefinition(Field, "Field", "Wheat.", []),
            new RoomDefinition(Shrine, "Shrine", "Candles.", []),
            new RoomDefinition(Temple, "Temple", "Quiet.", [new ExitDefinition(Direction.North, Shrine)])
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    // ===== 1. Killed by a sword =====

    [Fact]
    public async Task ThorKillsTheHalfling_AndEachReadsTheirLinesInOrder()
    {
        var game = Game();
        Halfling().HitPoints = 1;
        var thor = Armed(game, DamageType.Slash);
        var runa = Player(game, "Runa");

        await game.Type(thor, "kill halfling");

        Assert.Equal(
            [
                "You disembowel the halfling with your slash, spreading his guts all over the place.",
                "The halfling is dead!  R.I.P.",
                "You receive 67 experience points.",
                HalflingsCry
            ],
            thor.Lines());
        Assert.Equal(
            [
                "Thor disembowels the halfling with a powerful slash, sending some guts your way.",
                "The halfling is dead!  R.I.P.",
                HalflingsCry
            ],
            runa.Lines());
    }

    // ===== 2 and 3. Each type's own texts =====

    public static TheoryData<string> Types()
    {
        var types = new TheoryData<string>();
        foreach (var type in DamageType.All)
        {
            types.Add(type.Name);
        }

        return types;
    }

    [Theory]
    [MemberData(nameof(Types))]
    public async Task ABlowThatKills_ReadsAsItsTypeSays(string type)
    {
        var game = Game();
        var thor = Armed(game, DamageType.Find(type)!);
        var loki = Player(game, "Loki", hitPoints: 1);
        var runa = Player(game, "Runa");

        await game.Type(thor, "kill loki");

        Assert.Equal(Texts[type].Kill, new[] { thor, loki, runa }.Select(reader => reader.Lines()[0]));
    }

    /// <summary>The one it was meant for reads their hit points after it.</summary>
    [Theory]
    [MemberData(nameof(Types))]
    public async Task ABlowThatMisses_ReadsAsItsTypeSays(string type)
    {
        var game = Game();
        var thor = Armed(game, DamageType.Find(type)!);
        var loki = Player(game, "Loki");
        var runa = Player(game, "Runa");
        _dice.Then(1, 20, 1);

        await game.Type(thor, "kill loki");

        var (toThor, toLoki, toRuna) = (Texts[type].Miss[0], Texts[type].Miss[1], Texts[type].Miss[2]);
        Assert.Equal([toThor], thor.Lines());
        Assert.Equal([$"{toLoki} [100/100 HP]"], loki.Lines());
        Assert.Equal([toRuna], runa.Lines());
    }

    [Fact]
    public void EveryType_HasItsColors()
    {
        foreach (var type in DamageType.All)
        {
            AssertColored("#y", type.Kill.Attacker);
            AssertColored("#r", type.Kill.Victim);
            AssertPlain([.. type.Kill.Room.Select(line => line.Text)]);
            AssertPlain(type.Miss.Attacker);
            AssertColored("#g", type.Miss.Victim);
            AssertPlain([.. type.Miss.Room.Select(line => line.Text)]);
        }

        static void AssertColored(string color, IReadOnlyList<string> lines)
        {
            var line = Assert.Single(lines);
            Assert.StartsWith(color, line);
            Assert.EndsWith("#N", line);
        }

        static void AssertPlain(IReadOnlyList<string> lines) => Assert.DoesNotContain("#", Assert.Single(lines));
    }

    [Fact]
    public async Task AMobThatBites_SnapsHisTeeth()
    {
        var game = Game();
        var orc = Orc(biteOf: 12);
        var runa = Winded(game, orc);
        var onlooker = Player(game, "Onlooker");
        _dice.Then(1, 20, 1);

        await Round(game);

        Assert.Equal(["An orc snaps his teeth after you, but misses. [100/100 HP]"], runa.Lines());
        Assert.Equal(["An orc tries to bite Runa hard, but misses."], onlooker.Lines());
    }

    // ===== 5. Each blow has its own weapon's text =====

    [Fact]
    public async Task TwoBlowsThatMiss_EachReadAsTheirOwnWeapon()
    {
        var game = Game();
        var thor = WithTwoWeapons(game, Halfling());
        _dice.Then(1, 20, 1, 1);

        await Round(game);

        Assert.Equal(
            [
                "Your slash misses the halfling and you nearly cut off your own leg.",
                "Your badly aimed pierce misses the halfling."
            ],
            thor.Lines());
    }

    /// <summary>The sword does 5, and so does the dagger.</summary>
    [Fact]
    public async Task TheOffHandsBlowThatKills_ReadsAsItsOwnWeapon()
    {
        var game = Game();
        var halfling = Halfling();
        halfling.HitPoints = 6;
        var thor = WithTwoWeapons(game, halfling);

        await Round(game);

        Assert.Equal(
            [
                "You barely slash the halfling.",
                "You pierce the halfling where it hurts most, spilling his blood and life."
            ],
            thor.Lines().Take(2));
    }

    // ===== 6. Defences =====

    /// <summary>At level 10 a dodge takes 20 off the damage.</summary>
    [Fact]
    public async Task ADodgeThatTakesAllOfIt_IsAllThatIsRead()
    {
        var (runa, onlooker) = await DodgedBite(damage: 12);

        Assert.Equal(["You dodge the attack!"], runa);
        Assert.Equal(["Runa gracefully dodges an orc's attack."], onlooker);
    }

    [Fact]
    public async Task ADodgeThatLeavesDamage_IsFollowedByHowHardItWas()
    {
        var (runa, onlooker) = await DodgedBite(damage: 30);

        Assert.Equal(["You dodge the attack!", "An orc bites you extremely hard. [90/100 HP]"], runa);
        Assert.Equal(
            ["Runa gracefully dodges an orc's attack.", "An orc bites Runa extremely hard."], onlooker);
    }

    [Fact]
    public async Task ADodgeThatDoesntSaveHer_IsFollowedByTheTypesKill()
    {
        var (runa, onlooker) = await DodgedBite(damage: 60, hitPoints: 1);

        Assert.Equal(
            ["You dodge the attack!", "An orc lunges at you and snaps his teeth into your throat."], runa.Take(2));
        Assert.Equal(
            ["Runa gracefully dodges an orc's attack.", "An orc bites off Runa's head."], onlooker.Take(2));
    }

    // ===== 7. A player is killed =====

    [Fact]
    public async Task WhoeverIsKilled_DoesntHearTheirOwnCry()
    {
        var game = Game();
        var runa = Winded(game, Orc(biteOf: 12), hitPoints: -5);
        runa.Context.Player.Experience = 5000;
        var onlooker = Player(game, "Onlooker");

        await Round(game);

        var read = runa.Lines();
        Assert.Equal(
            ["An orc lunges at you and snaps his teeth into your throat.", "You are dead!  Sorry..."], read.Take(2));
        Assert.StartsWith("You lose ", read[2]);
        Assert.Equal(3, read.Count);
        Assert.Equal(
            [
                "An orc bites off Runa's head.",
                "Runa is dead!  R.I.P.",
                "Your blood freezes as you hear Runa's death cry."
            ],
            onlooker.Lines());
    }

    // ===== 9. Nobody's blow =====

    [Fact]
    public void BledToDeath_HeIsHeardWhereHeLayAndNextDoor()
    {
        var game = Game();
        var thor = Dying(game, "Thor", -10);
        var runa = Player(game, "Runa");
        var alley = Player(game, "Alva", room: Alley);
        var temple = Player(game, "Priest", room: Temple);
        var shrine = Player(game, "Nun", room: Shrine);

        game.Regenerate();

        Assert.DoesNotContain(thor.Lines(), line => line.Contains("death cry"));
        Assert.Equal(
            ["Thor is dead!  R.I.P.", "Your blood freezes as you hear Thor's death cry."], runa.Lines().TakeLast(2));
        Assert.Equal([SomeonesCry], alley.Lines());
        Assert.Empty(temple.Lines());
        Assert.Empty(shrine.Lines());
    }

    [Fact]
    public async Task QuittingWhileDying_IsHeardTheSame()
    {
        var game = Game();
        var thor = Dying(game, "Thor", -4);
        var runa = Player(game, "Runa");
        var alley = Player(game, "Alva", room: Alley);
        var shrine = Player(game, "Nun", room: Shrine);

        await game.Type(thor, "quit");

        Assert.DoesNotContain(thor.Lines(), line => line.Contains("death cry"));
        Assert.Equal(["Thor is dead!  R.I.P.", "Your blood freezes as you hear Thor's death cry."], runa.Lines());
        Assert.Equal([SomeonesCry], alley.Lines());
        Assert.Empty(shrine.Lines());
    }

    // ===== 10. Next door =====

    [Fact]
    public async Task TheCry_IsHeardThroughEachOpenExit_AndNoFurther()
    {
        var game = Game();
        Halfling().HitPoints = 1;
        var thor = Armed(game, DamageType.Slash);
        var alley = Player(game, "Alva", room: Alley);
        var cellar = Player(game, "Carl", room: Cellar);
        var loft = Player(game, "Lova", room: Loft);
        var field = Player(game, "Fred", room: Field);

        await game.Type(thor, "kill halfling");

        Assert.Equal([SomeonesCry], alley.Lines());
        Assert.Equal([SomeonesCry, SomeonesCry], loft.Lines());
        Assert.Empty(cellar.Lines());
        Assert.Empty(field.Lines());
        Assert.DoesNotContain(SomeonesCry, thor.Lines());
    }

    [Fact]
    public async Task OnceTheDoorIsOpen_TheCryIsHeardThroughIt()
    {
        var game = Game();
        Halfling().HitPoints = 1;
        var thor = Armed(game, DamageType.Slash);
        var cellar = Player(game, "Carl", room: Cellar);
        _world.SetDoorState(Yard, Direction.East, isClosed: false, isLocked: false);

        await game.Type(thor, "kill halfling");

        Assert.Equal([SomeonesCry], cellar.Lines());
    }

    [Fact]
    public void WhatIsHeardNextDoor_IsntShownToTheVictim()
    {
        var game = Game();
        var thor = Player(game, "Thor");
        var victim = Player(game, "Loki", room: Alley);
        var alley = Player(game, "Alva", room: Alley);

        game.Act.Send(
            thor.Context.Player,
            new SkillMessage(SkillMessageTarget.NextDoor, SomeonesCry, victim.Context.Player),
            Yard);

        Assert.Empty(victim.Lines());
        Assert.Equal([SomeonesCry], alley.Lines());
    }

    // ===== 11. Around the room they died in =====

    [Fact]
    public async Task APlayersCry_IsHeardWhereTheyDied_AndNotAroundTheTemple()
    {
        var game = Game();
        Winded(game, Orc(biteOf: 12), hitPoints: -5);
        var alley = Player(game, "Alva", room: Alley);
        var temple = Player(game, "Priest", room: Temple);
        var shrine = Player(game, "Nun", room: Shrine);

        await Round(game);

        Assert.Equal([SomeonesCry], alley.Lines());
        Assert.Empty(temple.Lines());
        Assert.Empty(shrine.Lines());
    }

    // ===== 12. He, she and it =====

    [Theory]
    [InlineData("Male", "he", "his", "him")]
    [InlineData("Female", "she", "her", "her")]
    [InlineData("Neutral", "it", "its", "it")]
    public async Task AMob_IsCalledWhatItsSexSays(string name, string subject, string possessive, string objective)
    {
        var sex = Sex.Find(name)!;
        var game = Game();
        Halfling(sex).HitPoints = 1;
        var thor = Armed(game, DamageType.Pierce);
        await game.Type(thor, "kill halfling");
        Assert.Equal(
            $"You pierce the halfling where it hurts most, spilling {possessive} blood and life.", thor.Lines()[0]);

        Halfling(sex).HitPoints = 1;
        var freja = Armed(game, DamageType.Sting, "Freja");
        await game.Type(freja, "kill halfling");
        Assert.Equal($"Your sting is too much for the halfling.  {subject} is dead.", freja.Lines()[0]);
        Assert.Equal($"Freja stings the halfling wickedly, killing {objective}.", thor.Lines()[0]);
    }

    // ===== 14. A name written with a capital article =====

    [Fact]
    public async Task AHalflingWrittenWithACapital_IsSmallInsideASentence()
    {
        var game = Game();
        Enter("halfling", "The halfling", Sex.Male).HitPoints = 1;
        var thor = Armed(game, DamageType.Slash);
        var runa = Player(game, "Runa");

        await game.Type(thor, "kill halfling");

        Assert.Equal(
            [
                "You disembowel the halfling with your slash, spreading his guts all over the place.",
                "The halfling is dead!  R.I.P.",
                "You receive 67 experience points.",
                HalflingsCry
            ],
            thor.Lines());
        Assert.Equal(
            [
                "Thor disembowels the halfling with a powerful slash, sending some guts your way.",
                "The halfling is dead!  R.I.P.",
                HalflingsCry
            ],
            runa.Lines());
    }

    /// <summary>The victim's line begins with a color code, and the room's doesn't.</summary>
    [Fact]
    public async Task AHalflingThatBites_HasACapitalWhereTheLineBeginsWithIt()
    {
        var game = Game();
        var runa = Winded(game, Enter(
            "halfling", "The halfling", Sex.Male, new MobAttack.Blow(100, DamageType.Bite, new Dice(1, 12, 0))));
        var onlooker = Player(game, "Onlooker");

        await Round(game);

        Assert.StartsWith("The halfling bites you", Assert.Single(runa.Lines()));
        Assert.StartsWith("The halfling bites Runa ", Assert.Single(onlooker.Lines()));
    }

    // ===== Helpers =====

    /// <summary>What Runa and an onlooker read when she dodges an orc's bite of that much.</summary>
    private async Task<(IReadOnlyList<string> Runa, IReadOnlyList<string> Onlooker)> DodgedBite(
        int damage, short hitPoints = 100)
    {
        var game = Game();
        var runa = Winded(game, Orc(damage), hitPoints);
        runa.Context.Player.SetProficiency(Dodge, 100);
        var onlooker = Player(game, "Onlooker");
        _dice.Then(1, 250, 1);

        await Round(game);

        return (runa.Lines(), onlooker.Lines());
    }

    private static Task Round(TestGame game) =>
        game.Service<GameTickService>().ProcessCombatRoundAsync(CancellationToken.None);

    private TestGame Game()
    {
        var game = new TestGame(_world, _dice);
        _disposables.Add(game);
        return game;
    }

    private TestConnection Player(TestGame game, string name, short hitPoints = 100, int room = Yard)
    {
        var connection = game.Connect(new PlayerState(++_ids, name, room, level: 10, "warrior", "human", sex: Sex.Male)
        {
            MaxHitPoints = 100, HitPoints = hitPoints
        });
        _disposables.Insert(0, connection);
        return connection;
    }

    /// <summary>With a weapon of that type, whose blow is more than anyone here survives with 1 hit point.</summary>
    private TestConnection Armed(TestGame game, DamageType type, string name = "Thor")
    {
        var player = Player(game, name);
        player.Context.Player.Equip(Weapon(type, sides: 40), EquipmentSlot.Wield);
        return player;
    }

    /// <summary>Thor fighting the mob with a sword and, in the off hand, a dagger he always strikes with.</summary>
    private TestConnection WithTwoWeapons(TestGame game, MobInstance mob)
    {
        var thor = Player(game, "Thor");
        thor.Context.Player.Equip(Weapon(DamageType.Slash, sides: 4), EquipmentSlot.Wield);
        thor.Context.Player.Equip(Weapon(DamageType.Stab, sides: 4), EquipmentSlot.Hold);
        thor.Context.Player.SetProficiency(DualWield, 100);
        thor.Context.Player.Fighting = mob;
        thor.Context.Player.Position = Position.Fighting;
        _dice.Then(1, 160, 1);
        return thor;
    }

    /// <summary>Runa in a fight with the mob, too winded to hit back, so every line is about the mob's attack.</summary>
    private TestConnection Winded(TestGame game, MobInstance mob, short hitPoints = 100)
    {
        var runa = Player(game, "Runa", hitPoints);
        runa.Context.Player.Movement = 0;
        runa.Context.Player.Position = Position.Fighting;
        runa.Context.Player.Fighting = mob;
        mob.Position = Position.Fighting;
        mob.Fighting = runa.Context.Player;
        return runa;
    }

    private TestConnection Dying(TestGame game, string name, short hitPoints)
    {
        var player = Player(game, name, hitPoints);
        player.Context.Player.Position = hitPoints < -5 ? Position.MortallyWounded : Position.Incapacitated;
        return player;
    }

    /// <param name="sex">Male unless given</param>
    private MobInstance Halfling(Sex? sex = null) => Enter("halfling", "the halfling", sex ?? Sex.Male);

    private MobInstance Orc(int biteOf) => Enter(
        "orc", "an orc", Sex.Male, new MobAttack.Blow(100, DamageType.Bite, new Dice(1, biteOf, 0)));

    private MobInstance Enter(string name, string shortDescription, Sex sex, params MobAttack[] attacks)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, shortDescription, "Someone is here.", "Desc", 10, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, attacks, null, Experience: 270)
        {
            Sex = sex
        });
        _world.Population.Enter(mob, Yard);
        return mob;
    }

    private static ObjectInstance Weapon(DamageType type, int sides) => new(1, new ObjectDefinition(
        1, "thing", "a thing", "A thing is here.", "Desc", "Weapon", [], [],
        new ObjectDetails { Weapon = new ObjectWeapon(1, sides, type, 0) }, [], 1, 10, []));
}
