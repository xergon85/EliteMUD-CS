using System.Text.Json;
using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>
/// What a mob is and how it attacks, for both loaders: what its file says, and the rest from its level
/// (<see cref="MobByLevel"/>).
/// </summary>
internal static partial class ContentLoader
{
    /// <summary>
    /// What is normal for a mob of each level, by that content's rules. Mistakes in the rules are reported where the
    /// rules themselves are loaded; a folder without them makes the experience 0.
    /// </summary>
    public static MobByLevel MobsByLevel(string contentRoot) =>
        new(RulesContentLoader.Load(contentRoot).Rules.Progression.MobXpCurve);

    /// <summary>
    /// What is written wins, one value at a time, a 0 too. Hit dice and gold that can't be read count as not written.
    /// </summary>
    private static MobNumbers ReadNumbers(
        MobContent mob, string source, MobByLevel byLevel, List<ContentFinding> findings)
    {
        var normal = byLevel.For(mob.Level);
        var hitDice = HitDiceBinder.Bind(
            $"{source}, mob {mob.Id} ({mob.ShortDescription}), Resources.HitDice",
            mob.Resources?.HitDice ?? default,
            findings);
        var gold = GoldBinder.Bind($"{source}, mob {mob.Id} ({mob.ShortDescription}), Gold", mob.Gold, findings);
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
                mob.Stats?.Charisma ?? normal.Stats.Charisma),
            mob.Combat?.Hitroll ?? normal.Hitroll,
            gold ?? normal.Gold);
    }

    /// <summary>
    /// How a mob aims. The damage bonus is only what its file says: the one from its level is in its blow's dice.
    /// </summary>
    private static MobCombat CombatOf(MobContent mob, MobNumbers numbers) =>
        new(numbers.Hitroll, mob.Combat?.Damroll ?? 0);

    /// <summary>Neutral when nothing is written, or something that is no sex.</summary>
    private static Sex ReadSex(MobContent mob, string source, List<ContentFinding> findings) =>
        SexBinder.Bind($"{source}, mob {mob.Id} ({mob.ShortDescription}), Sex", mob.Sex, findings);

    /// <summary>
    /// The mob's list of attacks, without the lines that have a mistake. Empty when nothing is written: its level and
    /// race then decide (<see cref="MobDefinition.FirstBlow"/>).
    /// </summary>
    private static List<MobAttack> ReadAttacks(
        MobContent mob, string source, SkillNames skills, List<ContentFinding> findings)
    {
        var attacks = new List<MobAttack>();
        var location = $"{source}, mob {mob.Id} ({mob.ShortDescription}), Attacks";
        if (mob.Attacks.ValueKind == JsonValueKind.Undefined)
        {
            return attacks;
        }

        if (mob.Attacks.ValueKind != JsonValueKind.Array)
        {
            findings.Add(new ContentFinding(ContentSeverity.Error, MobAttackBinder.MalformedAttack, location,
                "the attacks are not a list"));
            return attacks;
        }

        foreach (var (index, line) in mob.Attacks.EnumerateArray().Index())
        {
            var written = new WrittenAttack(
                Field(line, "Type"), Field(line, "Chance"), Field(line, "DamageDice"), Field(line, "DamageType"),
                Field(line, "Skill"));
            if (MobAttackBinder.Bind($"{location}[{index}]", written, skills, findings) is { } attack)
            {
                attacks.Add(attack);
            }
        }

        return attacks;
    }

    /// <summary>The skills the mob may use instead of a blow, without those that have a mistake.</summary>
    private static IReadOnlyList<Trigger> ReadTriggers(
        MobContent mob, string source, SkillNames skills, List<ContentFinding> findings) =>
        mob.Triggers.ValueKind == JsonValueKind.Undefined
            ? []
            : MobTriggerBinder.Bind(
                $"{source}, mob {mob.Id} ({mob.ShortDescription}), Triggers", mob.Triggers, skills, findings);
}
