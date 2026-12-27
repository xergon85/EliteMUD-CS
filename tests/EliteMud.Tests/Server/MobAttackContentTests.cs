using System.Text.Json;
using EliteMud.Application.World;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Legacy.Import;
using EliteMud.Server;

namespace EliteMud.Tests.Server;

/// <summary>
/// What a mob attacks with, read from its file (docs/intents/53-mob-attacks.md): what its level and race give, what a
/// file changes, its mistakes, the real content and the import.
/// </summary>
public sealed class MobAttackContentTests : IDisposable
{
    private static readonly string Zones = Path.Combine(RealWorld.RepositoryRoot, "zones");
    private static readonly MobByLevel ByLevel =
        ContentLoader.MobsByLevel(Path.Combine(RealWorld.RepositoryRoot, "content"));

    private const string Rat = """{ "Id": 3099, "Name": "rat", "ShortDescription": "a rat", "Level": 1 }""";

    private static readonly MobSkillContent Skills =
        ContentLoader.MobSkills(Path.Combine(RealWorld.RepositoryRoot, "content"));

    private readonly ZoneFolder _zones = new() { MobSkills = Skills };

    public void Dispose() => _zones.Dispose();

    // ===== Nothing written =====

    [Theory]
    [InlineData(1, 1, 6, 0)]
    [InlineData(10, 6, 11, 5)]
    [InlineData(12, 7, 12, 6)]
    [InlineData(13, 7, 12, 6)]
    [InlineData(30, 16, 30, 15)]
    [InlineData(100, 51, 100, 52)]
    public void ALevel_GivesItsBlowAndItsAim(int level, long lowest, long highest, int hitroll)
    {
        foreach (var mob in LoadBothWays(Mob("", level)))
        {
            Assert.Empty(mob.Attacks);
            Assert.Equal((lowest, highest), (mob.FirstBlow.Dice.Lowest, mob.FirstBlow.Dice.Highest));
            Assert.Equal(new MobCombat(hitroll, 0), mob.Combat);
        }
    }

    [Theory]
    [InlineData("Catbeast", "bite")]
    [InlineData("Hound", "bite")]
    [InlineData("Bird", "bite")]
    [InlineData("Mount", "bite")]
    [InlineData("MountFly", "bite")]
    [InlineData("Flybeast", "bite")]
    [InlineData("Bearbeast", "claw")]
    [InlineData("Giant", "crush")]
    [InlineData("Dragon", "whip")]
    [InlineData("Insect", "sting")]
    [InlineData("Human", "hit")]
    [InlineData("Undead", "hit")]
    public void ARace_GivesItsWord(string race, string word)
    {
        foreach (var mob in LoadBothWays(Mob($"\"Race\": \"{race}\"")))
        {
            Assert.Equal(word, mob.FirstBlow.DamageType.Name);
        }
    }

    /// <summary>One value at a time, and a written 0 is 0.</summary>
    [Fact]
    public void WhatIsWritten_LeavesTheRestToTheLevel()
    {
        foreach (var mob in LoadBothWays(Mob(Attacks("""{ "Type": "Bite", "Chance": 100, "DamageDice": "0d1+0" }"""))))
        {
            Assert.Equal([new MobAttack.Blow(100, DamageType.Bite, new Dice(0, 1, 0))], mob.Attacks);
            Assert.Equal(15, mob.Combat!.Hitroll);
        }

        foreach (var mob in LoadBothWays(Mob("\"Combat\": { \"Hitroll\": 0 }")))
        {
            Assert.Equal(0, mob.Combat!.Hitroll);
            Assert.Equal(new Dice(1, 15, 15), mob.FirstBlow.Dice);
        }
    }

    // ===== Skills and spells =====

