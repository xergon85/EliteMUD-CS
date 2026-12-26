using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>
/// What a mob is, for both loaders: what its file says, and the rest from its level (<see cref="MobByLevel"/>).
/// </summary>
internal static partial class ContentLoader
{
    /// <summary>
    /// What is normal for a mob of each level, by that content's rules. Mistakes in the rules are reported where the
    /// rules themselves are loaded; a folder without them makes the experience 0.
    /// </summary>
    public static MobByLevel MobsByLevel(string contentRoot) =>
        new(RulesContentLoader.Load(contentRoot).Rules.Progression.MobXpCurve);

    /// <summary>What is written wins, one value at a time, a 0 too. Hit dice that can't be read count as not written.</summary>
    private static MobNumbers ReadNumbers(
        MobContent mob, string source, MobByLevel byLevel, List<ContentFinding> findings)
    {
        var normal = byLevel.For(mob.Level);
        var hitDice = HitDiceBinder.Bind(
            $"{source}, mob {mob.Id} ({mob.ShortDescription}), Resources.HitDice",
            mob.Resources?.HitDice ?? default,
            findings);
        return new MobNumbers(
            hitDice ?? normal.HitDice,
            mob.Combat?.Armor ?? normal.ArmorClass,
            mob.Experience ?? normal.Experience,
            new StatBlock(
                mob.Stats?.Strength ?? normal.Stats.Strength,
                mob.Stats?.Dexterity ?? normal.Stats.Dexterity,
                mob.Stats?.Intelligence ?? normal.Stats.Intelligence,
                mob.Stats?.Wisdom ?? normal.Stats.Wisdom,
                mob.Stats?.Constitution ?? normal.Stats.Constitution,
                mob.Stats?.Charisma ?? normal.Stats.Charisma));
    }
}
