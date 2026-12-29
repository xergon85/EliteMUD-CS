using System.Text.Json;
using EliteMud.Application.Skills;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server;

/// <summary>
/// The reader of what a skill's file says that using it does, for one that has "onHit" instead of "mechanics". The effects
/// are kept as written, for their kinds to bind, as a spell's are.
/// </summary>
internal static partial class ContentLoader
{
    /// <summary>What only a skill that is made by its file has.</summary>
    private static readonly string[] UseFields =
    [
        "targetType", "minimumPosition", "requires", "trigger", "checks", "onMiss", "messages", "onYourself", "onNobody",
        "missStartsFight"
    ];

    /// <summary>What using it does, or null for a skill with mechanics, whose own class says it.</summary>
    private static SkillUse? ReadSkillUse(JsonFields skill)
    {
        var mechanics = skill.Kind("mechanics") is not (JsonValueKind.Undefined or JsonValueKind.Null);
        var made = skill.Kind("onHit") is not (JsonValueKind.Undefined or JsonValueKind.Null);
        if (!made)
        {
            skill.Any("onHit"); // null, which counts as not written
            if (!mechanics)
            {
                skill.Error(skill.At("mechanics"), "a skill needs mechanics, or onHit");
            }

            // The command is read already, and by its kind isn't told twice when it is written twice
            var alone = UseFields.Where(field => skill.Any(field) is { ValueKind: not JsonValueKind.Null }).ToList();
            if (skill.Kind("command") is not (null or JsonValueKind.Undefined or JsonValueKind.Null))
            {
                alone.Add("command");
            }

            foreach (var field in alone)
            {
                skill.Error(skill.At(field), "goes with onHit, which this skill doesn't have");
            }

            return null;
        }

        if (mechanics)
        {
            skill.Error(skill.At("mechanics"), "it has onHit too, which says what the skill does; keep one");
        }

        var targets = Enum.GetValues<SkillTargetType>();
        var writtenTarget = Needed(skill, "targetType",
            $"a skill with onHit needs a targetType, {string.Join(" or ", targets)}");
        var target = targets.Cast<SkillTargetType?>()
            .FirstOrDefault(each => writtenTarget is not null && IsName(writtenTarget, each!.Value));
        if (writtenTarget is not null && target is null)
        {
            skill.Error(skill.At("targetType"),
                $"is '{writtenTarget}'; a skill with onHit takes {string.Join(" or ", targets)}");
        }

        Position[] positions = [Position.Fighting, Position.Standing];
        var written = Needed(skill, "minimumPosition",
            $"a skill with onHit needs a minimumPosition, {string.Join(" or ", positions)}");
        var minimum = positions.Cast<Position?>().FirstOrDefault(position => written is not null && IsName(written, position!.Value));
        if (written is not null && minimum is null)
        {
            skill.Error(skill.At("minimumPosition"), $"is '{written}'; it takes one of {string.Join(", ", positions)}");
        }

        var trigger = ReadTrigger(skill);
        var (checks, canMiss) = ReadChecks(skill);
        var (requires, weapons) = ReadRequires(skill);
        var onYourself = IsWritten(skill, "onYourself")
            ? Needed(skill, "onYourself", "is blank; it takes what whoever uses the skill on themselves is told")
            : skill.Text("onYourself");
        var onNobody = IsWritten(skill, "onNobody")
            ? Needed(skill, "onNobody", "is blank; it takes what whoever uses the skill without anyone to use it on is told")
            : skill.Text("onNobody");
        RefuseAnyWeapon(skill, "onYourself", onYourself);
        RefuseAnyWeapon(skill, "onNobody", onNobody);
        var missStartsFight = skill.Flag("missStartsFight") ?? true;
        var onHit = ReadSkillEffects(skill, "onHit", atLeastOne: true);
        var onMiss = ReadSkillEffects(skill, "onMiss", atLeastOne: false);
        var texts = ReadSkillTexts(skill, canMiss, weapons);
        // Anything not read is told, and leaves the skill out
        return new SkillUse(
            minimum ?? Position.Standing, requires, checks, onHit, onMiss, texts, trigger, onYourself,
            onNobody, missStartsFight, target ?? SkillTargetType.SingleEnemy);
    }

    /// <summary>Whose wielded weapon a skill requires, so that its texts can name it.</summary>
    /// <param name="Users"><see cref="UsersWeapon"/></param>
    /// <param name="Victims"><see cref="VictimsWeapon"/></param>
    private sealed record RequiredWeapons(bool Users, bool Victims);