    /// <summary>
    /// A spell's numbers aren't all dice, and none is a mistake. A skill with a blow's name is the skill, also one the
    /// game doesn't have yet.
    /// </summary>
    [Fact]
    public void SkillsAndSpells_AreKeptAsTheyAreWritten()
    {
        var written = Attacks(
            """{ "Skill": "circle-around", "Chance": 20 }""",
            """{ "Type": "Attack_28", "DamageType": 6, "Chance": 30, "DamageDice": "1d0+75" }""",
            """{ "Type": "Attack_299", "Chance": 40, "DamageDice": "whatever" }""",
            """{ "Skill": "claw", "Chance": 10 }""");

        foreach (var mob in LoadBothWays(Mob(written)))
        {
            Assert.Equal(
                [
                    new MobAttack.UseSkill(20, new SkillId(372)),
                    new MobAttack.CastSpell(30, new SpellId(28), new MobAttack.SpellNumbers(6, "1d0+75")),
                    new MobAttack.CastSpell(40, new SpellId(299), new MobAttack.SpellNumbers(null, "whatever")),
                    new MobAttack.UseSkill(10, new SkillId(384))
                ],
                mob.Attacks);
        }
    }

    // ===== Mistakes =====

    /// <summary>Each is one error at its file, mob and field; the other line, the mob and its zone load.</summary>
    [Theory]
    [InlineData("\"Type\": \"bit\"", "Type", "'bit' is not an attack (did you mean 'bite'?)")]
    [InlineData("\"Type\": \"Bludgeon\"", "Type", "'Bludgeon' is not an attack")]
    [InlineData("\"Type\": \"\"", "Type", "'' is not an attack")]
    [InlineData("\"Type\": 408", "Type", "408 is not an attack")]
    [InlineData("\"Type\": null", "Type", "null is not an attack")]
    [InlineData("\"Type\": \"Attack_408\"", "Type", "'Attack_408' is not an attack")]
    [InlineData("\"Type\": \"Attack_0\"", "Type", "'Attack_0' is not an attack")]
    [InlineData("\"Type\": \"Attack_372\"", "Type",
        "'Attack_372' is not an attack; a skill is written by its name, such as \"Skill\": \"circle-around\"")]
    [InlineData(null, "Type", "the attack has no type")]
    [InlineData("\"Type\": \"bite\", \"DamageDice\": \"6x20\"", "DamageDice", "'6x20' is not dice, such as \"6d20+30\"")]
    [InlineData("\"Type\": \"bite\", \"DamageDice\": null", "DamageDice", "null is not dice, such as \"6d20+30\"")]
    [InlineData("\"Type\": \"bite\", \"Chance\": -1", "Chance", "-1 is not a chance, such as 100")]
    [InlineData("\"Type\": \"bite\", \"Chance\": \"50\"", "Chance", "'50' is not a chance, such as 100")]
    public void AMistake_IsAnErrorAtItsField_AndOnlyThatLineIsLeftOut(string? wrong, string field, string message)
    {
        // The fields the case doesn't write are fine
        var line = string.Join(", ", new[]
        {
            wrong,
            wrong?.Contains("Chance") == true ? null : "\"Chance\": 50",
            wrong?.Contains("DamageDice") == true ? null : "\"DamageDice\": \"2d6\""
        }.OfType<string>());
        AssertOneMistake(
            line, field, field == "Type" ? MobAttackBinder.UnknownAttack : MobAttackBinder.MalformedAttack, message);
    }

    [Theory]
    [InlineData("\"Skill\": \"cirkle-around\", \"Chance\": 20", "Skill", MobAttackBinder.UnknownAttack,
        "'cirkle-around' is not a skill (did you mean 'circle-around'?)")]
    [InlineData("\"Skill\": 323, \"Chance\": 20", "Skill", MobAttackBinder.UnknownAttack, "323 is not a skill")]
    [InlineData("\"Skill\": null, \"Chance\": 20", "Skill", MobAttackBinder.UnknownAttack, "null is not a skill")]
    [InlineData("\"Skill\": \"kick\"", "Chance", MobAttackBinder.MalformedAttack,
        "nothing is not a chance, such as 100")]
    [InlineData("\"Skill\": \"claw\", \"Type\": \"claw\", \"Chance\": 20", "Skill", MobAttackBinder.MalformedAttack,
        "the attack has both a skill and a type; it is one of them")]
    public void AMistakeInASkillLine_IsAnErrorAtItsField_AndOnlyThatLineIsLeftOut(
        string line, string field, string category, string message) => AssertOneMistake(line, field, category, message);

