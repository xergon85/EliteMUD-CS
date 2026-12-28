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
        ["targetType", "minimumPosition", "requires", "trigger", "checks", "onMiss", "messages", "onYourself"];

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

        var target = Needed(skill, "targetType", $"a skill with onHit needs targetType {SpellTargetType.SingleEnemy}");
        if (target is not null && !IsName(target, SpellTargetType.SingleEnemy))
        {
            skill.Error(skill.At("targetType"), $"is '{target}'; a skill with onHit takes {SpellTargetType.SingleEnemy}");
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
        var (requires, hasWeapon) = ReadRequires(skill);
        var onYourself = IsWritten(skill, "onYourself")
            ? Needed(skill, "onYourself", "is blank; it takes what whoever uses the skill on themselves is told")
            : skill.Text("onYourself");
        var onHit = ReadSkillEffects(skill, "onHit", atLeastOne: true);
        var onMiss = ReadSkillEffects(skill, "onMiss", atLeastOne: false);
        var texts = ReadSkillTexts(skill, canMiss, hasWeapon);
        // Anything not read is told, and leaves the skill out
        return new SkillUse(
            minimum ?? Position.Standing, requires, checks, onHit, onMiss, texts, trigger, onYourself);
    }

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

    /// <summary>The words that use the skill when typed: one, or a list whose first is what the skill calls itself.</summary>
    private static IReadOnlyList<CommandWord> ReadCommands(JsonFields skill, string file)
    {
        var at = skill.At("command");
        if (skill.Kind("command") != JsonValueKind.Array)
        {
            return skill.Text("command") is { } only && ReadWord(skill, only, file, at) is { } command ? [command] : [];
        }

        var words = new List<CommandWord>();
        var written = ReadTextList(skill, "command");
        if (skill.Any("command") is not { } list || list.GetArrayLength() != written.Count)
        {
            return []; // what isn't text is told
        }

        if (written.Count == 0)
        {
            skill.Error(at, "is an empty list; it takes a word, or a list of words");
        }

        foreach (var (word, index) in written.Select((word, index) => (word, index)))
        {
            if (ReadWord(skill, word, file, $"{at}[{index}]") is not { } command)
            {
                continue;
            }

            if (words.Any(earlier => earlier.Word == command.Word))
            {
                skill.Error(command.At, $"is '{command.Word}', which is in the list already");
                continue;
            }

            words.Add(command);
        }

        return words;
    }

    /// <summary>
    /// One word, and none of the game's own commands. Whether another skill has it is asked once it is known which skills
    /// can be used (<see cref="Application.Skills.SkillRegistry"/>).
    /// </summary>
    private static CommandWord? ReadWord(JsonFields skill, string word, string file, string at)
    {
        if (word.Length == 0 || word.Any(letter => !char.IsAsciiLetter(letter)))
        {
            skill.Error(at, $"is '{word}'; it takes one word of the letters a to z");
            return null;
        }

        word = word.ToLowerInvariant();
        if (CommandWords.IsTaken(word))
        {
            skill.Error(at, $"is '{word}', which is a command already");
            return null;
        }

        return new CommandWord(word, file, at);
    }

    /// <summary>
    /// What it takes to use the skill, in the order it is asked, and whether that is a wielded weapon: then the texts can
    /// name it.
    /// </summary>
    private static (IReadOnlyList<UseRequirement> Requires, bool HasWeapon) ReadRequires(JsonFields skill)
    {
        var requires = new List<UseRequirement>();
        var hasWeapon = false;
        if (skill.Typed("requires", JsonValueKind.Array, "a list of what it takes to use the skill") is not { } list)
        {
            return (requires, hasWeapon);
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
            hasWeapon |= IsWritten(fields, "wielding")
                         || requirement is WornRequirement { Slot: EquipmentSlot.Wield or EquipmentSlot.BothHands };
            if (requirement is not null)
            {
                requires.Add(requirement);
            }
        }

        return (requires, hasWeapon);
    }

    /// <summary>One thing a skill requires, or null, with what is wrong told.</summary>
    private static UseRequirement? ReadRequirement(JsonFields fields, string at)
    {
        var message = Needed(fields, "message", "has no message, what the user is told when it isn't so");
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
                if (string.Equals(state, NotFighting, StringComparison.OrdinalIgnoreCase))
                {
                    requirement = new VictimNotFightingRequirement(message ?? "");
                }
                else
                {
                    fields.Error(fields.At("victim"), $"is '{state}'; it takes {NotFighting}");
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
    /// <param name="hasWeapon">Whether whoever uses the skill wields a weapon, which $p names</param>
    private static IReadOnlyList<SkillTexts> ReadSkillTexts(JsonFields skill, bool canMiss, bool hasWeapon)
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
            var hit = ReadSeenTexts(set, "hit", hasWeapon, "is missing; every set of texts has one") ?? nothing;
            var miss = ReadSeenTexts(
                set, "miss", hasWeapon, canMiss ? "is missing; a skill with checks can miss" : null) ?? nothing;
            var kill = ReadSeenTexts(set, "kill", hasWeapon, withoutIt: null) ?? hit;
            sets.Add(new SkillTexts(hit, miss, kill));
            set.Unknown();
        }

        return sets;
    }

    /// <param name="withoutIt">What is wrong when it isn't there; null when it may be left out</param>
    private static SeenTexts? ReadSeenTexts(JsonFields set, string outcome, bool hasWeapon, string? withoutIt)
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
        var seen = new SeenTexts(ReadLines(texts, "attacker"), ReadLines(texts, "victim"), ReadLines(texts, "room"));
        if (!hasWeapon)
        {
            RefuseWeaponName(texts, "attacker", seen.Attacker);
            RefuseWeaponName(texts, "victim", seen.Victim);
            RefuseWeaponName(texts, "room", seen.Room);
        }

        texts.Unknown();
        return seen;
    }

    /// <summary>Tells of each line that names the weapon, for a skill that can be used without one.</summary>
    private static void RefuseWeaponName(JsonFields texts, string reader, IReadOnlyList<string> lines)
    {
        var isList = texts.Kind(reader) == JsonValueKind.Array;
        foreach (var index in Enumerable.Range(0, lines.Count).Where(index => lines[index].Contains("$p")))
        {
            texts.Error(isList ? $"{texts.At(reader)}[{index}]" : texts.At(reader),
                "names the wielded weapon, $p, which this skill doesn't require (requires, wearing Wield or wielding)");
        }
    }

    /// <summary>One line, or a list of them. Everyone reads something, so none is empty.</summary>
    private static IReadOnlyList<string> ReadLines(JsonFields texts, string reader)
    {
        var at = texts.At(reader);
        IReadOnlyList<string> lines;
        switch (texts.Kind(reader))
        {
            case JsonValueKind.Undefined or JsonValueKind.Null:
                texts.Any(reader);
                texts.Error(at, "is missing; it takes a line of text, or a list of lines");
                return [];
            case JsonValueKind.Array:
                lines = ReadTextList(texts, reader);
                if (texts.Any(reader)?.GetArrayLength() == 0)
                {
                    texts.Error(at, "is an empty list; it takes a line of text, or a list of lines");
                }

                break;
            default:
                var line = texts.Text(reader);
                if (line is not null && string.IsNullOrWhiteSpace(line))
                {
                    texts.Error(at, "is blank; it takes a line of text, or a list of lines");
                }

                return line is null ? [] : [line];
        }

        foreach (var index in Enumerable.Range(0, lines.Count).Where(index => string.IsNullOrWhiteSpace(lines[index])))
        {
            texts.Error($"{at}[{index}]", "is blank; it takes a line of text");
        }

        return lines;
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