    private const string UsersWeapon = "$p";

    private const string VictimsWeapon = "$P";

    /// <summary>
    /// What decides whether the skill hits, in the order it is asked, and whether the file has any. A skill that can be
    /// typed has a skill roll among them.
    /// </summary>
    private static (IReadOnlyList<WrittenCheck> Checks, bool Any) ReadChecks(JsonFields skill)
    {
        if (skill.Any("chance") is { ValueKind: not JsonValueKind.Null })
        {
            skill.Error(skill.At("chance"), "belongs in checks, as the chance of one whose kind is skill_roll");
        }

        var checks = new List<WrittenCheck>();
        var list = skill.Typed("checks", JsonValueKind.Array, "a list of checks");
        var count = list?.GetArrayLength() ?? 0;
        for (var index = 0; index < count; index++)
        {
            if (ReadCheck(skill, list!.Value[index], $"{skill.At("checks")}[{index}]") is { } check)
            {
                checks.Add(check);
            }
        }

        // A list that couldn't be read, or a check in it, is told already
        if (IsWritten(skill, "command") && (list is not null || !IsWritten(skill, "checks"))
            && checks.Count == count && !checks.OfType<WrittenCheck.SkillRoll>().Any())
        {
            skill.Error(skill.At("checks"),
                "a skill that can be typed needs a check whose kind is skill_roll, with the chance that it hits");
        }

        return (checks, count > 0);
    }

    /// <summary>One check, or null, with what is wrong told.</summary>
    private static WrittenCheck? ReadCheck(JsonFields skill, JsonElement written, string at)
    {
        const string Kinds = "skill_roll or armor_roll";
        if (written.ValueKind != JsonValueKind.Object)
        {
            skill.Error(at, $"is {ContentProblem.Written(written)}; it takes an object with a kind, {Kinds}");
            return null;
        }

        var fields = skill.Inner(written, at, "a check");
        var kind = Needed(fields, "kind", $"a check needs a kind, {Kinds}");
        WrittenCheck? check = null;
        switch (kind?.ToLowerInvariant())
        {
            case "skill_roll":
                var chance = Needed(fields, "chance", "a skill_roll needs a chance, the formula that says whether it passes");
                check = chance is null ? null : new WrittenCheck.SkillRoll(chance, fields.At("chance"));
                fields.Unknown();
                break;
            case "armor_roll":
                check = new WrittenCheck.ArmorRoll();
                fields.Unknown();
                break;
            case not null:
                fields.Error(fields.At("kind"), $"is '{kind}'; it takes {Kinds}");
                break;
        }

        return check;
    }

    /// <summary>When the skill happens by itself, or null when the file doesn't say. An attack is the only moment there is.</summary>
    private static SkillTrigger? ReadTrigger(JsonFields skill)
    {
        const string moment = "attack";
        if (skill.Typed("trigger", JsonValueKind.Object, "an object with when and chance") is not { } written)
        {
            return null;
        }

        var trigger = skill.Inner(written, skill.At("trigger"), "a trigger");
        var when = Needed(trigger, "when", $"a trigger needs when, the moment it may happen: {moment}");
        if (when is not null && !string.Equals(when, moment, StringComparison.OrdinalIgnoreCase))
        {
            trigger.Error(trigger.At("when"), $"is '{when}'; it takes {moment}");
        }

        var chance = Needed(trigger, "chance", "a trigger needs a chance, the formula that says whether it happens");
        trigger.Unknown();
        return chance is null ? null : new SkillTrigger(chance, trigger.At("chance"));
    }

    /// <summary>
    /// The word that uses the skill when typed: one word, and none of the game's own commands. Whether another skill has
    /// it is asked once it is known which skills can be used (<see cref="Application.Skills.SkillRegistry"/>).
    /// </summary>
    private static CommandWord? ReadCommand(JsonFields skill, string file)
    {
        if (skill.Text("command") is not { } word)
        {
            return null;
        }

        if (word.Length == 0 || word.Any(letter => !char.IsAsciiLetter(letter)))
        {
            skill.Error(skill.At("command"), $"is '{word}'; it takes one word of the letters a to z");
            return null;
        }

        word = word.ToLowerInvariant();
        if (CommandWords.IsTaken(word))
        {
            skill.Error(skill.At("command"), $"is '{word}', which is a command already");
            return null;
        }

        return new CommandWord(word, file, skill.At("command"));
    }