    private void AssertOneMistake(string line, string field, string category, string message)
    {
        var troll = Mob(Attacks("""{ "Type": "claw", "Chance": 50, "DamageDice": "1d4" }""", $"{{ {line} }}"));

        foreach (var (file, mobs, findings) in LoadWithMistakes(troll))
        {
            var finding = Assert.Single(findings);
            Assert.Equal((ContentSeverity.Error, category), (finding.Severity, finding.Category));
            Assert.Equal($"{file}, mob 3098 (a troll), Attacks[1].{field}", finding.Location);
            Assert.StartsWith(message, finding.Message);
            Assert.Equal([new MobAttack.Blow(50, DamageType.Claw, new Dice(1, 4, 0))],
                mobs.Single(mob => mob.Id == 3098).Attacks);
            Assert.Contains(mobs, mob => mob.Id == 3099);
        }

        Assert.Equal(1, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"bite\"")]
    [InlineData("""{ "Type": "bite", "Chance": 100, "DamageDice": "1d4" }""")]
    public void AttacksThatAreNotAList_AreOneError_AndTheLevelDecides(string written)
    {
        foreach (var (file, mobs, findings) in LoadWithMistakes(Mob($"\"Attacks\": {written}")))
        {
            Assert.Equal(
                new ContentFinding(ContentSeverity.Error, MobAttackBinder.MalformedAttack,
                    $"{file}, mob 3098 (a troll), Attacks", "the attacks are not a list"),
                Assert.Single(findings));
            Assert.Empty(mobs.Single(mob => mob.Id == 3098).Attacks);
        }
    }

    // ===== The real content =====

    [Fact]
    public void EveryRealMob_LoadsWithoutAFinding_AndHasABlow()
    {
        var (_, mobs, _, _, findings) = ContentLoader.LoadFromZoneFiles(Zones);

        Assert.DoesNotContain(findings, finding =>
            finding.Category is MobAttackBinder.UnknownAttack or MobAttackBinder.MalformedAttack);
        Assert.NotEmpty(mobs);
        Assert.All(mobs, mob => Assert.True(
            mob.Attacks.Count == 0 || mob.Attacks.OfType<MobAttack.Blow>().Any(), $"mob {mob.Id}"));
    }

