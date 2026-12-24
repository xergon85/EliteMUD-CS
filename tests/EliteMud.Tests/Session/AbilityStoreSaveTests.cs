using EliteMud.Application.Session;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Session;

/// <summary>One store holds skills and spells, and a save keeps them apart.</summary>
public sealed class AbilityStoreSaveTests : IDisposable
{
    private readonly BuffFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void SkillAndSpell333_AreSavedAndLoadedSeparately()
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

        Assert.Equal(
            "skill 304 0%, skill 333 75% 2026-01-23 12:34:56, spell 1 12%, spell 333 40% 2026-01-24 12:34:56",
            saved.AbilityRows());
        Assert.Equal(75, loaded.GetProficiency(new SkillId(333)));
        Assert.Equal(40, loaded.GetProficiency(new SpellId(333)));
        Assert.Equal(skillTime, loaded.Abilities.ImprovedAt[new SkillId(333)]);
        Assert.Equal(spellTime, loaded.Abilities.ImprovedAt[new SpellId(333)]);
    }

    private PlayerState Load(Character character) => CharacterMapper.ToPlayerState(
        character, 1, _fixture.World, TestAffects.Definitions, NullLogger.Instance);
}
