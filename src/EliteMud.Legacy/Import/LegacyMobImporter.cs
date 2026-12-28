using System.Collections.Generic;
using System.Linq;
using EliteMud.Game;

namespace EliteMud.Legacy.Import;

internal static class LegacyMobImporter
{
    private const int TailLash = 377;
    private const int Claw = 384;
    private const int Pounce = 385;

    public static List<MobContent> Load(
        IReadOnlyList<LegacySourceFile> files,
        LegacyImportLog log,
        CancellationToken cancellationToken)
    {
        var mobs = new LegacyRecordSet<MobContent>("mob", log);
        foreach (var source in files)
        {
            var file = source.Path;
            using var reader = LegacyImportUtilities.CreateReader(file);
            var parser = new LegacyImportParser(reader);
            var iterations = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (iterations++ > LegacyImportConstants.MaxIterations)
                {
                    throw new InvalidOperationException($"Mob import exceeded safe iteration limit in {file}.");
                }

                var token = parser.ReadToken();
                if (token is null)
                {
                    break;
                }

                // Legacy end-of-file marker; some files write it as "$~"
                if (token.StartsWith('$'))
                {
                    break;
                }

                if (!token.StartsWith('#'))
                {
                    log.Warn("Stray text", source.Name, $"ignored '{token}' between mob records");
                    continue;
                }

                var vnum = LegacyImportLookup.ParseInt(token[1..]);
                if (vnum >= 99999)
                {
                    break;
                }

                var name = parser.ReadTildeString();
                var shortDesc = parser.ReadTildeString();
                var longDesc = parser.ReadTildeString();
                var description = parser.ReadTildeString();

                var race = parser.ReadNumber();
                var mobClass = parser.ReadNumber();
                var flags = parser.ReadNumber();
                var affects = parser.ReadNumber();
                var alignment = parser.ReadNumber();

                var format = parser.ReadToken();
                if (format is null)
                {
                    break;
                }

                var mob = new MobContent
                {
                    Id = vnum,
                    Name = name,
                    ShortDescription = shortDesc,
                    LongDescription = longDesc,
                    Description = description,
                    Level = 1,
                    Race = LegacyImportLookup.MobRaceFromIndex(race),
                    Class = LegacyImportLookup.MobClassFromIndex(mobClass),
                    Flags = LegacyImportLookup.MobFlags(flags),
                    Affects = LegacyImportLookup.AffectFlags(affects),
                    Alignment = alignment,
                    DefaultPosition = "Standing",
                    Sex = "Neutral",
                    Programs = new List<string>()
                };

                var mobSource = $"{source.Name} #{vnum}";
                ParseMobBody(parser, mob, format, log, mobSource);
                ParseMobExtensions(parser, mob, log, mobSource);
                mobs.Add(vnum, mob, source);
            }
        }

