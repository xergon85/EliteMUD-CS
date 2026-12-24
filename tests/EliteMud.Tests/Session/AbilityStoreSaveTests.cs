using EliteMud.Application.Session;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Session;

/// <summary>One store for skills and spells changes nothing in a save, which has fields for each.</summary>
public sealed class AbilityStoreSaveTests : IDisposable
{
    private readonly BuffFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    /// <summary>
    /// Thor knows Track and Magic Missile, one of them under its old name in each field, beside an ability the content
    /// doesn't define and one that is no ability. Known ones are written first, in the order they were, then the rest.
    /// </summary>
    [Fact]
    public void LoadingAndSaving_WritesTheFieldsAsBefore()
    {
        var thor = BuffFixture.Character(null);
        thor.Skills = """{"FireBreath":20,"Track":75,"999":50}""";
        thor.LastSkillgainTimes =
            """{"FireBreath":"2025-12-24T18:00:00+01:00","333":"2026-01-23T12:34:56Z"}""";
        thor.Spells = """{"998":10,"Fireball":30,"MagicMissile":40}""";
        thor.LastSpellgainTimes =
            """{"MagicMissile":"2026-01-23T12:34:57Z","Fireball":"2025-12-24T18:00:00+01:00"}""";

        for (var visit = 0; visit < 2; visit++)
        {
            CharacterMapper.UpdateCharacterFromPlayerState(thor, Load(thor));

            Assert.Equal("""{"333":75,"999":50,"FireBreath":20}""", thor.Skills);
            Assert.Equal("""{"333":"2026-01-23T12:34:56Z","FireBreath":"2025-12-24T18:00:00+01:00"}""",
                thor.LastSkillgainTimes);
            Assert.Equal("""{"998":10,"32":40,"Fireball":30}""", thor.Spells);
            Assert.Equal("""{"32":"2026-01-23T12:34:57Z","Fireball":"2025-12-24T18:00:00+01:00"}""",
                thor.LastSpellgainTimes);
        }
    }

    [Fact]
    public void SkillAndSpell333_AreSavedAndLoadedSeparately_EachFieldInItsOwnOrder()
    {
        var skillTime = new DateTime(2026, 1, 23, 12, 34, 56, DateTimeKind.Utc);
        var spellTime = skillTime.AddDays(1);
        var saved = BuffFixture.Character(null);
        var player = Load(saved);
        player.SetProficiency(new SpellId(333), 40);
        player.SetProficiency(new SkillId(333), 75);
        player.SetProficiency(new SpellId(1), 12);
        player.SetProficiency(new SkillId(304), 0);
        player.Abilities.SetImprovedAt(new SkillId(333), skillTime);
        player.Abilities.SetImprovedAt(new SpellId(333), spellTime);

        CharacterMapper.UpdateCharacterFromPlayerState(saved, player);
        var loaded = Load(saved);

        Assert.Equal("""{"333":75,"304":0}""", saved.Skills);
        Assert.Equal("""{"333":40,"1":12}""", saved.Spells);
        Assert.Equal("""{"333":"2026-01-23T12:34:56Z"}""", saved.LastSkillgainTimes);
        Assert.Equal("""{"333":"2026-01-24T12:34:56Z"}""", saved.LastSpellgainTimes);
        Assert.Equal(75, loaded.GetProficiency(new SkillId(333)));
        Assert.Equal(40, loaded.GetProficiency(new SpellId(333)));
        Assert.Equal(skillTime, loaded.Abilities.ImprovedAt[new SkillId(333)]);
        Assert.Equal(spellTime, loaded.Abilities.ImprovedAt[new SpellId(333)]);
    }

    private PlayerState Load(Character character) => CharacterMapper.ToPlayerState(
        character, 1, _fixture.World, TestAffects.Definitions, NullLogger.Instance);
}