    /// <summary>The files themselves, since the server skips inactive zones.</summary>
    [Fact]
    public void EveryAttackInTheFiles_CanBeRead_AndNoBlowHasADamageTypeNumber()
    {
        var blows = 0;
        foreach (var file in Directory.GetFiles(Zones, "zone_*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (!document.RootElement.TryGetProperty("Mobs", out var mobs) || mobs.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var mob in mobs.EnumerateArray())
            {
                if (!mob.TryGetProperty("Attacks", out var attacks))
                {
                    continue;
                }

                foreach (var line in attacks.EnumerateArray())
                {
                    var name = $"{Path.GetFileName(file)}, mob {mob.GetProperty("Id")}: {line}";
                    var hasNumber = line.TryGetProperty("DamageType", out var number);
                    var hasDice = line.TryGetProperty("DamageDice", out var dice);
                    line.TryGetProperty("Type", out var type);
                    line.TryGetProperty("Skill", out var skill);
                    var attack = MobAttackBinder.Bind(
                        name, new WrittenAttack(type, line.GetProperty("Chance"), dice, number, skill), Skills.Names, []);
                    Assert.True(attack is not null, name);
                    if (attack is MobAttack.Blow)
                    {
                        blows++;
                    }

                    if (attack is not MobAttack.CastSpell)
                    {
                        Assert.False(hasNumber, name);
                    }

                    Assert.Equal((name, attack is not MobAttack.UseSkill), (name, hasDice));
                }
            }
        }

        Assert.NotEqual(0, blows);
    }

    // ===== The import =====

    [Fact]
    public async Task TheImport_WritesBlowsByName_AndTheFileLoadsAgain()
    {
        const string Records = """
            #1
            lion~
            a hungry lion~
            A hungry lion is here.
            ~
            ~
            1 0 0 0 0 S
            25 0 -5 6d6+500
            408 500 40 6d20+30 402 500 20 1d8 401 500 10 1d6 372 500 10 0d0+0 28 6 10 1d0+75 411 500 10 1d4 -1
            -1
            402 90 -1
            425 145000 8 8 1
            #99999
            $~

            """;
        var root = Directory.CreateTempSubdirectory("elitemud-legacy-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "wld")); // the importer's sign of a legacy world folder
            Directory.CreateDirectory(Path.Combine(root, "mob"));
            await File.WriteAllTextAsync(Path.Combine(root, "mob", "1.mob"), Records.ReplaceLineEndings("\n"));
            var output = Path.Combine(root, "out");
            await new LegacyContentImporter().ImportAsync(root, output, CancellationToken.None,
                new LegacyImportOptions(IncludeRooms: false, IncludeZones: false, IncludeObjects: false));

            using var document = JsonDocument.Parse(
                await File.ReadAllTextAsync(Path.Combine(output, "mobs", "mobs.json")));
            var lion = Assert.Single(document.RootElement.GetProperty("mobs").EnumerateArray().ToList());
            Assert.Equal(
                [
                    """{"Type":"bite","Chance":40,"DamageDice":"6d20+30"}""",
                    """{"Type":"stab","Chance":20,"DamageDice":"1d8"}""",
                    """{"Type":"pound","Chance":10,"DamageDice":"1d6"}""",
                    """{"Skill":"circle-around","Chance":10}""",
                    """{"Type":"Attack_28","DamageType":6,"Chance":10,"DamageDice":"1d0+75"}""",
                    """{"Type":"hit","Chance":10,"DamageDice":"1d4"}"""
                ],
                lion.GetProperty("Attacks").EnumerateArray()
                    .Select(attack => JsonSerializer.Serialize(attack).Replace("\\u002B", "+")));
            Assert.Equal("WeaponPierce",
                Assert.Single(lion.GetProperty("Resists").EnumerateArray().ToList()).GetProperty("Type").GetString());

            var (mobs, findings) = ContentLoader.LoadMobs(output, ByLevel, Skills);
            Assert.Empty(findings);
            var attacks = Assert.Single(mobs).Attacks;
            Assert.Equal(6, attacks.Count);
            Assert.Equal(new MobAttack.Blow(40, DamageType.Bite, new Dice(6, 20, 30)), attacks[0]);
            Assert.Equal(new MobAttack.UseSkill(10, new SkillId(372)), attacks[3]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The one mob, from a zone file and from content/mobs/mobs.json, neither with a finding.</summary>
    private MobDefinition[] LoadBothWays(string mob)
    {
        _zones.With([], [mob], []);
        var zones = ContentLoader.LoadFromZoneFiles(_zones.Zones, byLevel: ByLevel, mobSkills: Skills);
        var standalone = _zones.LoadStandaloneMobs(ByLevel, mob);
        Assert.Empty(zones.Findings);
        Assert.Empty(standalone.Findings);
        return [Assert.Single(zones.Mobs), Assert.Single(standalone.Mobs)];
    }

    /// <summary>That mob and a rat without mistakes, through both loaders.</summary>
    private (string File, IReadOnlyList<MobDefinition> Mobs, IReadOnlyList<ContentFinding> Findings)[] LoadWithMistakes(
        string mob)
    {
        _zones.With([], [mob, Rat], []);
        var zones = ContentLoader.LoadFromZoneFiles(_zones.Zones, byLevel: ByLevel, mobSkills: Skills);
        var standalone = _zones.LoadStandaloneMobs(ByLevel, mob, Rat);
        return
        [
            (ZoneFolder.File, zones.Mobs, zones.Findings),
            ("mobs/mobs.json", standalone.Mobs, standalone.Findings)
        ];
    }

    private static string Attacks(params string[] lines) => $"\"Attacks\": [ {string.Join(", ", lines)} ]";

    /// <param name="written">The fields its file has besides who it is and its level</param>
    private static string Mob(string written, int level = 30)
    {
        var rest = written.Length == 0 ? "" : $", {written}";
        return $$"""
            { "Id": 3098, "Name": "troll", "ShortDescription": "a troll", "Level": {{level}} {{rest}} }
            """;
    }
}