        return mobs.ToList();
    }

    private static void ParseMobBody(
        LegacyImportParser parser, MobContent mob, string format, LegacyImportLog log, string source)
    {
        if (string.Equals(format, "S", StringComparison.OrdinalIgnoreCase))
        {
            ParseSimpleMob(parser, mob, log, source);
            return;
        }

        if (string.Equals(format, "A", StringComparison.OrdinalIgnoreCase))
        {
            ParseAutoMob(parser, mob);
            return;
        }

        parser.PushToken(format);
        ParseLegacyMob(parser, mob, log, source);
    }

    /// <summary>Everything but the abilities, which legacy works out from the level (db.c:1249).</summary>
    private static void ParseSimpleMob(LegacyImportParser parser, MobContent mob, LegacyImportLog log, string source)
    {
        var level = parser.ReadNumber();
        var hitrollBase = parser.ReadNumber();
        var armorBase = parser.ReadNumber();
        var hitDice = parser.ReadDiceString();

        mob.Level = level;
        mob.Combat = new MobCombatContent(armorBase * 10, 20 - hitrollBase, 0);
        mob.Resources = new MobResourceContent(hitDice, 100 + level * 10, 80 + level * 15);

        ParseAttacks(parser, mob, log, source);
        ParseSkills(parser, mob, log, source);
        ParseResists(parser, mob, log, source);

        mob.Gold = parser.ReadNumber();
        mob.Experience = parser.ReadNumber();
        parser.ReadNumber();
        mob.DefaultPosition = LegacyImportLookup.PositionFromIndex(parser.ReadNumber());
        mob.Sex = LegacyImportLookup.SexFromIndex(parser.ReadNumber());
    }

    /// <summary>
    /// The file says only level and sex. The rest comes from the level (db.c:1276), which the game works out when it
    /// loads the mob, so none of it is written.
    /// </summary>
    private static void ParseAutoMob(LegacyImportParser parser, MobContent mob)
    {
        var level = parser.ReadNumber();
        var sex = parser.ReadNumber();

        mob.Level = level;
        mob.Sex = LegacyImportLookup.SexFromIndex(sex);
        mob.DefaultPosition = "Standing";
    }

    private static void ParseLegacyMob(LegacyImportParser parser, MobContent mob, LegacyImportLog log, string source)
    {
        var strength = parser.ReadNumber();
        var intelligence = parser.ReadNumber();
        var wisdom = parser.ReadNumber();
        var dexterity = parser.ReadNumber();
        var constitution = parser.ReadNumber();
        var charisma = parser.ReadNumber();

        parser.ReadNumber();
        parser.ReadNumber();
        var armor = parser.ReadNumber();
        var maxMana = parser.ReadNumber();
        var maxMove = parser.ReadNumber();
        var gold = parser.ReadNumber();
        var experience = parser.ReadNumber();
        parser.ReadNumber();
        var defaultPosition = parser.ReadNumber();
        var sex = parser.ReadNumber();
        var level = parser.ReadNumber();
        parser.ReadNumber();
        parser.ReadNumber();
        parser.ReadNumber();

        parser.ReadNumber();
        parser.ReadNumber();
        parser.ReadNumber();

        // Legacy reads five saves here (db.c:1596) and then sets every mob's to its defaults (db.c:1668)
        var saves = Enumerable.Range(0, 5).Select(_ => parser.ReadNumber()).ToList();
        log.Info("Mob saves", source, $"old-format saves {string.Join(' ', saves)} dropped, as legacy does");

        mob.Level = level;
        mob.Stats = new StatContent(strength, dexterity, intelligence, wisdom, constitution, charisma);
        mob.Resources = new MobResourceContent(HitDice: null, maxMana, maxMove);
        mob.Combat = new MobCombatContent(armor * 10, 0, 0);
        mob.Gold = gold;
        mob.Experience = experience;
        mob.DefaultPosition = LegacyImportLookup.PositionFromIndex(defaultPosition);
        mob.Sex = LegacyImportLookup.SexFromIndex(sex);

        ParseAttacks(parser, mob, log, source);
        ParseSkills(parser, mob, log, source);
        ParseResists(parser, mob, log, source);
    }

    /// <summary>
    /// Blows, skills and spells (load_mobiles, db.c:1480), each a number, a damage type, a chance and dice, until -1. A
    /// skill becomes a trigger, with only its chance: legacy never reads the rest. Claw is an ordinary blow there, with the
    /// dice of the mob's first one, wherever in the list it stands (hit(), fight.c:1300).
    /// </summary>
    private static void ParseAttacks(LegacyImportParser parser, MobContent mob, LegacyImportLog log, string source)
    {
        var attacks = new List<MobAttackContent>();
        var claws = new List<int>(); // where in the attacks they are, to get their dice when all are read
        string? firstDice = null;
        mob.Attacks = attacks;
        var token = parser.ReadToken();
        if (token is null)
        {
            return;
        }

        var attackType = LegacyImportLookup.ParseInt(token);
        var iterations = 0;
        while (attackType != -1 && iterations++ < LegacyImportConstants.MaxIterations)
        {
            var damageType = parser.ReadNumber();
            var chance = parser.ReadNumber();
            var damageDice = parser.ReadDiceString();

            if (attackType == Claw)
            {
                claws.Add(attacks.Count);
                attacks.Add(new MobAttackContent(DamageType.Claw.Name, DamageType: null, chance, DamageDice: null));
            }
            else if (LegacyImportLookup.SkillFromIndex(attackType) is { } skill)
            {
                AddTrigger(mob, attackType, skill, chance, log, source);
            }
            else
            {
                var blow = LegacyImportLookup.BlowFromIndex(attackType);
                if (blow is null && attackType is not (>= 1 and < 300))
                {
                    blow = DamageType.Hit;
                    log.Warn("Mob attacks", source, $"{attackType}: no such attack; written as '{blow.Name}'");
                }

                if (blow is not null)
                {
                    firstDice ??= damageDice;
                }

                attacks.Add(blow is not null
                    ? new MobAttackContent(blow.Name, DamageType: null, chance, damageDice)
                    : new MobAttackContent($"Attack_{attackType}", damageType, chance, damageDice));
            }

            var nextToken = parser.ReadToken();
            if (nextToken is null)
            {
                break;
            }

            attackType = LegacyImportLookup.ParseInt(nextToken);
        }

        foreach (var claw in claws)
        {
            attacks[claw] = attacks[claw] with { DamageDice = firstDice ?? DiceByLevel(mob) };
        }
    }

    /// <summary>What a mob without a blow of its own strikes with.</summary>
    private static string DiceByLevel(MobContent mob)
    {
        var dice = MobByLevel.Blow(mob.Level, mob.Race).Dice;
        return $"{dice.Count}d{dice.Sides}+{dice.Bonus}";
    }

    /// <summary>
    /// The four skills legacy lets a mob use from its attack list (hit(), fight.c:1300-1352): kick, bash, disarm and
    /// circle. Any other is an ordinary blow there, told by that skill's texts, which no blow here has, so it is left out.
    /// One written twice gets both chances.
    /// </summary>
    private static void AddTrigger(
        MobContent mob, int number, string skill, int chance, LegacyImportLog log, string source)
    {
        if (number is not (323 or 324 or 345 or 372))
        {
            log.Info("Mob triggers", source,
                $"{skill} {chance} left out of the attacks: in legacy it is an ordinary blow with that skill's texts");
            return;
        }

        mob.Triggers ??= [];
        var total = (long)mob.Triggers.GetValueOrDefault(skill) + chance;
        var written = (int)Math.Clamp(total, 0, 100);
        if (written != total)
        {
            log.Warn("Mob triggers", source, $"{skill} {total} is no chance; written as {written}");
        }

        mob.Triggers[skill] = written;
    }

    /// <summary>
    /// The skills the mob has besides its class's (load_mobiles, db.c:1504): a number and a percent, until -1. The percent
    /// can be LVL, LVL2 or LVL3, as in <see cref="ParseResists"/>. Claw, pounce and tail lash are left out: legacy asks a
    /// mob's race for them, and not whether it knows them, so they do nothing for the mobs that have them.
    /// </summary>
    private static void ParseSkills(LegacyImportParser parser, MobContent mob, LegacyImportLog log, string source)
    {
        var token = parser.ReadToken();
        if (token is null)
        {
            return;
        }

        var skillType = LegacyImportLookup.ParseInt(token);
        if (skillType == -1)
        {
            return;
        }

        var skills = new Dictionary<string, object>();
        var iterations = 0;
        while (skillType != -1 && iterations++ < LegacyImportConstants.MaxIterations)
        {
            var percentage = parser.ReadNumber();
            var skill = LegacyImportLookup.SkillFromIndex(skillType);
            if (skillType is TailLash or Claw or Pounce)
            {
                log.Info("Mob skills", source, $"{skill} {percentage} left out: legacy does nothing with it for a mob");
            }
            else if (skill is not null)
            {
                skills[skill] = SkillPercent(skill, percentage, log, source);
            }
            else
            {
                log.Warn("Mob skills", source, $"skipped {skillType} {percentage}: legacy has no skill with that number");
            }

            var nextToken = parser.ReadToken();
            if (nextToken is null)
            {
                break;
            }

            skillType = LegacyImportLookup.ParseInt(nextToken);
        }

        mob.Skills = skills.Count > 0 ? skills : null;
    }

    private static object SkillPercent(string skill, int percent, LegacyImportLog log, string source)
    {
        switch (percent)
        {
            case >= 0 and <= 100:
                return percent;
            case -101:
                return "Level";
            case -102:
                return "Level2";
            case -103:
                return "Level3";
            default:
                var written = percent > 100 ? 100 : 0;
                log.Warn("Mob skills", source, $"{skill} {percent} is no percent; written as {written}");
                return written;
        }
    }

    /// <summary>
    /// The resistance list (db.c:1644): a type and a percent, until -1. The percent is -100 to 100, or LVL, LVL2 or LVL3
    /// (-101 to -103), the mob's level once, twice or three times (to_percentage, utility.c:74).
    /// </summary>
    private static void ParseResists(LegacyImportParser parser, MobContent mob, LegacyImportLog log, string source)
    {
        var resists = new List<MobResistContent>();
        var iterations = 0;
        while (parser.TryReadNumber(out var type) && type != -1 && iterations++ < LegacyImportConstants.MaxIterations)
        {
            var percent = parser.ReadNumber();
            var name = LegacyImportLookup.ResistTypeName(type);
            if (name is null)
            {
                log.Warn("Mob resists", source, $"type {type} has no legacy name; kept as its number");
            }

            object? value = percent switch
            {
                >= -100 and <= 100 => percent,
                -101 => "Level",
                -102 => "Level2",
                -103 => "Level3",
                _ => null
            };
            if (value is null)
            {
                log.Warn("Mob resists", source, $"skipped {name ?? type.ToString()} {percent}: not a percent legacy can use");
            }
            else
            {
                resists.Add(new MobResistContent(name ?? type.ToString(), value));
            }
        }

        mob.Resists = resists.Count > 0 ? resists : null;
    }

    private static void ParseMobExtensions(LegacyImportParser parser, MobContent mob, LegacyImportLog log, string source)
    {
        while (true)
        {
            var token = parser.ReadToken();
            if (token is null)
            {
                break;
            }

            if (token.StartsWith('#') || token.StartsWith('$'))
            {
                parser.PushToken(token);
                break;
            }

            if (token == "A")
            {
                var action = parser.ReadTildeString();
                mob.ActionScript = action.Length == 0 ? null : action;
                continue;
            }

            if (token.StartsWith("P", StringComparison.Ordinal))
            {
                var special = token.Length > 1 ? token[1..] : parser.ReadToken();
                if (special is not null)
                {
                    special = special.Trim();
                    if (special.StartsWith("(", StringComparison.Ordinal) && special.EndsWith(")", StringComparison.Ordinal))
                    {
                        special = special[1..^1];
                    }
                }

                mob.SpecialProc = special;
                continue;
            }

            if (token == "R")
            {
                ReadSaves(parser, mob, log, source);
                continue;
            }

            if (token == ">")
            {
                mob.Programs.Add(parser.ReadProgramBlock());
                continue;
            }

            log.Warn("Mob fields", source, $"ignored unexpected token '{token}'");
        }
    }

    /// <summary>
    /// The R line (db.c:1688): physical, mental, magic, poison and magic resistance. -1 keeps legacy's default, so only
    /// the others are written; a value over 100 is 100.
    /// </summary>
    private static void ReadSaves(LegacyImportParser parser, MobContent mob, LegacyImportLog log, string source)
    {
        var values = new List<int>();
        while (values.Count < 5)
        {
            var token = parser.ReadToken();
            if (token is null || !int.TryParse(token, out var value))
            {
                if (token is not null)
                {
                    parser.PushToken(token);
                }

                log.Warn("Mob saves", source, $"R line has {values.Count} of 5 numbers; the rest keep their default");
                break;
            }

            if (value > 100)
            {
                log.Info("Mob saves", source, $"R line value {value} capped at 100, as legacy does");
            }

            values.Add(value);
        }

        int? Save(int slot) => slot < values.Count && values[slot] >= 0 ? Math.Min(values[slot], 100) : null;
        mob.Saves = new MobSavesContent(Save(0), Save(1), Save(2), Save(3), Save(4));
    }
}