    /// <summary>
    /// What it takes to use the skill, in the order it is asked, and which wielded weapons are among it. One that is written
    /// with a mistake counts, so that a text that names it isn't told of as well.
    /// </summary>
    private static (IReadOnlyList<UseRequirement> Requires, RequiredWeapons Weapons) ReadRequires(JsonFields skill)
    {
        var requires = new List<UseRequirement>();
        var weapons = new RequiredWeapons(false, false);
        if (skill.Typed("requires", JsonValueKind.Array, "a list of what it takes to use the skill") is not { } list)
        {
            return (requires, weapons);
        }

        foreach (var (entry, index) in list.EnumerateArray().Select((entry, index) => (entry, index)))
        {
            var at = $"{skill.At("requires")}[{index}]";
            if (entry.ValueKind != JsonValueKind.Object)
            {
                skill.Error(at,
                    $"is {ContentProblem.Written(entry)}; it takes an object with a message, and wearing, wielding or victim");
                continue;
            }

            var fields = skill.Inner(entry, at, "what a skill requires");
            var requirement = ReadRequirement(fields, at);
            weapons = new RequiredWeapons(
                Users: weapons.Users || IsWritten(fields, "wielding")
                       || requirement is WornRequirement { Slot: EquipmentSlot.Wield or EquipmentSlot.BothHands },
                Victims: weapons.Victims
                         || IsWritten(fields, "victim") && requirement is null or VictimWieldingRequirement);
            if (requirement is not null)
            {
                requires.Add(requirement);
            }
        }

        return (requires, weapons);
    }

    /// <summary>One thing a skill requires, or null, with what is wrong told.</summary>
    private static UseRequirement? ReadRequirement(JsonFields fields, string at)
    {
        var message = Needed(fields, "message", "has no message, what the user is told when it isn't so");
        RefuseAnyWeapon(fields, "message", message);
        var asked = new[] { "wearing", "wielding", "victim" }.Where(field => IsWritten(fields, field)).ToList();
        if (asked.Count != 1)
        {
            fields.Error(at, asked.Count == 0
                ? "requires nothing; it takes one of wearing, wielding and victim"
                : $"has {string.Join(" and ", asked)}; each has an entry of its own");
            return null;
        }

        UseRequirement? requirement = null;
        switch (asked[0])
        {
            case "wearing" when fields.Text("wearing") is { } slot:
                // Names only: Enum.TryParse would take "999" too
                if (Enum.GetValues<EquipmentSlot>().Cast<EquipmentSlot?>()
                        .FirstOrDefault(place => IsName(slot, place!.Value)) is { } place)
                {
                    requirement = new WornRequirement(place, message ?? "");
                }
                else
                {
                    fields.Error(fields.At("wearing"),
                        $"is '{slot}', no place to wear something; it takes one of {string.Join(", ", Enum.GetNames<EquipmentSlot>())}");
                }

                break;
            case "wielding" when fields.Text("wielding") is { } name:
                if (DamageType.Find(name) is { } type)
                {
                    requirement = new WieldedRequirement(type, message ?? "");
                }
                else
                {
                    fields.Error(fields.At("wielding"), $"is '{name}', which {DamageTypeBinder.WhyUnknown(name)}");
                }

                break;
            case "victim" when fields.Text("victim") is { } state:
                const string NotFighting = "notFighting";
                const string Wielding = "wielding";
                if (string.Equals(state, NotFighting, StringComparison.OrdinalIgnoreCase))
                {
                    requirement = new VictimNotFightingRequirement(message ?? "");
                }
                else if (string.Equals(state, Wielding, StringComparison.OrdinalIgnoreCase))
                {
                    requirement = new VictimWieldingRequirement(message ?? "");
                }
                else
                {
                    fields.Error(fields.At("victim"), $"is '{state}'; it takes {NotFighting} or {Wielding}");
                }

                break;
        }

        fields.Unknown();
        return requirement;
    }

    private static IReadOnlyList<SpellEffect> ReadSkillEffects(JsonFields skill, string field, bool atLeastOne)
    {
        var written = skill.Typed(field, JsonValueKind.Array, "a list of effects");
        if (written is not { } list)
        {
            return [];
        }

        if (BrokenText(list, skill.At(field)) is { } broken)
        {
            skill.Error(broken, BrokenTextMessage);
            return [];
        }

        if (atLeastOne && list.GetArrayLength() == 0)
        {
            skill.Error(skill.At(field), "is an empty list; a skill does something when it hits");
        }

        foreach (var twice in KindsWrittenTwice(list, skill.Spelled(field)))
        {
            skill.Error(twice.Path, twice.Message);
        }

        return ReadEffects(list, skill.Spelled(field)) ?? [];
    }

