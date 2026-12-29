using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Skills;

/// <summary>
/// The training in a class file, as a builder writes it (docs/intents/67-class-says-what-it-teaches.md): a mistake is
/// told at its place and stops the server, and a skill or spell that can't be used now is no mistake.
/// </summary>
public sealed class ClassTrainingTests : IDisposable
{
    private const string Kick = """{"skill": "kick", "minLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""";
    private const string Bless = """{"spell": "bless", "minLevel": 3, "maxProficiency": 95, "practiceFactor": 6}""";

    private readonly SkillContent _content = new();

    public void Dispose() => _content.Dispose();

    /// <summary>The ninja's training with one mistake: only that is told, with the file, the list, the row and the field.</summary>
    [Theory]
    // What it names
    [InlineData("skills", """{"skill": "bakstab", "minLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].skill is 'bakstab', but no skill has that slug")]
    [InlineData("skills", """{"skill": "Backstab", "minLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].skill is 'Backstab', but no skill has that slug")]
    [InlineData("skills", """{"skill": "armor", "minLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].skill is 'armor', which is a spell; it goes in training.spells")]
    [InlineData("spells", """{"spell": "backstab", "minLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.spells[1].spell is 'backstab', which is a skill; it goes in training.skills")]
    [InlineData("skills", Kick, "training.skills[1].skill is 'kick' a second time; training.skills[0] has it")]
    [InlineData("spells", Bless, "training.spells[1].spell is 'bless' a second time; training.spells[0] has it")]
    [InlineData("skills", """{"skill": 315, "minLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].skill is 315; it takes text")]
    [InlineData("skills", """{"skill": null, "minLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].skill is null; it takes the slug of a skill")]
    // A field missing
    [InlineData("spells", """{"minLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.spells[1].spell is missing; it takes the slug of a spell")]
    [InlineData("skills", """{"skill": "bash", "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].minLevel is missing; it takes a whole number, 1 or more")]
    [InlineData("skills", """{"skill": "bash", "minLevel": 1, "practiceFactor": 10}""",
        "training.skills[1].maxProficiency is missing; it takes a whole number from 1 to 100")]
    [InlineData("skills", """{"skill": "bash", "minLevel": 1, "maxProficiency": 95}""",
        "training.skills[1].practiceFactor is missing; it takes a whole number, 1 or more")]
    // A field too many, or twice
    [InlineData("skills", """{"skill": "bash", "minLevel": 1, "maxProficiency": 95, "practiceFactor": 10, "difficulty": 10}""",
        "training.skills[1].difficulty isn't a field of a row of training.skills")]
    [InlineData("skills", """{"skill": "bash", "minLevel": 1, "MinLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].minLevel is written twice; JSON readers disagree on which counts, so neither does")]
    [InlineData("skills", """{"skill": "bash", "minLevel": 1, "minLevel": 1, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].minLevel is written twice; JSON readers disagree on which counts, so neither does")]
    // A value of another type
    [InlineData("skills", """{"skill": "bash", "minLevel": "1", "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].minLevel is text; it takes a whole number")]
    [InlineData("skills", """{"skill": "bash", "minLevel": null, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].minLevel is null; it takes a whole number")]
    [InlineData("skills", """{"skill": "bash", "minLevel": 1, "maxProficiency": 9.5, "practiceFactor": 10}""",
        "training.skills[1].maxProficiency is 9.5; it takes a whole number")]
    [InlineData("skills", "5",
        "training.skills[1] is 5; it takes an object with skill, minLevel, maxProficiency and practiceFactor")]
    // A number out of bounds, the field in another case told as written
    [InlineData("skills", """{"skill": "bash", "minLevel": 0, "maxProficiency": 95, "practiceFactor": 10}""",
        "training.skills[1].minLevel is 0; it takes a whole number, 1 or more")]
    [InlineData("skills", """{"skill": "bash", "minLevel": 1, "maxProficiency": 0, "practiceFactor": 10}""",
        "training.skills[1].maxProficiency is 0; it takes a whole number from 1 to 100")]
    [InlineData("spells", """{"spell": "armor", "minLevel": 1, "MaxProficiency": 101, "practiceFactor": 10}""",
        "training.spells[1].MaxProficiency is 101; it takes a whole number from 1 to 100")]
    [InlineData("skills", """{"skill": "bash", "minLevel": 1, "maxProficiency": 95, "practiceFactor": 0}""",
        "training.skills[1].practiceFactor is 0; it takes a whole number, 1 or more")]
    public void AMistakeInARow_IsToldAtItsPlace(string list, string row, string why)
    {
        var (skills, spells) = list == "skills" ? ($"{Kick}, {row}", Bless) : (Kick, $"{Bless}, {row}");

        Assert.Equal([$"classes/ninja.json: {why}"],
            Errors($$"""{"skills": [{{skills}}], "spells": [{{spells}}]}"""));
    }

    [Theory]
    [InlineData("null", "training is null; it takes an object with skills and spells")]
    [InlineData("[]", "training is a list; it takes an object with skills and spells")]
    [InlineData("""{"skills": {}, "spells": []}""", "training.skills is an object; it takes a list of skills")]
    [InlineData("""{"skills": [], "spells": null}""", "training.spells is null; it takes a list of spells")]
    [InlineData("""{"skils": [], "spells": []}""", "training.skils isn't a field of training")]
    public void TrainingThatIsNotTwoLists_IsToldAtItsPlace(string training, string why) =>
        Assert.Equal([$"classes/ninja.json: {why}"], Errors(training));

    /// <summary>Two mistakes in two files: --validate tells both, and the server doesn't start.</summary>
    [Fact]
    public void AMistake_StopsTheServer_AndValidateTellsIt()
    {
        var content = _content.Folder(SkillTree.Shipped());
        ClassFiles.Edit(content, "ninja", ninja => ninja["training"]!["skills"]![0]!["skill"] = "bakstab");
        ClassFiles.Edit(content, "wizard", wizard => wizard["training"]!["spells"]![2]!["maxProficiency"] = 101);
        string[] mistakes =
        [
            "classes/ninja.json: training.skills[0].skill is 'bakstab', but no skill has that slug",
            "classes/wizard.json: training.spells[2].maxProficiency is 101; it takes a whole number from 1 to 100"
        ];

        var output = new StringWriter();
        Assert.Equal(2, ServerBootstrap.ValidateContent(content, output));
        Assert.Equal(mistakes.Select(mistake => $"Error\tBroken rules content\t{mistake}"),
            output.ToString().Split(Environment.NewLine).Where(line => line.StartsWith("Error\t")));

        var stopped = Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.CreateServer(0, content));
        Assert.All(mistakes, mistake => Assert.Contains(mistake, stopped.Message));
    }

    /// <summary>
    /// A row for a skill that is planned, turned off, or left out for a mistake in its own file is no mistake of the
    /// class, and the class still teaches it.
    /// </summary>
    [Fact]
    public void ASkillThatCantBeUsedNow_IsNoMistake()
    {
        var skills = SkillTree.Shipped();
        skills.Skill(333)["status"] = "disabled";
        skills.Skill(323)["waitStateRounds"] = "three";
        var content = _content.Folder(skills);
        ClassFiles.Train(content, "monk", $$"""
            {"skills": [
              {{Kick}},
              {"skill": "track", "minLevel": 2, "maxProficiency": 80, "practiceFactor": 3},
              {"skill": "tumble", "minLevel": 4, "maxProficiency": 100, "practiceFactor": 1}
            ]}
            """);

        var rules = SkillContent.Check(content);

        Assert.Equal<Taught>(
            [
                new Taught(new SkillId(323), 1, 95, 10), new Taught(new SkillId(333), 2, 80, 3),
                new Taught(new SkillId(338), 4, 100, 1)
            ],
            rules.Rules.Classes["monk"].Training);
        Assert.False(rules.SkillRegistry.IsAvailable(new SkillId(323)));
    }

    /// <summary>
    /// A skill and a spell file of another version are left out, and told. The classes that teach them aren't wrong, so
    /// the server starts.
    /// </summary>
    [Fact]
    public void AnAbilityFileOfAnotherVersion_IsToldThere_AndNotAtTheClasses()
    {
        var skills = SkillTree.Shipped();
        skills.Skill(315)["version"] = 99;
        var spells = SpellTree.Shipped();
        spells.Spell(3)["version"] = 99;

        var rules = ServerBootstrap.BuildRules(_content.Folder(skills, zones: false, spells: spells));

        ServerBootstrap.StopOnBrokenRules(rules);
        Assert.Empty(rules.LoadErrors);
        Assert.Single(rules.SkillFindings, finding => finding.Id == 315);
        Assert.Single(rules.SpellFindings, finding => finding.Id == 3);
        Assert.Contains(rules.Rules.Classes["ninja"].Training, taught => taught.Ability.Equals(new SkillId(315)));
        Assert.Contains(rules.Rules.Classes["cleric"].Training, taught => taught.Ability.Equals(new SpellId(3)));
    }

    /// <summary>A file of another version with kick's slug and a number of its own doesn't take kick from the classes.</summary>
    [Fact]
    public void AFileOfAnotherVersion_WithTheSlugOfAnAbility_TakesNoTraining()
    {
        var skills = SkillTree.Shipped();
        var copy = skills.Copy(323, "old-kick.json", 9323, "Old Kick");
        copy["slug"] = "kick";
        copy["version"] = 99;

        var rules = ServerBootstrap.BuildRules(_content.Folder(skills, zones: false));

        ServerBootstrap.StopOnBrokenRules(rules);
        Assert.Contains(rules.Rules.Classes["warrior"].Training, taught => taught.Ability.Equals(new SkillId(323)));
    }

    /// <summary>A field written twice, in any case, would lose the first: the file is told, and the server doesn't start.</summary>
    [Theory]
    [InlineData("training")]
    [InlineData("Training")]
    public void TrainingWrittenTwice_StopsTheServer_AndValidateTellsIt(string again)
    {
        var content = _content.Folder(SkillTree.Shipped());
        ClassFiles.Edit(content, "ninja", _ => { });
        var ninja = Path.Combine(content, "classes", "ninja.json");
        File.WriteAllText(ninja, File.ReadAllText(ninja).TrimEnd()[..^1] + $", \"{again}\": {{\"skills\": []}}}}");

        var output = new StringWriter();
        ServerBootstrap.ValidateContent(content, output);
        Assert.Contains(output.ToString().Split(Environment.NewLine), line =>
            line.StartsWith("Error\tBroken rules content\tclasses/ninja.json: ") &&
            line.Contains("'training'", StringComparison.OrdinalIgnoreCase));

        var stopped = Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.CreateServer(0, content));
        Assert.Contains("classes/ninja.json: ", stopped.Message);
    }

    [Fact]
    public void AClassWithoutTraining_LearnsNothing()
    {
        var content = _content.Folder(SkillTree.Shipped());
        ClassFiles.Edit(content, "monk", monk => monk.Remove("training"));

        Assert.Empty(SkillContent.Check(content).Rules.Classes["monk"].Training);
    }

    /// <summary>What is wrong with the class files when the ninja's has that training.</summary>
    private IReadOnlyList<string> Errors(string training)
    {
        var content = _content.Folder(SkillTree.Shipped(), zones: false);
        ClassFiles.Train(content, "ninja", training);
        return ServerBootstrap.BuildRules(content).LoadErrors;
    }
}
