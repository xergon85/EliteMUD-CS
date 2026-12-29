using System.Text.Json.Nodes;
using EliteMud.Application;
using EliteMud.Application.Effects;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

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
        using var caster = game.Connect(new PlayerState(1, "Caster", Yard, level: 10, "cleric", "human", sex: Sex.Male));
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

    /// <summary>
    /// A list of stats given to the catalog didn't pass the generator, so the catalog refuses the word for no save too.
    /// </summary>
    [Fact]
    public void AStatCalledNone_IsRefused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new EffectCatalog(
            new FormulaEvaluator(), [.. StatCatalog.All, new SavingThrowInfo<SavingMental>(SavingThrowField.NoSave)]));

        Assert.Equal("A stat effects can name has the key 'none', which content writes for no saving throw.", error.Message);
        _ = new EffectCatalog(new FormulaEvaluator(), [.. StatCatalog.All, new SavingThrowInfo<SavingMental>("none_shall_pass")]);
    }

    [Fact]
    public void AnUnknownKind_IsToldEveryKindThereIs()
    {
        var catalog = GameEffects.Catalog(new FormulaEvaluator(), new EffectiveStats(RulesContent.Empty), NoCombat.Here)
            .Add(new MarkEffect(), new MarkHandler());

        var binding = catalog.Bind(
            new SpellEffect("sparkle", [], "effects[0]"), new EffectOwner(AffectSource.Spell(new SpellId(999)), "meadow mend"));

        Assert.Null(binding.Effect);
        Assert.Equal(
            [
                new ContentProblem("effects[0].kind",
                    "effects[0] has unknown kind 'sparkle' (there is: heal, restores hit points, up to the target's " +
                    "maximum; damage, takes hit points away from an enemy who doesn't resist it; apply_affect, gives the target bonuses to stats for a time, renewed by a recast; " +
                    "fall, puts the attacker or the victim on the ground; wait, makes the victim wait, and lose as many passes of the round; " +
                    "weapon_damage, hurts an enemy as a blow with the attacker's weapon does, times a number; " +
                    "use_skill, uses another skill on the same enemy, with its own rolls, damage and texts; " +
                    "disarm, knocks what the victim wields to the floor; " +
                    "afflict, gives an enemy who doesn't resist it an affect that has a file of its own; " +
                    "test-mark, marks the target with a number)")
            ],
            binding.Problems);
    }

    /// <summary>The content's spells and spell 998, marking, made of the effect given.</summary>
    private Dictionary<int, SpellMetadata> Spells(string effect)
    {
        var spells = SpellTree.Shipped();
        spells.Add("marking.json", JsonNode.Parse(
            $$"""{"version": 1, "id": 998, "slug": "marking", "status": "active", "name": "marking", "manaCost": 5, "targetType": "SingleAlly", "effects": [{{effect}}]}""")!.AsObject());
        return ContentLoader.LoadSpells(spells.WriteTo(_content)).ToDictionary();
    }
}