    /// <summary>
    /// The sets of texts. Their names are the skill's own, though some kind of effect has fields named alike. A set without
    /// a kill tells it as a hit.
    /// </summary>
    /// <param name="canMiss">Whether each set needs a miss</param>
    /// <param name="weapons">The weapons the texts can name</param>
    private static IReadOnlyList<SkillTexts> ReadSkillTexts(JsonFields skill, bool canMiss, RequiredWeapons weapons)
    {
        var nothing = new SeenTexts([], [], []);
        var sets = new List<SkillTexts>();
        if (skill.Typed("messages", JsonValueKind.Array, "a list of sets of texts") is not { } list)
        {
            if (skill.Kind("messages") is JsonValueKind.Undefined or JsonValueKind.Null)
            {
                skill.Error(skill.At("messages"), "a skill with onHit needs messages, at least one set of texts");
            }

            return sets;
        }

        if (list.GetArrayLength() == 0)
        {
            skill.Error(skill.At("messages"), "is an empty list; it takes at least one set of texts");
        }

        foreach (var (entry, index) in list.EnumerateArray().Select((entry, index) => (entry, index)))
        {
            var at = $"{skill.At("messages")}[{index}]";
            if (entry.ValueKind != JsonValueKind.Object)
            {
                skill.Error(at, $"is {ContentProblem.Written(entry)}; it takes an object with the texts of a hit, a miss and a kill");
                continue;
            }

            var set = skill.Inner(entry, at, "a set of texts");
            var hit = ReadSeenTexts(
                set, "hit", weapons, "is missing; every set of texts has one", victimMayBeLeftOut: true) ?? nothing;
            var miss = ReadSeenTexts(
                set, "miss", weapons, canMiss ? "is missing; a skill with checks can miss" : null,
                victimMayBeLeftOut: true, roomMayBeLeftOut: true) ?? nothing;
            var kill = ReadSeenTexts(set, "kill", weapons, withoutIt: null) ?? hit;
            sets.Add(new SkillTexts(hit, miss, kill));
            set.Unknown();
        }

        return sets;
    }

    /// <param name="withoutIt">What is wrong when it isn't there; null when it may be left out</param>
    /// <param name="victimMayBeLeftOut">Whether the victim need not read anything of it</param>
    /// <param name="roomMayBeLeftOut">Whether the others there need not either</param>
    private static SeenTexts? ReadSeenTexts(
        JsonFields set, string outcome, RequiredWeapons weapons, string? withoutIt, bool victimMayBeLeftOut = false,
        bool roomMayBeLeftOut = false)
    {
        if (set.Typed(outcome, JsonValueKind.Object, "an object with attacker, victim and room") is not { } written)
        {
            if (withoutIt is not null && !IsWritten(set, outcome))
            {
                set.Error(set.At(outcome), withoutIt);
            }

            return null;
        }

        var texts = set.Inner(written, set.At(outcome), "the texts of a hit, a miss or a kill");
        var seen = new SeenTexts(
            ReadLines(texts, "attacker", weapons), ReadLines(texts, "victim", weapons, victimMayBeLeftOut),
            ReadRoomLines(texts, weapons, roomMayBeLeftOut));
        texts.Unknown();
        return seen;
    }

    /// <summary>Tells of a line that names a weapon the skill can be used without.</summary>
    private static void RefuseWeapons(JsonFields texts, string line, string at, RequiredWeapons weapons)
    {
        if (!weapons.Users && Names(line, UsersWeapon))
        {
            texts.Error(at,
                $"names the wielded weapon, {UsersWeapon}, which this skill doesn't require (requires, wearing Wield or wielding)");
        }

        if (!weapons.Victims && Names(line, VictimsWeapon))
        {
            texts.Error(at,
                $"names what the victim wields, {VictimsWeapon}, which this skill doesn't require (requires, victim wielding)");
        }
    }

    /// <summary>Tells of a weapon named in what is told when the skill isn't used: there no weapon's name is filled in.</summary>
    private static void RefuseAnyWeapon(JsonFields fields, string name, string? text)
    {
        foreach (var sign in new[] { UsersWeapon, VictimsWeapon }.Where(sign => text is not null && Names(text, sign)))
        {
            fields.Error(fields.At(name), $"names a weapon, {sign}, which only the texts in messages can");
        }
    }

    private static bool Names(string text, string sign) => text.Contains(sign, StringComparison.Ordinal);

