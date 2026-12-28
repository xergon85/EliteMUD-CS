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
        ["targetType", "minimumPosition", "requires", "chance", "onMiss", "messages"];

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

        var chance = Needed(skill, "chance", "a skill with onHit needs a chance, the formula that says whether it hits");
        var requires = ReadWorn(skill);
        var onHit = ReadSkillEffects(skill, "onHit", atLeastOne: true);
        var onMiss = ReadSkillEffects(skill, "onMiss", atLeastOne: false);
        var texts = ReadSkillTexts(skill);
        // Anything not read is told, and leaves the skill out
        return new SkillUse(chance ?? string.Empty, minimum ?? Position.Standing, requires, onHit, onMiss, texts);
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

    private static IReadOnlyList<WornRequirement> ReadWorn(JsonFields skill)
    {
        var worn = new List<WornRequirement>();
        if (skill.Typed("requires", JsonValueKind.Array, "a list of what it takes to use the skill") is not { } list)
        {
            return worn;
        }

        foreach (var (entry, index) in list.EnumerateArray().Select((entry, index) => (entry, index)))
        {
            var at = $"{skill.At("requires")}[{index}]";
            if (entry.ValueKind != JsonValueKind.Object)
            {
                skill.Error(at, $"is {ContentProblem.Written(entry)}; it takes an object with wearing and message");
                continue;
            }

            var fields = skill.Inner(entry, at, "what a skill requires");
            var slot = Needed(fields, "wearing", "has no wearing, the place something must be worn");
            // Names only: Enum.TryParse would take "999" too
            var place = Enum.GetValues<EquipmentSlot>().Cast<EquipmentSlot?>()
                .FirstOrDefault(place => slot is not null && IsName(slot, place!.Value));
            if (slot is not null && place is null)
            {
                fields.Error(fields.At("wearing"),
                    $"is '{slot}', no place to wear something; it takes one of {string.Join(", ", Enum.GetNames<EquipmentSlot>())}");
            }

            var message = Needed(fields, "message", "has no message, what whoever doesn't wear it is told");
            fields.Unknown();
            if (place is not null && message is not null)
            {
                worn.Add(new WornRequirement(place.Value, message));
            }
        }

        return worn;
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

    /// <summary>The sets of texts. Their names are the skill's own, though some kind of effect has fields named alike.</summary>
    private static IReadOnlyList<SkillTexts> ReadSkillTexts(JsonFields skill)
    {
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
                skill.Error(at, $"is {ContentProblem.Written(entry)}; it takes an object with hit, miss and kill");
                continue;
            }

            var set = skill.Inner(entry, at, "a set of texts");
            sets.Add(new SkillTexts(ReadSeenTexts(set, "hit"), ReadSeenTexts(set, "miss"), ReadSeenTexts(set, "kill")));
            set.Unknown();
        }

        return sets;
    }

    private static SeenTexts ReadSeenTexts(JsonFields set, string outcome)
    {
        if (set.Typed(outcome, JsonValueKind.Object, "an object with attacker, victim and room") is not { } written)
        {
            if (set.Kind(outcome) is JsonValueKind.Undefined or JsonValueKind.Null)
            {
                set.Error(set.At(outcome), "is missing; a set of texts has hit, miss and kill");
            }

            return new SeenTexts([], [], []);
        }

        var texts = set.Inner(written, set.At(outcome), "the texts of a hit, a miss or a kill");
        var seen = new SeenTexts(ReadLines(texts, "attacker"), ReadLines(texts, "victim"), ReadLines(texts, "room"));
        texts.Unknown();
        return seen;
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
