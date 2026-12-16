using System.Text.Json.Nodes;
using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Effects;

/// <summary>
/// A kind of effect is its definition, its concrete effect, its handler and its result, added to the catalog in one
/// line. Casting, spells and the cast command know none of them.
/// </summary>
public sealed class EffectCatalogTests : IDisposable
{
    private const int Yard = 1;

    private readonly WorldState _world;
    private readonly string _content = Directory.CreateTempSubdirectory("elitemud-effects-").FullName;

    public EffectCatalogTests()
    {
        var rooms = new[] { new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()) };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    public void Dispose() => Directory.Delete(_content, recursive: true);

    /// <summary>Scenario 7: a spell made of a kind the game didn't have, cast from the content.</summary>
    [Fact]
    public async Task ASecondKindOfEffect_IsCast_AndItsResultIsKept()
    {
        using var game = new TestGame(
            _world, new FixedRandom(1), spells: Spells("""{"kind": "test-mark", "value": "return level"}"""),
            effects: catalog => catalog.Add(new MarkEffect(), new MarkHandler()));
        using var caster = game.Connect(new PlayerState(1, "Caster", Yard, level: 10, "cleric", "human", sex: 1));
        caster.Context.Player.SetSpell(new SpellId(998), 100);

        await game.Type(caster, "cast 'marking'");

        Assert.Equal(["Your marking marks you with 10."], caster.Lines());

        var spell = game.Service<SpellRegistry>().Find("marking")!;
        var result = game.Service<SpellCasting>().Help(spell, caster.Context.Player, caster.Context.Player);

        Assert.Equal(new Marked(10), Assert.IsType<EffectOutcome<Marked>>(result.Effect).Result);
    }

    [Fact]
    public void AKindAddedTwice_IsRefused()
    {
        var catalog = new EffectCatalog(new FormulaEvaluator()).Add(new MarkEffect(), new MarkHandler());

        var error = Assert.Throws<InvalidOperationException>(() => catalog.Add(new MarkEffect(), new MarkHandler()));
        Assert.Equal("Effect kind 'test-mark' is added twice.", error.Message);
    }

    [Fact]
    public void AnUnknownKind_IsToldEveryKindThereIs()
    {
        var catalog = GameEffects.Catalog(new FormulaEvaluator(), new EffectiveStats(RulesContent.Empty))
            .Add(new MarkEffect(), new MarkHandler());

        var binding = catalog.Bind(
            new SpellEffect("sparkle", [], "effects[0]"), new EffectOwner(AffectSource.Spell(new SpellId(999)), "meadow mend"));

        Assert.Null(binding.Effect);
        Assert.Equal(
            [
                new ContentProblem("effects[0].kind",
                    "effects[0] has unknown kind 'sparkle' (there is: heal, restores hit points, up to the target's " +
                    "maximum; apply_affect, gives the target bonuses to stats for a time, renewed by a recast; " +
                    "test-mark, marks the target with a number)")
            ],
            binding.Problems);
    }

    /// <summary>The content's spells and spell 998, marking, made of the effect given.</summary>
    private Dictionary<int, SpellMetadata> Spells(string effect)
    {
        var file = JsonNode.Parse(File.ReadAllText(
            Path.Combine(RealWorld.RepositoryRoot, "content", "spells", "spells.json")))!;
        file["spells"]!.AsArray().Add(JsonNode.Parse(
            $$"""{"id": 998, "name": "marking", "manaCost": 5, "targetType": "SingleAlly", "effects": [{{effect}}]}"""));
        Directory.CreateDirectory(Path.Combine(_content, "spells"));
        File.WriteAllText(Path.Combine(_content, "spells", "spells.json"), file.ToJsonString());
        return ContentLoader.LoadSpells(_content).ToDictionary();
    }
}