    /// <summary>One line, or a list of them, none of them empty.</summary>
    /// <param name="mayBeLeftOut">Whether there need not be any; what is written is still read</param>
    private static IReadOnlyList<string> ReadLines(
        JsonFields texts, string reader, RequiredWeapons weapons, bool mayBeLeftOut = false)
    {
        var at = texts.At(reader);
        switch (texts.Kind(reader))
        {
            case JsonValueKind.Undefined or JsonValueKind.Null:
                texts.Any(reader);
                if (!mayBeLeftOut)
                {
                    texts.Error(at, "is missing; it takes a line of text, or a list of lines");
                }

                return [];
            case JsonValueKind.Array:
                var lines = ReadTextList(texts, reader, (line, place) => Check(line, place, "is blank; it takes a line of text"));
                if (texts.Any(reader)?.GetArrayLength() == 0)
                {
                    texts.Error(at, "is an empty list; it takes a line of text, or a list of lines");
                }

                return lines;
            default:
                if (texts.Text(reader) is not { } only)
                {
                    return [];
                }

                Check(only, at, "is blank; it takes a line of text, or a list of lines");
                return [only];
        }

        void Check(string line, string place, string blank)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                texts.Error(place, blank);
            }

            RefuseWeapons(texts, line, place, weapons);
        }
    }

    /// <summary>As <see cref="ReadLines"/>, where each line can also be an object with onlySeen.</summary>
    private static IReadOnlyList<RoomLine> ReadRoomLines(JsonFields texts, RequiredWeapons weapons, bool mayBeLeftOut)
    {
        const string Room = "room";
        if (!IsWritten(texts, Room))
        {
            return [.. ReadLines(texts, Room, weapons, mayBeLeftOut).Select(line => new RoomLine(line))];
        }

        var at = texts.At(Room);
        switch (texts.Value(Room))
        {
            case null: // written twice, which is told
                return [];
            case { ValueKind: JsonValueKind.Array } list:
                if (list.GetArrayLength() == 0)
                {
                    texts.Error(at, "is an empty list; it takes a line of text, or a list of lines");
                }

                return
                [
                    .. list.EnumerateArray()
                        .Select((line, index) => ReadRoomLine(texts, line, $"{at}[{index}]", weapons))
                        .OfType<RoomLine>()
                ];
            case { } only:
                return ReadRoomLine(texts, only, at, weapons) is { } read ? [read] : [];
        }
    }

    /// <summary>Text, which everybody there reads, or an object with onlySeen, which only those who see it do.</summary>
    private static RoomLine? ReadRoomLine(JsonFields texts, JsonElement written, string at, RequiredWeapons weapons)
    {
        var (line, place, onlySeen) = (default(string), at, false);
        switch (written.ValueKind)
        {
            case JsonValueKind.String:
                if (BrokenText(written, at) is { } broken)
                {
                    texts.Error(broken, BrokenTextMessage);
                    return null;
                }

                line = written.GetString();
                break;
            case JsonValueKind.Object:
                var fields = texts.Inner(written, at, "a line only those who see it read");
                (line, place, onlySeen) = (Needed(fields, "onlySeen", "is missing or blank; it takes a line of text"),
                    fields.At("onlySeen"), true);
                fields.Unknown();
                if (line is null)
                {
                    return null;
                }

                break;
            default:
                texts.Error(at, $"is {ContentProblem.Written(written)}; it takes text, or an object with onlySeen");
                return null;
        }

        if (string.IsNullOrWhiteSpace(line))
        {
            texts.Error(place, "is blank; it takes a line of text");
            return null;
        }

        RefuseWeapons(texts, line, place, weapons);
        return new RoomLine(line, onlySeen);
    }

    /// <summary>Whether the field is there, once or more; null counts as not written.</summary>
    private static bool IsWritten(JsonFields fields, string name) =>
        fields.Kind(name) is not (JsonValueKind.Undefined or JsonValueKind.Null);

    /// <summary>Text the object must have, or null, with what is wrong told.</summary>
    private static string? Needed(JsonFields fields, string name, string without)
    {
        var text = fields.Text(name);
        if (fields.Kind(name) is not (JsonValueKind.Undefined or JsonValueKind.Null)
            && (text is null || !string.IsNullOrWhiteSpace(text)))
        {
            return text;
        }

        fields.Error(fields.At(name), without);
        return null;
    }

    private static bool IsName<T>(string written, T value) where T : struct, Enum =>
        string.Equals(written, value.ToString(), StringComparison.OrdinalIgnoreCase);
}
